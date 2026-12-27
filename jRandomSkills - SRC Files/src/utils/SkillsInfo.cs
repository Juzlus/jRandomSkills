using CounterStrikeSharp.API.Modules.Utils;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using src.player;
using System.Collections.Concurrent;
using System.Reflection;
using static src.jRandomSkills;

namespace src.utils
{
    public static class SkillsInfo
    {
        private static readonly string configsFolder = Path.Combine(Instance.ModuleDirectory, "configs");
        private static readonly string configPath = Path.Combine(configsFolder, "skillsInfo.json");
        private static readonly object fileLock = new();

        private static SkillsInfoModel config = LoadSkillsInfo();
        public static SkillsInfoModel LoadedConfig => config;

        private static SkillsInfoModel? _indexedConfig;
        private static ConcurrentDictionary<string, DefaultSkillInfo> _byName = new();
        private static readonly ConcurrentDictionary<(Type Type, string Key), MemberInfo?> _memberCache = new();
        private static readonly ConcurrentDictionary<(DefaultSkillInfo Config, string Key, Type Target), object?> _valueCache = new();

        public static SkillsInfoModel LoadSkillsInfo()
        {
            lock (fileLock)
            {
                var newConfig = new SkillsInfoModel();

                Instance.Logger.LogInformation("skillsInfo path: {Path} (exists={Exists}, defaults built={Built})",
                    configPath, File.Exists(configPath), newConfig.Count);

                if (!File.Exists(configPath))
                {
                    Instance.Logger.LogError("skillsInfo.json NOT FOUND at the path above; a fresh file with defaults is being written.");
                    SaveConfig(newConfig);
                    return config = newConfig;
                }

                try
                {
                    string json;
                    using (var fs = new FileStream(configPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var sr = new StreamReader(fs))
                        json = sr.ReadToEnd();

                    var root = JsonConvert.DeserializeObject<JArray>(json);
                    bool needsRewrite = root == null;
                    bool populateFailed = false;
                    var present = new HashSet<string>(StringComparer.Ordinal);

                    if (root != null)
                        foreach (var skillObj in root)
                        {
                            var name = skillObj["Name"]?.ToString();
                            if (string.IsNullOrEmpty(name)) continue;

                            var instance = newConfig.FirstOrDefault(x => x.Name == name.ToString());
                            if (instance == null) continue;

                            present.Add(name);

                            if (skillObj is JObject current && HasMissingKeys(current, instance))
                                needsRewrite = true;

                            try
                            {
                                JsonConvert.PopulateObject(skillObj.ToString(), instance);
                            }
                            catch (Exception ex)
                            {
                                populateFailed = true;
                                Instance.Logger.LogError("skillsInfo.json: \"{Name}\" could not be read ({Message}); its defaults are kept.", name, ex.Message);
                            }
                        }

                    if (newConfig.Any(s => !string.IsNullOrEmpty(s.Name) && !present.Contains(s.Name)))
                        needsRewrite = true;

                    Instance.Logger.LogInformation("skillsInfo.json read: {Read} entries, {Matched} matched a known skill, rewrite={Rewrite}",
                        root?.Count ?? 0, present.Count, needsRewrite);

                    if (populateFailed)
                        Instance.Logger.LogError("skillsInfo.json was not rewritten because some entries failed to load; fix them before reloading.");
                    else if (needsRewrite)
                    {
                        SaveConfig(newConfig);
                        Instance.Logger.LogInformation("skillsInfo.json was missing keys; rewritten with the defaults filled in.");
                    }
                }
                catch (Exception ex)
                {
                    Instance.Logger.LogError("Error when loading the skills info file: {Message}", ex.Message);

                    if (config != null)
                    {
                        Instance.Logger.LogError("skillsInfo.json was not applied; the previously loaded skill settings are kept.");
                        return config;
                    }
                }

                return config = newConfig;
            }
        }

        private static bool HasMissingKeys(JObject current, DefaultSkillInfo expectedInstance)
        {
            var expected = JObject.FromObject(expectedInstance);

            foreach (var property in expected.Properties())
                if (current[property.Name] == null) return true;

            return false;
        }

        public static void SaveConfig(SkillsInfoModel config)
        {
            lock (fileLock)
            {
                try
                {
                    Directory.CreateDirectory(configsFolder);
                    string json = JsonConvert.SerializeObject(config, Formatting.Indented);

                    string tempPath = $"{configPath}.temp";
                    File.WriteAllText(tempPath, json);

                    File.Move(tempPath, configPath, overwrite: true);
                }
                catch (Exception ex)
                {
                    Instance.Logger.LogError("Error when saving the skills info file: {Message}", ex.Message);
                }
            }
        }

        public static DefaultSkillInfo? GetSkillConfig(Skills skill)
        {
            if (config == null) return null;

            EnsureIndex();
            return _byName.TryGetValue(SkillNames.Get(skill), out var skillConfig) ? skillConfig : null;
        }

        public static T GetValue<T>(Skills skill, string key) => GetValueByName<T>(SkillNames.Get(skill), key);

        public static T GetValue<T>(object skill, string key) => GetValueByName<T>(skill is Skills s ? SkillNames.Get(s) : skill.ToString()!, key);

        private static T GetValueByName<T>(string name, string key)
        {
            if (config == null) return default!;

            EnsureIndex();
            if (!_byName.TryGetValue(name, out var skillConfig) || skillConfig == null)
                return default!;

            object? cached = _valueCache.GetOrAdd((skillConfig, key, typeof(T)), k => Resolve(k.Config, k.Key, k.Target));
            return cached == null ? default! : (T)cached;
        }

        private static object? Resolve(DefaultSkillInfo skillConfig, string key, Type targetType)
        {
            var member = _memberCache.GetOrAdd((skillConfig.GetType(), key), k =>
            {
                MemberInfo? m = k.Type.GetProperty(k.Key, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                m ??= k.Type.GetField(k.Key, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                return m;
            });

            object? value = member switch
            {
                PropertyInfo p => p.GetValue(skillConfig),
                FieldInfo f => f.GetValue(skillConfig),
                _ => null
            };

            if (value == null) return null;

            Type? underlyingType = Nullable.GetUnderlyingType(targetType);
            return Convert.ChangeType(value, underlyingType ?? targetType);
        }

        private static void EnsureIndex()
        {
            if (ReferenceEquals(_indexedConfig, config)) return;

            var dict = new ConcurrentDictionary<string, DefaultSkillInfo>();
            foreach (var s in config)
                dict[s.Name] = s;

            _byName = dict;
            _indexedConfig = config;
            _memberCache.Clear();
            _valueCache.Clear();
        }

        // A List (not a ConcurrentBag): the bag enumerates last-in-first-out, which wrote skillsInfo.json in
        // reverse order. Skills are sorted by name so the file layout is stable and diff friendly.
        public class SkillsInfoModel : List<DefaultSkillInfo>
        {
            public string Name { get; set; } = "Default";
            public SkillsInfoModel()
            {
                AddRange(
                    Assembly.GetExecutingAssembly().GetTypes()
                        .Where(t => typeof(DefaultSkillInfo).IsAssignableFrom(t) && t.Name == "SkillConfig")
                        .Select(t =>
                        {
                            var ctor = t.GetConstructors().FirstOrDefault(c => c.GetParameters().All(p => p.IsOptional));
                            if (ctor == null) return null;
                            var args = ctor.GetParameters().Select(p => Type.Missing).ToArray();
                            return ctor.Invoke(args) as DefaultSkillInfo;
                        })
                        .Where(instance => instance != null)
                        .Cast<DefaultSkillInfo>()
                        .OrderBy(instance => instance.Name, StringComparer.Ordinal));
            }
        }

        public class DefaultSkillInfo(Skills skill, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Common, bool disableOnPistolRound = false, int minPlayer = 0)
        {
            public bool NeedsTeammates { get; set; } = needsTeammates;
            public bool DisableOnFreezeTime { get; set; } = disableOnFreezeTime;
            public bool DisableOnPistolRound { get; set; } = disableOnPistolRound;
            public int OnlyTeam { get; set; } = (int)onlyTeam;
            [JsonIgnore]
            public string Color => skill == Skills.None ? "#FFFFFF" : RarityManager.ColorOf(Rarity);
            public bool Active { get; set; } = active;
            public string Name { get; set; } = skill.ToString();
            public float? HudDuration { get; set; } = hudDuration;
            public float? DescriptionHudDuration { get; set; } = descriptionHudDuration;
            public string RequiredPermission { get; set; } = requiredPermission;
            public int MaxPerServer { get; set; } = maxPerServer;
            public int MinPlayer { get; set; } = minPlayer;
            public string Rarity { get; set; } = rarity.ToString();
        }

    }

    public static class SkillNames
    {
        private static readonly string[] names = BuildNames();

        private static string[] BuildNames()
        {
            var values = Enum.GetValues<Skills>();
            int max = 0;
            foreach (var value in values)
                if ((int)value > max) max = (int)value;

            var table = new string[max + 1];
            foreach (var value in values)
                table[(int)value] = value.ToString();

            return table;
        }

        public static string Get(Skills skill)
        {
            int index = (int)skill;
            if (index < 0 || index >= names.Length) return skill.ToString();
            return names[index] ?? skill.ToString();
        }
    }
}