using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using MaxMind.Db;
using Newtonsoft.Json;
using System.Net;
using System.Collections.Concurrent;
using src.player;
using src.player.skills;

namespace src.utils
{
    public static class Localization
    {
        private static readonly string languagesFolderPath = Path.Combine(jRandomSkills.Instance.ModuleDirectory, "languages");
        private static readonly ConcurrentDictionary<string, ConcurrentDictionary<string, string>> _translations = [];

        private static readonly string playersLanguageFileName = "playersLanguage.json";
        private static readonly string configsFolderPath = Path.Combine(jRandomSkills.Instance.ModuleDirectory, "configs");
        private static ConcurrentDictionary<ulong, string> _playersLanguage = [];
        private static string _lastSavedPlayersJson = string.Empty;
        private static readonly string geoliteFilePath = Path.Combine(jRandomSkills.Instance.ModuleDirectory, "packages", "GeoLite2-Country.mmdb");

        private static string defaultLangCode = "en";

        private static readonly Dictionary<Skills, string> skillKeys = BuildSkillKeys("");
        private static readonly Dictionary<Skills, string> skillDescKeys = BuildSkillKeys("_desc");
        private static readonly Dictionary<Skills, string> skillDesc2Keys = BuildSkillKeys("_desc2");

        private static Dictionary<Skills, string> BuildSkillKeys(string suffix)
        {
            var map = new Dictionary<Skills, string>();
            foreach (Skills skill in Enum.GetValues<Skills>())
                map[skill] = skill.ToString().ToLowerInvariant() + suffix;
            return map;
        }

        private static string SkillKey(Skills skill) => skillKeys.TryGetValue(skill, out var k) ? k : skill.ToString().ToLowerInvariant();
        private static string SkillDescKey(Skills skill) => skillDescKeys.TryGetValue(skill, out var k) ? k : skill.ToString().ToLowerInvariant() + "_desc";
        private static string SkillDesc2Key(Skills skill) => skillDesc2Keys.TryGetValue(skill, out var k) ? k : skill.ToString().ToLowerInvariant() + "_desc2";

        private static readonly ConcurrentDictionary<(Skills Skill, string Lang, double Chance), string> _skillNameCache = [];
        private static readonly ConcurrentDictionary<(Skills Skill, string Lang, double Chance), string> _skillDescCache = [];
        private static readonly ConcurrentDictionary<(Skills Skill, string Lang, double Chance), string> _skillDescHudCache = [];
        public const string HudValueColor = "#9fe8ff";

        private static readonly ConcurrentDictionary<Skills, Func<object[]>> _skillDescArgs = [];

        private const double NoChance = double.NegativeInfinity;

        public static void RegisterDescriptionArgs(Skills skill, Func<object[]> args)
        {
            _skillDescArgs[skill] = args;
            _skillDescCache.Clear();
            _skillDescHudCache.Clear();
        }

        public static void Load()
        {
            _translations.Clear();
            _playersLanguage.Clear();
            _lastSavedPlayersJson = string.Empty;
            _skillNameCache.Clear();
            _skillDescCache.Clear();
            _skillDescHudCache.Clear();
            SetLangCode();
            LoadAllLanguages();
            LoadPlayersLanguage();
        }

        private static void SetLangCode()
        {
            defaultLangCode = Config.LoadedConfig.LanguageSystem.DefaultLangCode;
        }

        private static void LoadAllLanguages()
        {
            if (!Directory.Exists(languagesFolderPath))
                return;

            foreach (var file in Directory.GetFiles(languagesFolderPath, "*.json"))
                LoadLanguage(file);
        }

