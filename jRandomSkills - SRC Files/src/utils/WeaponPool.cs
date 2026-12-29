namespace src.utils
{
    public static class WeaponPool
    {
        private static readonly object buildLock = new();
        private static bool built;

        private static HashSet<string> rifles = new(StringComparer.Ordinal);
        private static HashSet<string> pistols = new(StringComparer.Ordinal);
        private static HashSet<string> grenades = new(StringComparer.Ordinal);
        private static HashSet<string> all = new(StringComparer.Ordinal);

        public static HashSet<string> Rifles { get { Build(); return rifles; } }
        public static HashSet<string> Pistols { get { Build(); return pistols; } }
        public static HashSet<string> Grenades { get { Build(); return grenades; } }
        public static HashSet<string> All { get { Build(); return all; } }

        public static bool IsGrenade(string? weapon) => weapon != null && Grenades.Contains(Normalize(weapon));

        public static string Normalize(string weapon)
        {
            if (string.IsNullOrEmpty(weapon)) return string.Empty;
            return weapon.StartsWith("weapon_", StringComparison.Ordinal) ? weapon : "weapon_" + weapon;
        }

        public static void Invalidate()
        {
            lock (buildLock) built = false;
        }

        private static void Build()
        {
            if (built) return;

            lock (buildLock)
            {
                if (built) return;

                var pools = Config.LoadedConfig?.Weapons;

                rifles = Collect(pools?.Rifle);
                pistols = Collect(pools?.Pistol);
                grenades = Collect(pools?.Grenade);

                all = new HashSet<string>(rifles, StringComparer.Ordinal);
                all.UnionWith(pistols);

                built = true;
            }
        }

        private static HashSet<string> Collect(List<string>? source)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (source == null) return set;

            foreach (var entry in source)
            {
                if (string.IsNullOrWhiteSpace(entry)) continue;
                set.Add(Normalize(entry.Trim()));
            }

            return set;
        }
    }
}
