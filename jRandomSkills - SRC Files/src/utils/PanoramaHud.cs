using System.Net;
using System.Text.RegularExpressions;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Extensions;
using src.player;
using src.player.skills;
using static src.jRandomSkills;

namespace src.utils
{
    public static partial class PanoramaHud
    {
        private const string ScopeId = "js-scope";
        private const string SkillId = "js-skill";
        private const string MenuId = "js-menu";
        private const string IconId = "js-si";
        private const string MenuIconId = "js-mi";
        private const string OffClass = "js-off";
        private const int SegmentSlots = 6;
        private const int OneLineChars = 40;
        private const int LongTextChars = 130;
        private const long StatusCard = 1L << 62;
        private const int CurseSlots = 5;
        private const int CurseFadeTicks = 30;
        private const int CurseEntering = -1;
        private const int BanSlots = 3;
        private const int LookTicks = 64;
        private const int MenuSlots = 10;
        private const int HideAfterTicks = 12;
        private const int ParseCacheLimit = 1024;
        private static readonly string[] DescIds = [.. Enumerable.Range(0, SegmentSlots).Select(i => "js-sd" + i)];
        private static readonly string[] StatusIds = [.. Enumerable.Range(0, SegmentSlots).Select(i => "js-ss" + i)];
        private static readonly string[] CurseIds = [.. Enumerable.Range(0, CurseSlots).Select(i => "js-c" + i)];
        private static readonly string[] CurseIconIds = [.. Enumerable.Range(0, CurseSlots).Select(i => "js-ci" + i)];
        private static readonly string[] BanIds = [.. Enumerable.Range(0, BanSlots).Select(i => "js-b" + i)];
        private static readonly string[] MenuRowIds = [.. Enumerable.Range(0, MenuSlots).Select(i => "js-m" + i)];
        private static readonly string[] MenuKeys = ["scroll", "select", "close"];
        private static readonly string[] FootIds = [.. MenuKeys.Select((_, i) => "js-mf" + i)];
        private static HashSet<string>? offByDefault;
        private static HashSet<string> OffByDefault => offByDefault ??=
            [SkillId, MenuId, WheelId, ReportId, EditId, ListId, .. DescIds, .. StatusIds, .. CurseIds, .. BanIds, .. MenuRowIds, .. FootIds, .. ReportBlockIds, .. ReportRowIds.SelectMany(rows => rows), .. ReportMoreIds, .. SkillHudIds];
        private static readonly HashSet<string> FontNames = ["stratum", "light", "cond", "boldcond", "mono", "noto", "serif", "notomono"];
        private static readonly Dictionary<string, string> plainCache = [];
        private static readonly Dictionary<string, string> colorCache = [];
        private static readonly Dictionary<string, List<(string Text, string Color)>> segmentCache = [];
        private static readonly List<(string Text, string Color)> NoSegments = [];

        [GeneratedRegex("color=['\"]?(#[0-9a-fA-F]{6})", RegexOptions.CultureInvariant)]
        private static partial Regex ColorRegex();