        private static void LoadLanguage(string langPath)
        {
            if (!File.Exists(langPath))
                return;

            var code = Path.GetFileNameWithoutExtension(langPath).ToLowerInvariant();

            // One broken language file must not take the whole plugin down.
            try
            {
                var jsonText = File.ReadAllText(langPath);
                var translations = JsonConvert.DeserializeObject<ConcurrentDictionary<string, string>>(jsonText);

                if (translations != null)
                {
                    string redColor = ChatColors.Red.ToString();
                    string? altButton = Config.LoadedConfig.AlternativeSkillButton;
                    foreach (var tkey in translations.Keys.ToList())
                    {
                        var val = (translations[tkey] ?? "").Replace("CHATCOLORS.RED", redColor);
                        if (!string.IsNullOrEmpty(altButton))
                            val = val.Replace("css_useSkill", $"css_useSkill/{altButton}");
                        translations[tkey] = val;
                    }
                    _translations.AddOrUpdate(code, translations, (k, v) => translations);
                }
            }
            catch (Exception ex)
            {
                Server.PrintToConsole($"[jRandomSkills] Failed to load language file '{Path.GetFileName(langPath)}': {ex.Message}");
                Debug.WriteToDebug($"Failed to load language file '{langPath}': {ex}");
            }
        }

