using System.Drawing;

namespace src.utils
{
    public enum Rarity
    {
        Common,
        Uncommon,
        Rare,
        Epic,
        Legendary
    }

    public static class RarityManager
    {
        private static readonly object rarityLock = new();
        private static Dictionary<Rarity, float> rarityPercentages = new()
        {
            { Rarity.Common, 70f },
            { Rarity.Uncommon, 14f },
            { Rarity.Rare, 10f },
            { Rarity.Epic, 5f },
            { Rarity.Legendary, 1f }
        };

        private static Dictionary<Rarity, float> vipRarityPercentages = new()
        {
            { Rarity.Common, 55f },
            { Rarity.Uncommon, 23f },
            { Rarity.Rare, 14f },
            { Rarity.Epic, 7f },
            { Rarity.Legendary, 1f }
        };

        public static readonly IReadOnlyDictionary<Rarity, string> DefaultColors = new Dictionary<Rarity, string>
        {
            { Rarity.Common, "#8BBFEB" },
            { Rarity.Uncommon, "#BE6BFE" },
            { Rarity.Rare, "#E314F1" },
            { Rarity.Epic, "#F14D4B" },
            { Rarity.Legendary, "#FFD900" }
        };

        private static Dictionary<Rarity, string> colors = new(DefaultColors);

        public static void SetColors(IDictionary<Rarity, string> source)
        {
            var table = new Dictionary<Rarity, string>(DefaultColors);
            foreach (var (rarity, color) in source)
                if (color.Length == 7 && color[0] == '#' && color.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0)
                    table[rarity] = color;
            colors = table;
        }

        public static Rarity Parse(string? rarity) => Enum.TryParse<Rarity>(rarity, true, out var parsed) && colors.ContainsKey(parsed) ? parsed : Rarity.Common;

        public static string ColorOf(string? rarity) => colors[Parse(rarity)];

        public static bool IsCustomColor(string color) =>
            colors.Values.Contains(color, StringComparer.OrdinalIgnoreCase) && !DefaultColors.Values.Contains(color, StringComparer.OrdinalIgnoreCase);

        public static bool VipIsLuckier
        {
            get
            {
                static float Luck(Dictionary<Rarity, float> table) => table.Sum(entry => (int)entry.Key * entry.Value);
                lock (rarityLock)
                    return Luck(vipRarityPercentages) > Luck(rarityPercentages);
            }
        }

        public static IReadOnlyDictionary<Rarity, float> RarityPercentages
        {
            get
            {
                lock (rarityLock)
                    return rarityPercentages.ToDictionary(k => k.Key, v => v.Value);
            }
        }

        public static void SetRarityPercentages(IDictionary<Rarity, float> percentages)
        {
            var table = Normalize(percentages);
            if (table == null) return;

            lock (rarityLock)
                rarityPercentages = table;
        }

        public static void SetVipRarityPercentages(IDictionary<Rarity, float> percentages)
        {
            var table = Normalize(percentages);
            if (table == null) return;

            lock (rarityLock)
                vipRarityPercentages = table;
        }

        // Accepts either percentages (70, 14, ...) or fractions (0.7, 0.14, ...); both are
        // rescaled so the table sums to 100.
        private static Dictionary<Rarity, float>? Normalize(IDictionary<Rarity, float> percentages)
        {
            if (percentages == null || percentages.Count == 0) return null;

            double sum = percentages.Values.Sum(v => (double)v);
            if (sum <= 0) return null;

            if (Math.Abs(sum - 100.0) <= 0.0001)
                return percentages.ToDictionary(k => k.Key, v => v.Value);

            var normalized = new Dictionary<Rarity, float>();
            foreach (var kv in percentages)
                normalized[kv.Key] = (float)((kv.Value / sum) * 100.0);

            return normalized;
        }

        public static (double, Rarity) RollRarity(bool vip = false)
        {
            double roll = Random.Shared.NextDouble() * 100.0;
            double accum = 0.0;

            lock (rarityLock)
            {
                var table = vip ? vipRarityPercentages : rarityPercentages;

                foreach (var r in Enum.GetValues(typeof(Rarity)).Cast<Rarity>())
                {
                    float chance = table.TryGetValue(r, out var val) ? val : 0f;
                    accum += chance;
                    if (roll <= accum)
                        return (roll, r);
                }
            }

            return (roll, Rarity.Common);
        }
    }
}
