using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class EmployeeIncomeVerification
{
    private static void Check(bool value, string message)
    {
        Debug.Log("[Test] " + message + ": " + value);
        if (!value) throw new Exception(message);
    }
    private static bool Near(double a, double b) => Math.Abs(a - b) <= Math.Max(1, Math.Abs(b)) * .000001;

    [MenuItem("Tools/Franchise/Verify Employee Income")]
    public static void VerifyPure()
    {
        var machine = ScriptableObject.CreateInstance<CMData>();
        machine.id = "income-machine"; machine.brewTimeSeconds = 5; machine.sellPrice = 5; machine.beansRequired = 1;
        var config = ScriptableObject.CreateInstance<FranchiseConfig>();
        var settings = new SerializedObject(config);
        settings.FindProperty("_starterMachine").objectReferenceValue = machine;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var staff = new GCData[3];
        for (int i = 0; i < staff.Length; i++)
        {
            staff[i] = ScriptableObject.CreateInstance<GCData>(); staff[i].id = "staff-" + i;
            var s = new SerializedObject(staff[i]); s.FindProperty("buffType").enumValueIndex = (int)EmployeeBuffType.FameXP;
            s.ApplyModifiedPropertiesWithoutUndo();
        }
        Func<string, GCData> staffById = id => Array.Find(staff, item => item.id == id);
        Func<string, CMData> machineById = id => id == machine.id ? machine : null;
        var cafe = new LocationState { id = "current", name = "Test café" };
        cafe.machines.Add(new CoffeeMakerSaveData { coffeeMakerId = machine.id });
        var state = new FranchiseState { activeLocationId = cafe.id, settledThroughUtc = 100, gold = 100 };
        state.locations.Add(cafe);
        foreach (var employee in staff) state.ownedCharacters.Add(new OwnedCharacterSaveData { characterId = employee.id, level = 1 });
        Action prepare = () => EmployeeIncomeSettlement.Prepare(state, machineById, staffById, config, .25f, .25f, .5f);
        Func<FranchiseState, long, EmployeeOfflineResult> settle = (value, now) => EmployeeIncomeSettlement.Calculate(value, now, machineById, staffById, config, .25f, .25f, .5f);
        try
        {
            double[] expected = { 0, .25, .45, .60 };
            for (int count = 0; count <= 3; count++)
            {
                cafe.staffIds = new System.Collections.Generic.List<string> { "", "", "" };
                for (int i = 0; i < count; i++) cafe.staffIds[i] = staff[i].id;
                prepare();
                Check(Near(cafe.goldPerSecond, expected[count]), count + " employees: expected rate " + expected[count] + ", actual " + cafe.goldPerSecond);
            }
            cafe.staffIds = new System.Collections.Generic.List<string> { staff[0].id, staff[0].id, "unknown" };
            prepare();
            Check(cafe.employeeProduction.staffCount == 1 && Near(cafe.goldPerSecond, .25), "Duplicate/unknown assignments count only once");
            state.ownedCharacters[0].level = 0; prepare();
            Check(cafe.goldPerSecond == 0, "Unowned level-zero employee produces zero");
            state.ownedCharacters[0].level = 1; cafe.staffIds[0] = staff[0].id; prepare();
            Check(FranchiseSaveStore.Valid(state), "Version-two snapshots validate");

            var income = settle(state, 110);
            Check(Near(income.TotalGold, 2.5) && Near(income.State.gold, 102.5), "Current café earns staff gold before any franchise");
            Check(Near(income.State.locations[0].beans, 9.5), "Offline beans deduct 0.5 consumed beans, not gross regeneration");
            Check(state.gold == 100 && cafe.beans == 0 && state.settledThroughUtc == 100, "Settlement calculation never mutates departure save");
            Check(settle(income.State, 110).TotalGold == 0, "Repeated checkpoint pays zero");
            var rollback = settle(state, 90);
            Check(rollback.TotalGold == 0 && rollback.State.settledThroughUtc == 100, "Rollback yields no gold and preserves checkpoint");
            var cap = settle(state, 86500);
            Check(cap.Seconds == 28800 && Near(cap.TotalGold, .25 * 28800), "Long absences cap sales at eight hours");
            Check(cap.State.locations[0].beans <= cafe.employeeProduction.beanLimit, "Long absences respect bean storage");
            var zeroCap = new SerializedObject(config); zeroCap.FindProperty("_offlineCapSeconds").intValue = 0; zeroCap.ApplyModifiedPropertiesWithoutUndo();
            Check(settle(state, 110).TotalGold == 0, "Zero cap yields zero sales");
            zeroCap.FindProperty("_offlineCapSeconds").intValue = 28800; zeroCap.ApplyModifiedPropertiesWithoutUndo();

            var migration = FranchiseSaveStore.Clone(state); migration.schemaVersion = 1; migration.locations[0].goldPerSecond = 999;
            var migrated = settle(migration, 110);
            Check(migrated.TotalGold == 0 && migrated.State.gold == 100 && migrated.State.schemaVersion == 2, "Legacy migration preserves wallet without old baseline payout");
            var unstaffed = FranchiseSaveStore.Clone(state); unstaffed.locations[0].staffIds[0] = "";
            var unstaffedResult = settle(unstaffed, 110);
            Check(unstaffedResult.TotalGold == 0 && unstaffedResult.State.locations[0].goldPerSecond == 0, "Stale snapshot cannot pay an unstaffed café");
            var second = new LocationState { id = "retired", name = "Retired", retired = true };
            second.machines.Add(new CoffeeMakerSaveData { coffeeMakerId = machine.id }); second.staffIds[0] = staff[0].id;
            state.locations.Add(second); prepare();
            Check(second.goldPerSecond == 0 && second.staffIds[0] == "", "Employment is exclusive across cafés");
            second.staffIds[0] = staff[1].id; prepare();
            var network = settle(state, 110);
            Check(Near(network.CurrentGold, 2.5) && Near(network.RetiredGold, 2.5), "Current and retired cafés both earn from staff offline");

            var slot = cafe.machines[0]; slot.isBrewing = true; slot.brewStartTime = 100; slot.brewDurationSeconds = 5;
            var shortBreak = settle(state, 102);
            Check(shortBreak.CurrentGold == 0 && shortBreak.State.locations[0].machines[0].isBrewing, "A paid pending brew cannot sell before its duration");
            var finished = settle(state, 105);
            Check(Near(finished.CurrentGold, 5) && !finished.State.locations[0].machines[0].isReadyToSell && !finished.State.locations[0].machines[0].isBrewing,
                "Finished pending cup sells once and does not return ready");
            Check(Near(finished.State.locations[0].beans, 5), "Pending cup starting beans are not charged twice");
            slot.isBrewing = false; slot.isReadyToSell = true; slot.brewStartTime = 0;
            Check(Near(settle(state, 101).CurrentGold, 5.25), "Already-ready cup sells once plus subsequent expected production");
            slot.isReadyToSell = false;
            machine.sellPrice = 999;
            Check(Near(settle(state, 110).CurrentGold, 2.5), "Returning-time rebalance does not improve departure earnings");
            machine.sellPrice = 5; machine.beansRequired = 10; prepare();
            Check(Near(cafe.goldPerSecond, .125), "Bean shortage constrains employee production");
            machine.brewTimeSeconds = 0; prepare();
            Check(cafe.goldPerSecond == 0, "Invalid machine duration produces zero");
            Check(state.tickets == 0 && cafe.fameLevel == 1 && cafe.xp == 0, "Passive settlement awards no tickets or Fame XP");
        }
        finally
        {
            foreach (var employee in staff) UnityEngine.Object.DestroyImmediate(employee);
            UnityEngine.Object.DestroyImmediate(machine); UnityEngine.Object.DestroyImmediate(config);
        }
    }

    public static void VerifyRuntime(FranchiseManager manager)
    {
        var save = manager.Save;
        Check(save.DirectoryPath.Contains("FranchiseIntegrationTest"), "Runtime test isolated from user saves");
        var pause = typeof(FranchiseManager).GetMethod("Pause", BindingFlags.NonPublic | BindingFlags.Instance);
        var resume = typeof(FranchiseManager).GetMethod("Resume", BindingFlags.NonPublic | BindingFlags.Instance);
        var old = manager.State.locations.Find(cafe => cafe.retired);
        var employee = manager.GetAssignedEmployee(old, 0);
        Check(employee != null && manager.TryAssign(employee, old.id), "Remove final retired employee");
        Check(old.goldPerSecond > 0 || manager.GetLocation(old.id).goldPerSecond == 0, "Old reference replaced by committed state");
        Check(manager.TotalRetiredRate == 0, "Unstaffed retired cafés have no online passive rate");
        double gold = save.Resources.gold; manager.SettleOnline();
        Check(save.Resources.gold == gold, "Active café receives no duplicate online estimate");
        pause.Invoke(manager, null); save.SaveGame();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); manager.State.settledThroughUtc = now - 60;
        var expected = EmployeeIncomeSettlement.Calculate(manager.State, now, save.GetCoffeeMakerById, save.Roster.GetCharacterById,
            manager.Config, save.Resources.MaxCostReduction, save.Resources.MaxTipChance, save.Resources.TipGoldBonus);
        var overrideField = typeof(MobileSaveManager).GetField("saveDirectoryOverride", BindingFlags.NonPublic | BindingFlags.Instance);
        string directory = save.DirectoryPath;
        overrideField.SetValue(save, Path.Combine(save.SavePath, "blocked"));
        long checkpoint = manager.State.settledThroughUtc;
        resume.Invoke(manager, new object[] { now });
        Check(manager.State.settledThroughUtc == checkpoint && save.Resources.gold == gold && !manager.Ready, "Failed offline commit preserves wallet and owed interval");
        overrideField.SetValue(save, directory);
        resume.Invoke(manager, new object[] { now });
        Check(manager.Ready && Near(save.Resources.gold, gold + expected.TotalGold), "Retry pays preserved interval once");
        Check(manager.LastRetiredOfflineGold == 0 && manager.LastCurrentOfflineGold > 0, "Only staffed current café earns in this offline interval");
        double balance = save.Resources.gold; resume.Invoke(manager, new object[] { now });
        Check(save.Resources.gold == balance, "Duplicate resume cannot re-credit");
        Check(manager.TryAssign(employee, old.id), "Reassign employee to retired café");
        save.SaveGame();
    }
}
