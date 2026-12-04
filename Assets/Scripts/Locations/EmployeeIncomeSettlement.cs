using System;
using System.Collections.Generic;

public sealed class EmployeeOfflineResult
{
    public FranchiseState State;
    public double CurrentGold;
    public double RetiredGold;
    public double Seconds;
    public double TotalGold => CurrentGold + RetiredGold;
}

public static class EmployeeIncomeSettlement
{
    public static int OwnedLevel(FranchiseState state, GCData staff)
    {
        if (staff == null || state.ownedCharacters == null) return 0;
        var owned = state.ownedCharacters.Find(item => item != null && item.characterId == staff.id);
        return owned == null ? 0 : Math.Max(0, owned.level);
    }

    public static void Normalize(FranchiseState state, Func<string, GCData> staffById)
    {
        var employed = new HashSet<string>();
        foreach (var cafe in state.locations)
        {
            while (cafe.staffIds.Count < 3) cafe.staffIds.Add("");
            if (cafe.staffIds.Count > 3) cafe.staffIds.RemoveRange(3, cafe.staffIds.Count - 3);
            for (int i = 0; i < 3; i++)
            {
                string id = cafe.staffIds[i];
                if (string.IsNullOrEmpty(id) || OwnedLevel(state, staffById(id)) <= 0 || !employed.Add(id)) cafe.staffIds[i] = "";
            }
        }
    }

    public static void Prepare(FranchiseState state, Func<string, CMData> machineById, Func<string, GCData> staffById,
        FranchiseConfig config, float costCap, float tipCap, float tipBonus)
    {
        Normalize(state, staffById);
        foreach (var cafe in state.locations)
        {
            Func<GCData, int> level = staff => OwnedLevel(state, staff);
            int count = LocationIncomeCalculator.EmployeeCount(cafe, staffById, level);
            cafe.employeeProduction = LocationIncomeCalculator.Build(cafe, machineById, staffById, level,
                config.EmployeeEfficiency(count), costCap, tipCap, tipBonus);
            cafe.goldPerSecond = cafe.employeeProduction.goldPerSecond;
        }
        state.schemaVersion = 2;
    }

    public static bool Matches(LocationState cafe)
    {
        var p = cafe.employeeProduction;
        if (!LocationIncomeCalculator.Valid(p) || p.staffIds.Count != cafe.staffIds.Count || p.machines.Count != cafe.machines.Count) return false;
        for (int i = 0; i < cafe.staffIds.Count; i++) if (p.staffIds[i] != cafe.staffIds[i]) return false;
        for (int i = 0; i < cafe.machines.Count; i++)
            if (p.machines[i].machineId != (cafe.machines[i] == null ? null : cafe.machines[i].coffeeMakerId)) return false;
        return true;
    }

    // Never mutates the supplied live state. The caller must commit before adopting the result.
    public static EmployeeOfflineResult Calculate(FranchiseState original, long now, Func<string, CMData> machineById,
        Func<string, GCData> staffById, FranchiseConfig config, float costCap, float tipCap, float tipBonus)
    {
        var state = FranchiseSaveStore.Clone(original);
        var result = new EmployeeOfflineResult { State = state };
        bool migration = state.schemaVersion < 2;
        double elapsed = state.settledThroughUtc <= 0 ? 0 : Math.Max(0, (double)now - state.settledThroughUtc);
        double eligible = migration ? 0 : LocationIncomeCalculator.OfflineSeconds(state.settledThroughUtc, now, config.OfflineCapSeconds);
        result.Seconds = eligible;
        Normalize(state, staffById);
        foreach (var cafe in state.locations)
        {
            var p = cafe.employeeProduction;
            bool snapshotMatches = !migration && Matches(cafe) && p.staffCount ==
                LocationIncomeCalculator.EmployeeCount(cafe, staffById, staff => OwnedLevel(state, staff));
            if (!snapshotMatches)
            {
                int count = LocationIncomeCalculator.EmployeeCount(cafe, staffById, staff => OwnedLevel(state, staff));
                p = LocationIncomeCalculator.Build(cafe, machineById, staffById, staff => OwnedLevel(state, staff),
                    config.EmployeeEfficiency(count), costCap, tipCap, tipBonus);
            }
            bool operates = snapshotMatches && p.staffCount > 0 && p.efficiency > 0 && eligible > 0;
            double gold = 0, consumed = 0;
            if (cafe.retired)
            {
                if (operates) gold = p.goldPerSecond * eligible;
                result.RetiredGold += gold;
            }
            else
            {
                if (operates)
                {
                    for (int i = 0; i < cafe.machines.Count; i++)
                    {
                        var slot = cafe.machines[i];
                        var item = p.machines[i];
                        if (slot == null || string.IsNullOrEmpty(item.machineId) || machineById(item.machineId) == null) continue;
                        double delay = 0;
                        if (slot.isBrewing && !slot.isReadyToSell)
                        {
                            // Saved duration includes the speed at the time this paid-for brew began.
                            double duration = slot.brewDurationSeconds > 0 ? slot.brewDurationSeconds : machineById(item.machineId).brewTimeSeconds;
                            if (!LocationIncomeCalculator.Finite(duration) || slot.brewStartTime <= 0) continue;
                            delay = Math.Max(0, duration - Math.Max(0, (double)state.settledThroughUtc - slot.brewStartTime));
                        }
                        if (delay > eligible) continue;
                        if (slot.isReadyToSell || slot.isBrewing)
                        {
                            // One already-paid cup, once, with gold-only expected tips.
                            gold += item.saleValue;
                            slot.isReadyToSell = false; slot.isBrewing = false; slot.brewStartTime = 0;
                        }
                        double seconds = Math.Max(0, eligible - delay);
                        gold += item.goldPerSecond * seconds;
                        consumed += item.beansPerSecond * seconds;
                    }
                }
                // Production is supply-limited, so net inventory cannot go negative.
                // Beyond the gold cap, beans still regenerate as before, up to storage.
                cafe.beans = (float)Math.Min(p.beanLimit, Math.Max(0, cafe.beans + p.beanSupply * elapsed - consumed));
                result.CurrentGold += gold;
            }
            cafe.lifetimeRevenue += gold;
        }
        state.gold += result.TotalGold;
        state.settledThroughUtc = Math.Max(state.settledThroughUtc, now);
        Prepare(state, machineById, staffById, config, costCap, tipCap, tipBonus);
        return result;
    }
}
