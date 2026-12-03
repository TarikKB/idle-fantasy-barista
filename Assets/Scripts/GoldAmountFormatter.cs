using System;
using System.Globalization;

public static class GoldAmountFormatter
{
    private static readonly string[] Suffixes = { "", "K", "M", "B", "T" };

    private static string GetSuffix(int tier)
    {
        if (tier < Suffixes.Length) return Suffixes[tier];

        int index = tier - Suffixes.Length + 1;
        string suffix = "";
        while (index > 0)
        {
            index--;
            suffix = (char)('a' + index % 26) + suffix;
            index /= 26;
        }
        return suffix;
    }

    public static string Format(double amount)
    {
        if (double.IsNaN(amount) || double.IsInfinity(amount)) return "—";

        double magnitude = Math.Abs(amount);
        string sign = amount < 0 ? "-" : "";
        if (magnitude < 1000)
            return sign + Math.Floor(magnitude).ToString("0", CultureInfo.InvariantCulture);

        int tier = 0;
        double divisor = 1;
        // Stop at 10^306 to keep the divisor finite for every double value.
        while (magnitude / divisor >= 1000 && tier < 102)
        {
            divisor *= 1000;
            tier++;
        }

        double scaled = magnitude / divisor;
        int decimals = scaled < 10 ? 2 : scaled < 100 ? 1 : 0;
        double factor = decimals == 2 ? 100 : decimals == 1 ? 10 : 1;
        // Truncate in original units to avoid 1150 / 1000 * 100 becoming 114.999….
        double truncated = Math.Floor(magnitude / (divisor / factor)) / factor;
        string pattern = decimals == 2 ? "0.##" : decimals == 1 ? "0.#" : "0";
        return sign + truncated.ToString(pattern, CultureInfo.InvariantCulture) + GetSuffix(tier);
    }
}