        [GeneratedRegex(@"#FF0000['""]?>\s*(\d+)\s*<", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
        private static partial Regex CooldownRegex();

        [GeneratedRegex("<[^>]*>", RegexOptions.CultureInvariant)]
        private static partial Regex TagRegex();

        [GeneratedRegex(@"<\s*(/?)\s*([a-zA-Z]+)([^>]*)>", RegexOptions.CultureInvariant)]
        private static partial Regex RichTagRegex();

        private sealed class View
        {
            public readonly Dictionary<(string Panel, string Name), bool> Classes = [];
            public readonly Dictionary<(string Panel, string Name), string> Vars = [];
            public readonly Dictionary<(string Panel, string Group), string> Groups = [];
            public readonly Dictionary<string, SkillHud> SkillHuds = [];
            public uint Key;
            public int LastSkillTick = int.MinValue;
            public int LookTick = int.MinValue;
            public bool SkillShown;
            public (string? Header, string? Center, string? Extra, string? Description, bool IsDescription, bool Drawing, Skills Icon)? SkillInputs;
            public int CooldownEndTick;
            public int CooldownTotalTicks;
            public readonly long[] CurseKeys = new long[CurseSlots];
            public readonly int[] CurseEnds = new int[CurseSlots];
            public readonly int[] CurseVersions = new int[CurseSlots];
            public uint CurseOwner;
            public bool MenuShown;
            public int LastMenuTick;
            public int OtherHtmlUntil;
            public Wheel? Wheel;
            public bool ReportShown;
            public HudLayoutPrefs? Prefs;
            public bool LayoutDirty = true;
            public bool Editing;
            public bool EditorLeft;
            public int Selected;
            public int Token;
            public ListMenu? List;
            public int ListGroup;
            public int ListPage;
            public string ListQuery = "";
            public bool ListTyping;
        }

        private static CCSCustomHudLayout? layout;
        private static readonly Dictionary<int, View> views = [];

        private static readonly Dictionary<Skills, string> killNames = Enum.GetValues<Skills>().ToDictionary(s => s, s => Regex.Replace(s.ToString(), "(?<=[a-z0-9])(?=[A-Z])", " "));

        public static string? KillIcon(Skills skill) =>
            skill != Skills.None && Enabled && Config.LoadedConfig.PanoramaHud!.KillIcons ? killNames[skill] : null;

        public static bool Enabled => Config.LoadedConfig.PanoramaHud?.Enabled == true;

        public static bool Active(CCSPlayerController? player)
        {
            if (!Enabled || player == null || !player.IsValid || player.IsBot || player.IsHLTV) return false;
            if (player.Connected != PlayerConnectedState.Connected) return false;
            
            bool ensure = EnsureLayout();
            if (!ensure) return false;

            return ensure;
        }

        private static readonly (string X, string Y)[] OffsetClasses = [.. Enumerable.Range(-100, 201).Select(i => ($"xOffset-{i}", $"yOffset-{i}"))];

        private static int GetOffset(bool isYOffset, int? value = null)
        {
            int configOffset = isYOffset ? Config.LoadedConfig.PanoramaHud?.yOffset ?? 0 : Config.LoadedConfig.PanoramaHud?.xOffset ?? 0;
            if (value.HasValue) configOffset = value.Value;
            return int.Clamp(configOffset, isYOffset ? 0 : -100, isYOffset ? 50: 100);
        }

        private static bool EnsureLayout()
        {
            if (layout is { IsValid: true }) return true;

            layout = null;
            foreach (var view in views.Values)
                ResetView(view);

            var created = Utilities.CreateEntityByName<CCSCustomHudLayout>("custom_hud_layout");
            if (created == null || created.Handle == IntPtr.Zero) return false;

            created.StrLayout = Config.LoadedConfig.PanoramaHud!.Layout;
            created.DispatchSpawn();
            if (!created.IsValid) return false;

            layout = created;
            return true;
        }

        private static void ResetView(View view)
        {
            view.Classes.Clear();
            view.Vars.Clear();
            view.Groups.Clear();
            view.LookTick = int.MinValue;
            view.SkillShown = false;
            view.SkillInputs = null;
            view.CooldownEndTick = 0;
            view.CooldownTotalTicks = 0;
            ClearCurses(view);
            view.MenuShown = false;
            view.Wheel = null;
            view.ReportShown = false;
            view.LayoutDirty = true;
        }

        private static View GetView(CCSPlayerController player)
        {
            if (!views.TryGetValue(player.Slot, out var view) || view.Key != player.Key())
            {
                view = new View { Key = player.Key() };
                views[player.Slot] = view;
            }
            return view;
        }

        private static void SetClass(CCSPlayerController player, View view, string panelId, string className, bool on)
        {
            if (layout is not { IsValid: true }) return;

            var key = (panelId, className);
            if (!view.Classes.TryGetValue(key, out bool current))
                current = className == OffClass && OffByDefault.Contains(panelId);

            view.Classes[key] = on;
            if (current != on)
                layout.SetHasClassForPlayer(player, panelId, className, on);
        }

        private static void SetVar(CCSPlayerController player, View view, string panelId, string name, string value)
        {
            if (layout is not { IsValid: true }) return;

            var key = (panelId, name);
            if (view.Vars.TryGetValue(key, out var current) && current == value) return;

            view.Vars[key] = value;
            layout.SetDialogVariableStringForPlayer(player, panelId, name, value);
        }

        private static void SwapClass(CCSPlayerController player, View view, string panelId, string group, string next)
        {
            var key = (panelId, group);
            string current = view.Groups.GetValueOrDefault(key, "");
            if (current == next) return;
            if (current != "") SetClass(player, view, panelId, current, false);
            if (next != "") SetClass(player, view, panelId, next, true);
            view.Groups[key] = next;
        }

        private static void SetIcon(CCSPlayerController player, View view, string panelId, Skills skill)
        {
            SetClass(player, view, panelId, "no-ic", skill == Skills.None);
            SwapClass(player, view, panelId, "icon", skill == Skills.None ? "" : IconClasses[(int)skill]);
        }

        private static readonly Dictionary<int, string> IconClasses =
            Enum.GetValues<Skills>().ToDictionary(skill => (int)skill, skill => "sk-" + skill.ToString().ToLowerInvariant());

        private static string ColorClass(string? color)
        {
            if (string.IsNullOrEmpty(color)) return "";
            if (colorCache.TryGetValue(color, out var cached)) return cached;

            var match = ColorRegex().Match(color);
            string hex = match.Success ? match.Groups[1].Value : color.Trim();
            if (RarityManager.IsCustomColor(hex)) hex = NearestColor(hex);
            string result = hex.Length == 7 && hex[0] == '#' ? "sc-" + hex[1..].ToLowerInvariant() : "";
            return Remember(colorCache, color, result);
        }

        private static string NearestColor(string hex)
        {
            string result = "#";
            for (int i = 1; i < 7; i += 2)
                result += ((int)Math.Round(Convert.ToInt32(hex.Substring(i, 2), 16) / 51.0) * 51).ToString("x2");
            return result;
        }

        private static T Remember<T>(Dictionary<string, T> cache, string key, T value)
        {
            if (cache.Count >= ParseCacheLimit) cache.Clear();
            cache[key] = value;
            return value;
        }

        private static string Plain(string? html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            if (plainCache.TryGetValue(html, out var cached)) return cached;

            string text = TagRegex().Replace(html.Replace("<br>", " ").Replace("<br/>", " "), "");
            return Remember(plainCache, html, WebUtility.HtmlDecode(text).Trim().TrimEnd(':').Trim());
        }

        private static List<(string Text, string Color)> Segments(string? html)
        {
            if (string.IsNullOrEmpty(html)) return NoSegments;
            if (segmentCache.TryGetValue(html, out var cached)) return cached;
            return Remember(segmentCache, html, ParseSegments(html));
        }

        private static List<(string Text, string Color)> ParseSegments(string html)
        {
            var segments = new List<(string Text, string Color)>();

            var colors = new Stack<string>();
            string color = "";
            int position = 0;

            void Add(string raw)
            {
                string text = WebUtility.HtmlDecode(raw);
                if (text.Length == 0) return;
                if (segments.Count > 0 && segments[^1].Color == color)
                    segments[^1] = (segments[^1].Text + text, color);
                else
                    segments.Add((text, color));
            }

            foreach (Match match in RichTagRegex().Matches(html))
            {
                Add(html[position..match.Index]);
                position = match.Index + match.Length;

                bool closing = match.Groups[1].Value == "/";
                switch (match.Groups[2].Value.ToLowerInvariant())
                {
                    case "br":
                        Add(" ");
                        break;
                    case "font" when closing:
                        color = colors.Count > 0 ? colors.Pop() : "";
                        break;
                    case "font":
                        colors.Push(color);
                        var found = ColorRegex().Match(match.Groups[3].Value);
                        if (found.Success) color = ColorClass(found.Groups[1].Value);
                        break;
                }
            }
            Add(html[position..]);

            for (int i = segments.Count - 1; i >= 0; i--)
                if (string.IsNullOrWhiteSpace(segments[i].Text)) segments.RemoveAt(i);
            if (segments.Count > 0)
            {
                segments[0] = (segments[0].Text.TrimStart(), segments[0].Color);
                segments[^1] = (segments[^1].Text.TrimEnd(), segments[^1].Color);
            }

            if (segments.Count > 1)
            {
                int length = 0;
                foreach (var segment in segments) length += segment.Text.Length;
                if (length > OneLineChars)
                {
                    string joined = string.Concat(segments.Select(segment => segment.Text));
                    segments.Clear();
                    segments.Add((joined, ""));
                }
            }
            return segments;
        }

        private static void RenderSegments(CCSPlayerController player, View view, string[] ids, List<(string Text, string Color)> segments)
        {
            for (int i = 0; i < SegmentSlots; i++)
            {
                string id = ids[i];
                if (i >= segments.Count)
                {
                    SetClass(player, view, id, OffClass, true);
                    continue;
                }

                string text = segments[i].Text;
                if (i == SegmentSlots - 1)
                    for (int rest = i + 1; rest < segments.Count; rest++)
                        text += segments[rest].Text;

                SetVar(player, view, id, "text", text);
                SwapClass(player, view, id, "color", segments[i].Color);
                SetClass(player, view, id, OffClass, false);
            }
        }

        private static int LengthOf(List<(string Text, string Color)> segments)
        {
            int length = 0;
            foreach (var (text, _) in segments) length += text.Length;
            return length;
        }

        private static bool IsAlive(CCSPlayerController player) =>
            player.PawnIsAlive && player.PlayerPawn.Value?.LifeState == (byte)LifeState_t.LIFE_ALIVE;

        private static CCSPlayerController? Observed(CCSPlayerController player)
        {
            return IsAlive(player) ? PlayerManager.GetPlayerEvent(player) ?? player : Watched(player);
        }

        private static CCSPlayerController? Watched(CCSPlayerController player)
        {
            var target = player.Pawn.Value?.ObserverServices?.ObserverTarget?.Value;
            if (target == null || !target.IsValid) return null;

            var observed = PlayerManager.GetControllerByPawn(target.Handle);
            return observed == null ? null : PlayerManager.GetPlayerEvent(observed);
        }

        static partial void HostLook(CCSPlayerController player, ref string theme, ref int opacity, ref string font, ref int size);

        private static void ApplyLook(CCSPlayerController player, View view)
        {
            int tick = SkillUtils.Tick;
            if (view.LookTick != int.MinValue && tick - view.LookTick < LookTicks) return;
            view.LookTick = tick;

            var settings = Config.LoadedConfig.PanoramaHud!;
            string theme = "", font = settings.Font?.Trim().ToLowerInvariant() ?? "";
            int opacity = 0, size = settings.FontSize;
            HostLook(player, ref theme, ref opacity, ref font, ref size);
            size = Math.Clamp((int)Math.Round(size / 5.0) * 5, 80, 130);

            SwapClass(player, view, ScopeId, "theme", theme == "" ? "" : "th-" + theme);
            SwapClass(player, view, ScopeId, "opacity", opacity == 0 ? "" : "op-" + opacity);
            SwapClass(player, view, ScopeId, "font", "ff-" + (FontNames.Contains(font) ? font : "stratum"));
            SwapClass(player, view, ScopeId, "size", size == 100 ? "" : "fs-" + size);
        }

        private static string[] BansOf(jSkill_PlayerInfo info) => info.Skill switch
        {
            Skills.Chicken => ["bn-rifle"],
            Skills.Ghost => ["bn-rifle", "bn-pistol"],
            Skills.ReZombie when ReZombie.IsZombie(info.PlayerKey) => ["bn-weapon"],
            _ => []
        };

        private static void UpdateBans(CCSPlayerController player, View view, jSkill_PlayerInfo? owner)
        {
            string[] bans = owner == null || owner.IsDrawing ? [] : BansOf(owner);
            if (owner != null)
                foreach (uint curserKey in SkillUtils.GetCursersOf(owner.PlayerKey))
                    bans = PlayerManager.GetPlayerByKey(curserKey)?.Skill switch
                    {
                        Skills.PrimaryBan => [.. bans, "bn-rifle"],
                        Skills.JumpBan => [.. bans, "bn-jump"],
                        _ => bans
                    };

            if (bans.Length > 1) bans = [.. bans.Distinct()];
            for (int i = 0; i < BanSlots; i++)
            {
                if (i < bans.Length) SwapClass(player, view, BanIds[i], "ban", bans[i]);
                SetClass(player, view, BanIds[i], OffClass, i >= bans.Length);
            }
        }

        public static void ShowSkill(CCSPlayerController player, jSkill_PlayerInfo? skillPlayer, string? header, string? center, string? extra, bool isDescription, string? description)
        {
            var view = GetView(player);
            bool alive = IsAlive(player);
            if (view.Editing || (view.Wheel != null && alive)) return;

            int tick = SkillUtils.Tick;
            bool drawing = skillPlayer?.IsDrawing == true && player.PawnIsAlive;
            var owner = alive ? skillPlayer : PlayerManager.GetPlayer(Watched(player));
            var icon = drawing || owner == null || Illiterate.CheckIlliterateSkill(player) ? Skills.None : owner.Skill;

            var inputs = (header, center, extra, description, isDescription, drawing, icon);
            if (view.SkillInputs != inputs)
            {
                view.SkillInputs = inputs;
                DrawSkill(player, view, header, center, extra, isDescription, description, drawing, icon);
            }

            UpdateBans(player, view, owner);
            ApplyCooldown(player, view, isDescription ? null : extra, owner, tick);
            if (!view.MenuShown)
                SetClass(player, view, SkillId, OffClass, false);

            view.SkillShown = true;
            view.LastSkillTick = tick;
        }

        private static void DrawSkill(CCSPlayerController player, View view, string? header, string? center, string? extra, bool isDescription, string? description, bool drawing, Skills icon)
        {
            string info = drawing ? Plain(header) : "";
            var desc = Segments(isDescription ? extra : description);
            var status = isDescription ? NoSegments : Segments(extra);
            string color = drawing ? "" : ColorClass(center);

            SetVar(player, view, SkillId, "info", info);
            SetVar(player, view, SkillId, "name", Plain(center));
            RenderSegments(player, view, DescIds, desc);
            RenderSegments(player, view, StatusIds, status);
            SetClass(player, view, SkillId, "no-info", info == "");
            SetClass(player, view, SkillId, "no-desc", desc.Count == 0);
            SetClass(player, view, SkillId, "is-long", LengthOf(desc) > LongTextChars);
            SetClass(player, view, SkillId, "no-status", status.Count == 0);
            SwapClass(player, view, SkillId, "color", color);
            SwapClass(player, view, IconId, "color", color);
            SetIcon(player, view, IconId, icon);
        }

        private static void ApplyCooldown(CCSPlayerController player, View view, string? extra, jSkill_PlayerInfo? owner, int tick)
        {
            int seconds = 0;
            if (!string.IsNullOrEmpty(extra))
            {
                var match = CooldownRegex().Match(extra);
                if (match.Success && int.TryParse(match.Groups[1].Value, out int value)
                    && extra == player.GetTranslation("hud_info", $"<font color='#FF0000'>{value}</font>"))
                    seconds = value;
            }

            if (seconds <= 0)
            {
                StopCooldown(player, view);
                return;
            }

            int shown = (int)Math.Ceiling((view.CooldownEndTick - tick) / 64.0);
            if (view.CooldownEndTick == 0 || Math.Abs(shown - seconds) > 1)
            {
                float total = owner == null ? 0f : SkillsInfo.GetValue<float>(owner.Skill, "cooldown");
                view.CooldownTotalTicks = (int)(Math.Max(total, seconds) * 64);
                view.CooldownEndTick = tick + seconds * 64;
            }

            SetClass(player, view, SkillId, "has-cd", true);
            UpdateCooldownBar(player, view, tick);
        }

        private static void UpdateCooldownBar(CCSPlayerController player, View view, int tick)
        {
            int percent = view.CooldownTotalTicks <= 0 ? 0 : Math.Clamp((int)Math.Round(100.0 * (view.CooldownEndTick - tick) / view.CooldownTotalTicks), 0, 100);
            SwapClass(player, view, SkillId, "cooldown", "cd-" + percent);
        }

        private static void StopCooldown(CCSPlayerController player, View view)
        {
            if (view.CooldownEndTick == 0) return;

            view.CooldownEndTick = 0;
            SetClass(player, view, SkillId, "has-cd", false);
        }

        private static string EnemyInfo(CCSPlayerController player, Skills skill, jSkill_PlayerInfo? curser)
        {
            string key = skill.ToString().ToLowerInvariant() + "_enemy_info";
            object[] args = skill switch
            {
                Skills.Bounty => [SkillsInfo.GetValue<int>(skill, "reward")],
                Skills.ExpensiveAmmo => [SkillsInfo.GetValue<int>(skill, "moneyPerShot")],
                Skills.Giant => [curser?.SkillChance ?? 1f],
                _ => []
            };
            string text = player.GetTranslationWithoutIlliterate(key, args);
            return text == key || text.Contains('{') ? "" : Plain(text);
        }

        private static void ClearCurses(View view)
        {
            Array.Clear(view.CurseKeys);
            Array.Clear(view.CurseEnds);
            view.CurseOwner = 0;
        }

        private static void UpdateCurses(CCSPlayerController player, View view, int tick)
        {
            uint shown = Observed(player)?.Key() ?? 0;
            bool animate = view.CurseOwner == shown;
            view.CurseOwner = shown;

            Span<long> active = stackalloc long[CurseSlots];
            int count = 0;
            foreach (uint curserKey in shown == 0 ? [] : SkillUtils.GetCursersOf(shown))
            {
                if (count == CurseSlots) break;
                if (PlayerManager.GetPlayerByKey(curserKey) is { } curser && SkillUtils.IsCurseSkill(curser.Skill))
                    active[count++] = ((long)curserKey << 16) | (uint)curser.Skill;
            }

            var statuses = shown == 0 ? [] : StatusCards.Of(shown);
            foreach (var card in statuses)
                if (count < CurseSlots && !HasSkill(active[..count], card.Skill)) active[count++] = StatusCard | (uint)card.Skill;
            active = active[..count];

            for (int slot = 0; slot < CurseSlots; slot++)
            {
                long key = view.CurseKeys[slot];
                if (key == 0) continue;

                if (active.Contains(key))
                {
                    var card = FindCard(statuses, (Skills)(key & 0xFFFF));
                    int version = card?.Version ?? -1;
                    if (version != view.CurseVersions[slot])
                    {
                        view.CurseVersions[slot] = version;
                        SetVar(player, view, CurseIds[slot], "info", CurseInfo(player, key, card));
                    }
                    if (view.CurseEnds[slot] == CurseEntering) SetClass(player, view, CurseIds[slot], "is-new", true);
                    SetClass(player, view, CurseIds[slot], "is-out", false);
                    view.CurseEnds[slot] = 0;
                }
                else if (animate && view.CurseEnds[slot] == 0)
                {
                    view.CurseEnds[slot] = tick + CurseFadeTicks;
                    SetClass(player, view, CurseIds[slot], "is-out", true);
                }
                else if (!animate || tick >= view.CurseEnds[slot])
                {
                    view.CurseKeys[slot] = 0;
                    view.CurseEnds[slot] = 0;
                    SetClass(player, view, CurseIds[slot], OffClass, true);
                    SetClass(player, view, CurseIds[slot], "is-new", false);
                }
            }

            foreach (long key in active)
            {
                int slot = Array.IndexOf(view.CurseKeys, 0L);
                if (slot < 0 || view.CurseKeys.Contains(key)) continue;

                view.CurseKeys[slot] = key;
                view.CurseEnds[slot] = animate ? CurseEntering : 0;
                var skill = (Skills)(key & 0xFFFF);
                var card = FindCard(statuses, skill);
                view.CurseVersions[slot] = card?.Version ?? -1;
                DrawCurse(player, view, slot, skill, CurseInfo(player, key, card));
                SetClass(player, view, CurseIds[slot], "is-new", false);
                SetClass(player, view, CurseIds[slot], "is-out", false);
                SetClass(player, view, CurseIds[slot], OffClass, false);
            }
        }

        private static StatusCards.Card? FindCard(List<StatusCards.Card> cards, Skills skill)
        {
            foreach (var card in cards)
                if (card.Skill == skill) return card;
            return null;
        }

        private static bool HasSkill(ReadOnlySpan<long> keys, Skills skill)
        {
            foreach (long key in keys)
                if ((key & 0xFFFF) == (long)skill) return true;
            return false;
        }

        private static string CurseInfo(CCSPlayerController player, long key, StatusCards.Card? card) =>
            card != null ? CardInfo(player, card) : EnemyInfo(player, (Skills)(key & 0xFFFF), PlayerManager.GetPlayerByKey((uint)(key >> 16)));

        private static string CardInfo(CCSPlayerController player, StatusCards.Card card) =>
            Plain(card.Value == null ? player.GetTranslationWithoutIlliterate(card.TextKey) : player.GetTranslationWithoutIlliterate(card.TextKey, card.Value));

        private static void DrawCurse(CCSPlayerController player, View view, int slot, Skills skill, string info)
        {
            string id = CurseIds[slot];
            string color = SkillColor(skill);
            SetVar(player, view, id, "name", Plain(player.GetSkillName(skill)));
            SetVar(player, view, id, "info", info);
            SetClass(player, view, id, "no-info", info == "");
            SwapClass(player, view, id, "color", color);
            SwapClass(player, view, CurseIconIds[slot], "color", color);
            SetIcon(player, view, CurseIconIds[slot], skill);
        }

        public static void OnTick()
        {
            if (!Enabled) return;

            int tick = SkillUtils.Tick;
            if (wheelsRunning > 0) TickWheels(tick);
            if (tick % 4 != 0) return;
            bool slow = tick % 8 == 0;

            string specYClass = OffsetClasses[GetOffset(true, Config.LoadedConfig.PanoramaHud?.ySpecOffset) + 100].Y;
            string yClass = OffsetClasses[GetOffset(true) + 100].Y;
            string xClass = OffsetClasses[GetOffset(false) + 100].X;

            foreach (var player in PlayerManager.GetTickPlayers())
            {
                if (!Active(player)) continue;
                var view = GetView(player);

                bool alive = IsAlive(player);
                var pawn = player.PlayerPawn.Value;

                bool scoreboard = player.Buttons.HasFlag(PlayerButtons.Scoreboard);
                bool buyMenu = pawn != null && pawn.IsValid && pawn.IsBuyMenuOpen;

                bool disableOthers = UpdateSkillHuds(player, view, alive, scoreboard, buyMenu);

                bool isHide = disableOthers
                    || (Config.LoadedConfig.PanoramaHud?.DisableOnScoreboard == true && scoreboard)
                    || (Config.LoadedConfig.PanoramaHud?.DisableInBuyMenu == true && buyMenu);

                SetClass(player, view, ScopeId, OffClass, isHide);
                if (isHide) continue;

                ApplyLook(player, view);
                if (view.LayoutDirty) DrawLayout(player, view);
                SetClass(player, view, ScopeId, "is-spec", !alive);
                foreach (int element in OffsetElements)
                {
                    bool moved = PrefsOf(player, view).PosOf(element) != null;
                    SwapClass(player, view, ElementIds[element], "offset-y", moved ? "" : alive ? yClass : specYClass);
                    SwapClass(player, view, ElementIds[element], "offset-x", moved ? "" : xClass);
                }

                if (view.Editing) continue;
                TickMenu(player, view, tick);

                if (view.SkillShown && tick - view.LastSkillTick > HideAfterTicks)
                {
                    view.SkillShown = false;
                    SetClass(player, view, SkillId, OffClass, true);
                }

                if (slow) UpdateCurses(player, view, tick);

                if (view.CooldownEndTick == 0) continue;

                if (tick >= view.CooldownEndTick)
                    StopCooldown(player, view);
                else
                    UpdateCooldownBar(player, view, tick);
            }
        }

        public static void Forget(CCSPlayerController player)
        {
            if (!views.Remove(player.Slot, out var view)) return;
            if (view.Editing) SavePrefs(player, view);
            if (layout is not { IsValid: true }) return;

            foreach (var ((panel, name), on) in view.Classes)
            {
                bool initial = name == OffClass && OffByDefault.Contains(panel);
                if (on != initial) layout.SetHasClassForPlayer(player, panel, name, initial);
            }
            if (view.Editing || view.List != null) layout.SetInputCaptureEnabled(player, false);
        }

        public static void OnRoundStart()
        {
            if (!Enabled) return;

            foreach (var view in views.Values)
                view.SkillHuds.Clear();

            Server.NextFrame(() =>
            {
                if (layout is { IsValid: true }) return;
                EnsureLayout();
            });
        }

        public static void Unload()
        {
            if (layout is { IsValid: true }) layout.Remove();
            Reset();
        }

        public static void Reset()
        {
            layout = null;
            views.Clear();
            wheelsRunning = 0;
        }
    }
}