        /// <summary>
        /// Exact (whole-token, case-insensitive) match of an ISO country/language code in the configured
        /// comma separated list. A plain string.Contains would also match substrings ("A" in "AU").
        /// </summary>
        public static bool IsoCodesContain(string? isoCodes, string? code)
        {
            if (string.IsNullOrWhiteSpace(isoCodes) || string.IsNullOrWhiteSpace(code)) return false;
            foreach (var token in isoCodes.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
                if (token.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public static bool HasTranslation(string code)
        {
            return _translations.ContainsKey(code.ToLowerInvariant());
        }

        public static string[] LoadedLanguages() => [.. _translations.Keys.Order(StringComparer.Ordinal)];

        public static string LangCodeOf(CCSPlayerController player) => GetLangCode(player);

        public static string GetSkillName(this CCSPlayerController player, Skills skill, float? chance = null)
        {
            string langCode = GetLangCode(player);

            bool cacheable = !Illiterate.CheckIlliterateSkill(player);
            var cacheKey = (skill, langCode, chance == null ? NoChance : Math.Round((double)chance, 2));

            if (cacheable && _skillNameCache.TryGetValue(cacheKey, out var cached))
                return cached;

            string result = BuildSkillName(player, skill, chance, langCode);

            if (cacheable)
                _skillNameCache[cacheKey] = result;

            return result;
        }

        private static string BuildSkillName(CCSPlayerController player, Skills skill, float? chance, string langCode)
        {
            if (chance == null)
            {
                var translation = GetTranslation(SkillKey(skill), langCode);
                if (!translation.Contains("{0}"))
                    return translation;

                if (!translation.Contains(' '))
                    return translation.Replace("{0}", "").Trim();

                var parts = translation.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var filtered = parts.Where(p => !p.Contains("{0}"));
                return string.Join(' ', filtered);
            }

            var value = Math.Round((double)(chance ?? 1), 2);
            var skillNameText = GetTranslation(SkillKey(skill), langCode, player, true, value);
            if (skillNameText.Contains('%')) skillNameText = skillNameText.Replace(value.ToString(), Math.Round(value * 100, 0).ToString());
            return skillNameText;
        }

        public static string GetSkillDescription(this CCSPlayerController player, Skills skill, float? chance = null)
        {
            return GetSkillDescriptionCached(player, skill, chance, false);
        }

        public static string GetSkillDescriptionHud(this CCSPlayerController player, Skills skill, float? chance = null)
        {
            return GetSkillDescriptionCached(player, skill, chance, true);
        }

        private static string GetSkillDescriptionCached(CCSPlayerController player, Skills skill, float? chance, bool hud)
        {
            string langCode = GetLangCode(player);

            bool cacheable = !Illiterate.CheckIlliterateSkill(player);
            var cacheKey = (skill, langCode, chance == null ? NoChance : Math.Round((double)chance, 2));
            var cache = hud ? _skillDescHudCache : _skillDescCache;

            if (cacheable && cache.TryGetValue(cacheKey, out var cached))
                return cached;

            string result = BuildSkillDescription(player, skill, chance, langCode, hud && cacheable);
            if (hud && cacheable)
                result = GlueHudValues(result);

            if (!cacheable)
                return Illiterate.GetRandomText(result) ?? "";

            cache[cacheKey] = result;
            return result;
        }

        private static readonly System.Text.RegularExpressions.Regex HudPrefixRegex = new($"(?<![A-Za-z])([-x%+$]+)(<font color='{HudValueColor}'>)", System.Text.RegularExpressions.RegexOptions.Compiled);
        private static readonly System.Text.RegularExpressions.Regex HudSuffixRegex = new("</font>(%)", System.Text.RegularExpressions.RegexOptions.Compiled);

        public static string GlueHudValues(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.Contains(HudValueColor)) return text;
            text = HudPrefixRegex.Replace(text, "$2$1");
            return HudSuffixRegex.Replace(text, "$1</font>");
        }

        private static object HudValue(object value, bool hud)
        {
            return hud ? $"<font color='{HudValueColor}'>{value}</font>" : value;
        }

        private static string BuildSkillDescription(CCSPlayerController player, Skills skill, float? chance, string langCode, bool hud)
        {
            if (_skillDescArgs.TryGetValue(skill, out var argsProvider))
            {
                var template = GetTranslation(SkillDescKey(skill), langCode);
                try
                {
                    var args = argsProvider();
                    if (hud)
                        for (int i = 0; i < args.Length; i++)
                            args[i] = HudValue(Convert.ToString(args[i], System.Globalization.CultureInfo.InvariantCulture) ?? "", true);
                    return string.Format(System.Globalization.CultureInfo.InvariantCulture, template, args);
                }
                catch (FormatException) { return template; }
            }

            if (chance == null)
            {
                var translation = GetTranslation(SkillDescKey(skill), langCode);
                if (!translation.Contains("{0}"))
                    return translation;

                if (!translation.Contains(' '))
                    return translation.Replace("{0}", "").Trim();

                var parts = translation.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var filtered = parts.Where(p => !p.Contains("{0}"));
                return string.Join(' ', filtered);
            }

            var desc2Key = SkillDesc2Key(skill);
            var desc2Template = GetTranslation(desc2Key, langCode, null, false);
            if (desc2Template == desc2Key)
                return player.GetTranslationWithoutIlliterate(SkillDescKey(skill));

            var value = Math.Round((double)(chance ?? 1), 2);
            string shown = desc2Template.Contains('%')
                ? Math.Round(value * 100, 0).ToString(System.Globalization.CultureInfo.InvariantCulture)
                : value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            return GetTranslation(desc2Key, langCode, player, false, HudValue(shown, hud));
        }

        public static void PrintTranslationToChatAll(string message, string[]? key, bool useIlliterate = true, params object[][]? args)
        {
            foreach (var player in Utilities.GetPlayers().Where(p => !p.IsBot))
            {
                string langCode = GetLangCode(player);
                if (key == null)
                {
                    player.PrintToChat(message);
                    continue;
                }

                // A List (not a ConcurrentBag) keeps the translations in key order for string.Format.
                List<string> translations = new(key.Length);
                for (int i = 0; i < key.Length; i++)
                {
                    object[] currentArgs = args != null && i < args.Length ? args[i] : [];
                    string translation = GetTranslation(key[i], langCode, null, useIlliterate, currentArgs);
                    translations.Add(translation);
                }

                try { player.PrintToChat(string.Format(message, [.. translations])); }
                catch (FormatException ex) { Debug.WriteToDebug($"PrintTranslationToChatAll format error: {ex.Message}"); }
            }
        }

        public static string GetTranslation(this CCSPlayerController player, string key, params object[] args)
        {
            string langCode = GetLangCode(player);
            return GetTranslation(key, langCode, player, true, args);
        }

        public static string GetTranslationWithoutIlliterate(this CCSPlayerController player, string key, params object[] args)
        {
            string langCode = GetLangCode(player);
            return GetTranslation(key, langCode, player, false, args);
        }

        public static string GetTranslationWithoutIlliterate(string key)
        {
            return GetTranslation(key, null, null, false);
        }

        public static string GetTranslation(string key, string? langCode = null, CCSPlayerController? player = null, bool useIlliterate = true, params object[] args)
        {
            langCode ??= defaultLangCode;
            if (_translations.TryGetValue(langCode, out var langDict) && langDict.TryGetValue(key, out var translation))
                if (args.Length != 0 && args[0]?.ToString() == "welcome")
                    return translation;
                else
                {
                    string output = translation;
                    if (args.Length != 0)
                    {
                        try { output = string.Format(translation, args); }
                        catch (FormatException ex)
                        {
                            Debug.WriteToDebug($"Bad format in translation '{key}' ({langCode}): {ex.Message}");
                        }
                    }

                    if (useIlliterate && Illiterate.CheckIlliterateSkill(player))
                        return Illiterate.GetRandomText(output)!;
                    return output;
                }

            if (langCode != defaultLangCode)
                return GetTranslation(key, null, player, useIlliterate, args);
            return key;
        }

        // Resolves and caches the player's language at connect time, so the GeoLite
        // database lookup never runs on the tick path.
        public static void PreResolveLanguage(CCSPlayerController? player)
        {
            if (player == null || !player.IsValid || player.IsBot) return;
            lock (langCacheLock)
                langCache.Remove(player.Handle);
            GetLangCode(player);
        }

        private static bool _geoLiteBroken = false;

        private static readonly object langCacheLock = new();
        private static readonly Dictionary<nint, string> langCache = [];
        private static int langCacheTick = -100000;

        private static string GetLangCode(CCSPlayerController? player)
        {
            if (player == null) return defaultLangCode;

            nint handle = player.Handle;
            int tick = SkillUtils.Tick;
            lock (langCacheLock)
            {
                if (tick < langCacheTick || tick - langCacheTick >= 64)
                {
                    langCacheTick = tick;
                    langCache.Clear();
                }
                else if (handle != nint.Zero && langCache.TryGetValue(handle, out var cached))
                    return cached;
            }

            string code = ResolveLangCode(player);
            if (handle != nint.Zero)
                lock (langCacheLock)
                    langCache[handle] = code;
            return code;
        }

        private static string ResolveLangCode(CCSPlayerController player)
        {
            if (!player.IsValid || player.IsBot) return defaultLangCode;

            string? fileLangCode = GetLangCodeFromFile(player.SteamID);
            if (!string.IsNullOrEmpty(fileLangCode))
                return fileLangCode;

            if (Config.LoadedConfig.LanguageSystem.DisableGeoLite == true || _geoLiteBroken)
                return defaultLangCode;

            string? geoliteLandCode;
            try
            {
                geoliteLandCode = GetLangCodeFromDatabase(GetPlayerIP(player)) ?? defaultLangCode;
            }
            catch (Exception ex)
            {
                // MaxMind.Db can fail to load (e.g. hot-reload while the old AssemblyLoadContext is
                // unloading) or the .mmdb can be corrupt; fall back to the default language and stop
                // trying for the rest of the session instead of throwing every HUD tick.
                _geoLiteBroken = true;
                Server.PrintToConsole($"[jRandomSkills] GeoLite lookup disabled for this session: {ex.GetType().Name}: {ex.Message}");
                geoliteLandCode = defaultLangCode;
            }

            ChangePlayerLanguage(player, geoliteLandCode);
            return geoliteLandCode;
        }

        private static string? GetPlayerIP(CCSPlayerController? player)
        {
            if (player == null) return null;
            var playerIP = player.IpAddress;
            if (playerIP == null) return null;
            string[] parts = playerIP.Split(':');
            return parts.Length > 1 ? parts[0] : playerIP;
        }

        // NoInlining keeps the MaxMind.Db type references out of GetLangCode, so an assembly-load
        // failure surfaces inside the try/catch at the call site instead of when GetLangCode is JITed.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static string? GetLangCodeFromDatabase(string? playerIP)
        {
            if (string.IsNullOrEmpty(playerIP)) return null;
            if (!File.Exists(geoliteFilePath)) return null;
            using var reader = new Reader(geoliteFilePath);

            if (!IPAddress.TryParse(playerIP, out var ip))
                return null;

            var data = reader.Find<ConcurrentDictionary<string, object>>(ip);
            if (data == null || data.IsEmpty) return null;

            if (data.TryGetValue("country", out var _country) && _country is Dictionary<string, object> country)
                if (country.TryGetValue("iso_code", out var _isoCode) && _isoCode is string isoCode)
                {
                    string fileName = Config.LoadedConfig.LanguageSystem.DefaultLangCode;
                    foreach (var langInfo in Config.LoadedConfig.LanguageSystem.LanguageInfos)
                        if (IsoCodesContain(langInfo.IsoCodes, isoCode))
                            fileName = langInfo.FileName;
                    if (_translations.ContainsKey(fileName))
                        return fileName;
                }
            return null;
        }

        private static void LoadPlayersLanguage()
        {
            string filePath = Path.Combine(configsFolderPath, playersLanguageFileName);
            if (!File.Exists(filePath))
                return;

            var jsonText = File.ReadAllText(filePath);
            if (string.IsNullOrWhiteSpace(jsonText))
                return;

            bool legacyFormat = false;
            var loaded = new ConcurrentDictionary<ulong, string>();

            try
            {
                var root = Newtonsoft.Json.Linq.JObject.Parse(jsonText);
                foreach (var property in root.Properties())
                {
                    if (property.Value is Newtonsoft.Json.Linq.JArray steamIds)
                    {
                        foreach (var steamId in steamIds)
                            if (ulong.TryParse(steamId.ToString(), out ulong grouped) && grouped != 0)
                                loaded[grouped] = property.Name;
                    }
                    else
                    {
                        legacyFormat = true;
                        if (ulong.TryParse(property.Name, out ulong flat) && flat != 0)
                            loaded[flat] = property.Value.ToString();
                    }
                }
            }
            catch
            {
                Server.PrintToConsole($"[jRandomSkills] {playersLanguageFileName} could not be parsed, starting empty.");
                return;
            }

            _playersLanguage = loaded;

            if (legacyFormat)
            {
                Server.PrintToConsole($"[jRandomSkills] {playersLanguageFileName} converted to the grouped format ({_playersLanguage.Count} players).");
                SavePlayersLanguage();
            }
            else
                _lastSavedPlayersJson = BuildPlayersJson();
        }

        private static string BuildPlayersJson()
        {
            var grouped = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);

            foreach (var entry in _playersLanguage)
            {
                if (entry.Key == 0 || string.IsNullOrEmpty(entry.Value)) continue;

                if (!grouped.TryGetValue(entry.Value, out var steamIds))
                    grouped[entry.Value] = steamIds = [];

                steamIds.Add(entry.Key.ToString());
            }

            foreach (var steamIds in grouped.Values)
                steamIds.Sort(StringComparer.Ordinal);

            return JsonConvert.SerializeObject(grouped);
        }

        private static void SavePlayersLanguage()
        {
            var json = BuildPlayersJson();

            if (json == null || json == _lastSavedPlayersJson)
                return;

            Directory.CreateDirectory(configsFolderPath);
            File.WriteAllText(Path.Combine(configsFolderPath, playersLanguageFileName), json);
            _lastSavedPlayersJson = json;
        }

        private static string? GetLangCodeFromFile(ulong? playerSteamID)
        {
            if (playerSteamID == null || playerSteamID == 0) return null;
            if (_playersLanguage.TryGetValue((ulong)playerSteamID, out var langCode))
                return langCode;
            return null;
        }

        public static void ChangePlayerLanguage(CCSPlayerController? player, string language)
        {
            if (player == null || !player.IsValid || player.SteamID == 0) return;
            if (string.IsNullOrEmpty(language)) return;

            _playersLanguage.AddOrUpdate(player.SteamID, language, (k, v) => language);
            lock (langCacheLock)
                langCache.Clear();
            SavePlayersLanguage();
        }
    }
}
