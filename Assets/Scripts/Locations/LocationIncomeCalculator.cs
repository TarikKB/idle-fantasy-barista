using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class EmployeeProduction
{
    public int staffCount;
    public float efficiency;
    public double beanSupply;
    public double beanLimit;
    public double goldPerSecond;
    public List<string> staffIds = new List<string>();
    public List<EmployeeMachineProduction> machines = new List<EmployeeMachineProduction>();
}

[Serializable]
public class EmployeeMachineProduction
{
    public string machineId;
    public double goldPerSecond;
    public double beansPerSecond;
    public double saleValue;
}

public static class LocationIncomeCalculator
{
    public static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    public static int EmployeeCount(LocationState location, Func<string, GCData> staffById, Func<GCData, int> level)
    {
        int count = 0;
        var used = new HashSet<string>();
        if (location == null || location.staffIds == null) return 0;
        for (int i = 0; i < Math.Min(3, location.staffIds.Count); i++)
        {
            string id = location.staffIds[i];
            if (string.IsNullOrEmpty(id) || !used.Add(id)) continue;
            var staff = staffById(id);
            if (staff != null && level(staff) > 0) count++;
        }
        return count;
    }

    public static double Calculate(LocationState location, Func<string, CMData> machineById, Func<string, GCData> staffById,
        Func<GCData, int> staffLevel, float efficiency, float maxCostReduction = .25f, float maxTipChance = .25f, float tipBonus = .5f) =>
        Build(location, machineById, staffById, staffLevel, efficiency, maxCostReduction, maxTipChance, tipBonus).goldPerSecond;

    public static EmployeeProduction Build(LocationState location, Func<string, CMData> machineById, Func<string, GCData> staffById,
        Func<GCData, int> staffLevel, float efficiency, float maxCostReduction = .25f, float maxTipChance = .25f, float tipBonus = .5f)
    {
        var p = new EmployeeProduction();
        if (location == null || location.machines == null || !Finite(efficiency)) return p;
        p.staffCount = EmployeeCount(location, staffById, staffLevel);
        p.efficiency = p.staffCount == 0 ? 0 : Mathf.Clamp01(efficiency);
        p.staffIds = new List<string>(location.staffIds);
        var upgrades = location.upgrades ?? new UpgradeData();
        p.beanSupply = UpgradeRules.BeanRate.GetValue(Math.Max(0, upgrades.beanRateLevel)) *
            (1 + Bonus(location, EmployeeBuffType.BeanGeneration, null, staffById, staffLevel));
        p.beanLimit = UpgradeRules.BeanLimit.GetValue(Math.Max(0, upgrades.beanLimitLevel)) *
            (1 + Bonus(location, EmployeeBuffType.BeanStorage, null, staffById, staffLevel));
        double demand = 0;
        foreach (var slot in location.machines)
        {
            var machine = slot == null ? null : machineById(slot.coffeeMakerId);
            var item = new EmployeeMachineProduction { machineId = slot == null ? null : slot.coffeeMakerId };
            p.machines.Add(item);
            if (machine == null || machine.brewTimeSeconds <= 0 || !Finite(machine.brewTimeSeconds) ||
                !Finite(machine.sellPrice) || !Finite(machine.beansRequired)) continue;
            double speed = 1 + Bonus(location, EmployeeBuffType.BrewingSpeed, null, staffById, staffLevel) +
                Bonus(location, EmployeeBuffType.EspressoVirtuoso, machine, staffById, staffLevel);
            double cycles = Math.Max(0, speed) / machine.brewTimeSeconds;
            float reduction = Mathf.Clamp(Bonus(location, EmployeeBuffType.BeanCostReduction, null, staffById, staffLevel) +
                Bonus(location, EmployeeBuffType.ArcaneEfficiency, machine, staffById, staffLevel), 0, maxCostReduction);
            double value = machine.sellPrice * UpgradeRules.SalePrice.GetValue(Math.Max(0, upgrades.sellPriceLevel)) *
                (1 + Bonus(location, EmployeeBuffType.SalePrice, null, staffById, staffLevel) +
                Bonus(location, EmployeeBuffType.HouseBlendExpert, machine, staffById, staffLevel) +
                Bonus(location, EmployeeBuffType.ManaResonance, machine, staffById, staffLevel));
            float tips = Mathf.Clamp(Bonus(location, EmployeeBuffType.TipChance, null, staffById, staffLevel), 0, maxTipChance);
            item.saleValue = Math.Max(0, value) * (1 + tips * tipBonus);
            item.beansPerSecond = cycles * Math.Max(0, machine.beansRequired) * (1 - reduction);
            item.goldPerSecond = cycles * item.saleValue;
            demand += item.beansPerSecond;
        }
        double factor = p.efficiency * (demand > 0 ? Math.Min(1, Math.Max(0, p.beanSupply) / demand) : 1);
        foreach (var item in p.machines)
        {
            item.goldPerSecond *= factor;
            item.beansPerSecond *= factor;
            p.goldPerSecond += item.goldPerSecond;
        }
        return Valid(p) ? p : new EmployeeProduction();
    }

    public static bool Valid(EmployeeProduction p)
    {
        if (p == null || p.staffCount < 0 || p.staffCount > 3 || !Finite(p.efficiency) || p.efficiency < 0 || p.efficiency > 1 ||
            !Finite(p.beanSupply) || p.beanSupply < 0 || !Finite(p.beanLimit) || p.beanLimit < 0 ||
            !Finite(p.goldPerSecond) || p.goldPerSecond < 0 || p.machines == null || p.staffIds == null) return false;
        double total = 0, demand = 0;
        foreach (var m in p.machines)
        {
            if (m == null || !Finite(m.goldPerSecond) || m.goldPerSecond < 0 || !Finite(m.beansPerSecond) || m.beansPerSecond < 0 ||
                !Finite(m.saleValue) || m.saleValue < 0 || (p.staffCount == 0 && (m.goldPerSecond != 0 || m.beansPerSecond != 0))) return false;
            total += m.goldPerSecond; demand += m.beansPerSecond;
        }
        return Finite(total) && Math.Abs(total - p.goldPerSecond) <= Math.Max(1, total) * .0000001 &&
            demand <= p.beanSupply + Math.Max(1, p.beanSupply) * .0000001 &&
            (p.staffCount > 0 || (p.efficiency == 0 && p.goldPerSecond == 0));
    }

    private static float Bonus(LocationState location, EmployeeBuffType type, CMData machine, Func<string, GCData> staffById, Func<GCData, int> level)
    {
        float bonus = 0;
        if (location.staffIds == null) return bonus;
        var used = new HashSet<string>();
        for (int i = 0; i < Math.Min(3, location.staffIds.Count); i++)
        {
            string id = location.staffIds[i];
            if (string.IsNullOrEmpty(id) || !used.Add(id)) continue;
            var staff = staffById(id);
            if (staff != null && level(staff) > 0 && staff.BuffType == type && staff.AppliesTo(machine)) bonus += staff.GetBuffBonus(level(staff));
        }
        return bonus;
    }

    public static double OfflineSeconds(long checkpoint, long now, int cap) => checkpoint <= 0 ? 0 :
        Math.Min(Math.Max(0, (double)now - checkpoint), Math.Max(0, cap));
}
