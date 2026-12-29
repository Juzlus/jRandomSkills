using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Extensions;
using src.player;
using static src.jRandomSkills;

namespace src.utils
{
    public static partial class PanoramaHud
    {
        private const string EditId = "js-edit";
        private const int SkillElement = 0;
        private const int CurseElement = 1;
        private const int ReportElement = 2;
        private const int WheelElement = 3;
        private const int MenuElement = 4;
        private const float CaptureDelay = 0.2f;

        private static readonly HudLayoutSpec LayoutSpec = new()
        {
            Keys = ["skill", "curse", "report", "wheel", "menu"],
            DefaultPos = [(32, 31), (0, 13), (0, 13), (32, 31), (32, 31)]
        };
        private static readonly int[] OffsetElements = [SkillElement, MenuElement];
        private static readonly string[] ElementIds = [.. LayoutSpec.Keys.Select(key => HudEditor.ElementPrefix + key)];
        private static readonly Skills[] sampleSkills = [Skills.DemonEye, Skills.PrimaryBan, Skills.Chicken, Skills.Ghost];

        static partial void HostPrefs(CCSPlayerController player, ref HudLayoutPrefs? prefs, ref bool handled);
        static partial void HostSave(CCSPlayerController player, HudLayoutPrefs prefs, ref bool handled);

        private sealed class EditorSurface(View view) : IHudSurface
        {
            public void Text(CCSPlayerController player, string panel, string name, string value) => SetVar(player, view, panel, name, value);
            public void Class(CCSPlayerController player, string panel, string className, bool on) => SetClass(player, view, panel, className, on);
            public void Exclusive(CCSPlayerController player, string panel, string group, string active) => SwapClass(player, view, panel, group, active);
        }

        private static HudLayoutPrefs PrefsOf(CCSPlayerController player, View view)
        {
            if (view.Prefs != null) return view.Prefs;

            HudLayoutPrefs? prefs = null;
            bool handled = false;
            HostPrefs(player, ref prefs, ref handled);
            if (handled)
            {
                if (prefs != null) view.Prefs = prefs;
                return prefs ?? DefaultPrefs;
            }
            return view.Prefs = HudPrefsStore.Get(player.SteamID)?.Copy() ?? new HudLayoutPrefs();
        }

        private static readonly HudLayoutPrefs DefaultPrefs = new();

        private static void SavePrefs(CCSPlayerController player, View view)
        {
            if (view.Prefs == null) return;

            bool handled = false;
            HostSave(player, view.Prefs, ref handled);
            if (!handled) HudPrefsStore.Set(player.SteamID, view.Prefs);
        }

        public static void InvalidatePrefs(CCSPlayerController player)
        {
            if (!views.TryGetValue(player.Slot, out var view) || view.Editing) return;
            view.Prefs = null;
            view.LayoutDirty = true;
        }

        private static HudEditorText EditorText(CCSPlayerController player)
        {
            string T(string key) => player.GetTranslationWithoutIlliterate("hud_edit_" + key);
            return new HudEditorText
            {
                Hint = T("hint"),
                Size = T("size"),
                Bg = T("background"),
                Move = T("position"),
                Default = T("default"),
                Middle = T("center"),
                AllName = T("all"),
                AllButton = T("apply"),
                Reset = T("reset"),
                Side = T("side"),
                Names = [.. LayoutSpec.Keys.Select(key => T("el_" + key))]
            };
        }

        public static bool ToggleEditor(CCSPlayerController player)
        {
            if (!Active(player)) return false;

            var view = GetView(player);
            bool open = !view.Editing;
            int token = ++view.Token;
            WithPlayer(player, () => view.Token == token, target => SetEditor(target, view, open));
            return true;
        }

        private static void WithPlayer(CCSPlayerController player, Func<bool> valid, Action<CCSPlayerController> action)
        {
            uint key = player.Key();
            Instance.AddTimer(CaptureDelay, () =>
            {
                var target = PlayerManager.GetController(key);
                if (target != null && target.IsValid && layout is { IsValid: true } && valid()) action(target);
            });
        }

        private static void SetEditor(CCSPlayerController player, View view, bool open)
        {
            if (open)
            {
                SkillUtils.CloseMenu(player);
                CloseList(player, view);
                StopWheel(player, view);
                view.Prefs = PrefsOf(player, view).Copy();
                view.Selected = SkillElement;
            }
            else
            {
                SavePrefs(player, view);
                layout!.SetInputCaptureEnabled(player, false);
            }

            view.Editing = open;
            view.LayoutDirty = true;
            SetClass(player, view, EditId, OffClass, !open);
            DrawLayout(player, view);
            if (!open) EndSamples(player, view);
        }

        private static void DrawLayout(CCSPlayerController player, View view)
        {
            var surface = new EditorSurface(view);
            var prefs = PrefsOf(player, view);
            if (view.Editing)
            {
                var text = EditorText(player);
                SetVar(player, view, EditId, "title", player.GetTranslationWithoutIlliterate("hud_edit_title"));
                HudEditor.DrawWindow(surface, player, EditId, LayoutSpec, prefs, view.Selected, text, view.EditorLeft, "");
                HudEditor.ApplyElements(surface, player, ScopeId, LayoutSpec, prefs, true, view.Selected);
                DrawSamples(player, view);
                if (view.LayoutDirty)
                {
                    int token = view.Token;
                    SetClass(player, view, EditId, OffClass, false);
                    WithPlayer(player, () => view.Editing && view.Token == token, target => layout!.SetInputCaptureEnabled(target, true));
                }
            }
            else
            {
                HudEditor.ApplyElements(surface, player, ScopeId, LayoutSpec, prefs, false, -1);
                if (view.List != null) ShowList(player, view);
            }

            view.LayoutDirty = false;
        }

        private static void DrawSamples(CCSPlayerController player, View view)
        {
            var skill = sampleSkills[0];
            var curse = sampleSkills[1];

            SetClass(player, view, ElementIds[SkillElement], OffClass, view.Selected is MenuElement or WheelElement);
            SetClass(player, view, ElementIds[CurseElement], OffClass, view.Selected == ReportElement);
            foreach (int element in new[] { ReportElement, WheelElement, MenuElement })
                SetClass(player, view, ElementIds[element], OffClass, view.Selected != element);

            view.SkillInputs = null;
            SetVar(player, view, SkillId, "name", Plain(player.GetSkillName(skill)));
            RenderSegments(player, view, DescIds, [(Plain(player.GetSkillDescription(skill)), "")]);
            RenderSegments(player, view, StatusIds, NoSegments);
            SetClass(player, view, SkillId, "no-info", true);
            SetClass(player, view, SkillId, "no-desc", false);
            SetClass(player, view, SkillId, "is-long", false);
            SetClass(player, view, SkillId, "no-status", true);
            SwapClass(player, view, SkillId, "color", SkillColor(skill));
            SwapClass(player, view, IconId, "color", SkillColor(skill));
            SetIcon(player, view, IconId, skill);
            SetClass(player, view, SkillId, OffClass, view.Selected is MenuElement or WheelElement);

            ClearCurses(view);
            SetClass(player, view, CurseIds[0], "is-new", false);
            SetClass(player, view, CurseIds[0], "is-out", false);
            SetVar(player, view, CurseIds[0], "name", Plain(player.GetSkillName(curse)));
            SetVar(player, view, CurseIds[0], "info", Plain(player.GetTranslationWithoutIlliterate("primaryban_enemy_info")));
            SetClass(player, view, CurseIds[0], "no-info", false);
            SwapClass(player, view, CurseIds[0], "color", SkillColor(curse));
            SwapClass(player, view, CurseIconIds[0], "color", SkillColor(curse));
            SetIcon(player, view, CurseIconIds[0], curse);
            for (int i = 0; i < CurseSlots; i++)
                SetClass(player, view, CurseIds[i], OffClass, i > 0 || view.Selected == ReportElement);

            DrawReport(player, view, [new SkillDamage.Block(skill, 111, [new("BOT", 60, true), new(player.PlayerName, 51, false)])]);
            SetClass(player, view, ReportId, OffClass, view.Selected != ReportElement);

            if (view.Selected == WheelElement)
            {
                SetClass(player, view, WheelId, "is-done", false);
                SwapClass(player, view, WheelId, "color", "");
                SetClass(player, view, WheelId, "is-vip", false);
                for (int i = 0; i < Wedges; i++)
                    DrawWedge(player, view, i, IconSample(i));
                SetVar(player, view, WheelId, "name", Plain(player.GetSkillName(IconSample(0))));
                SetVar(player, view, WheelId, "sub", Plain(player.GetTranslationWithoutIlliterate("drawing_skill")));
            }
            SetClass(player, view, WheelId, OffClass, view.Selected != WheelElement);

            SetVar(player, view, MenuId, "title", player.GetTranslationWithoutIlliterate("skills_menu"));
            SetVar(player, view, MenuId, "pos", $"1/{sampleSkills.Length}");
            SetClass(player, view, MenuId, "no-info", true);
            SwapClass(player, view, MenuId, "color", "");
            SetIcon(player, view, MenuIconId, Skills.None);
            RenderKeys(player, view, true);
            for (int i = 0; i < MenuSlots; i++)
            {
                SetClass(player, view, MenuRowIds[i], OffClass, i >= sampleSkills.Length);
                if (i >= sampleSkills.Length) continue;
                SetVar(player, view, MenuRowIds[i], "text", Plain(player.GetSkillName(sampleSkills[i])));
                SetClass(player, view, MenuRowIds[i], "is-sel", i == 0);
                SwapClass(player, view, MenuRowIds[i], "color", SkillColor(sampleSkills[i]));
            }
            SetClass(player, view, MenuId, OffClass, view.Selected != MenuElement);
        }

        private static Skills IconSample(int slot)
        {
            var skills = SkillData.GetSnapshot();
            return skills.Length == 0 ? Skills.DemonEye : skills[(slot * 7 + 3) % skills.Length].Skill;
        }

        private static void EndSamples(CCSPlayerController player, View view)
        {
            foreach (string id in new[] { SkillId, MenuId, WheelId })
                SetClass(player, view, id, OffClass, true);
            foreach (string id in CurseIds)
                SetClass(player, view, id, OffClass, true);
            foreach (string id in ElementIds)
                SetClass(player, view, id, OffClass, false);
            view.SkillShown = false;
            view.MenuShown = false;

            var blocks = view.ReportShown ? SkillDamage.BlocksOf(player.Key()) : [];
            if (blocks.Count > 0) DrawReport(player, view, blocks);
            else HideReport(player, view);
        }

        public static void OnClicked(CCSPlayerController player, CCSCustomHudLayout clicked, string id)
        {
            if (player == null || !player.IsValid || layout is not { IsValid: true } || clicked.Handle != layout.Handle) return;
            if (!views.TryGetValue(player.Slot, out var view) || view.Key != player.Key()) return;
            if (view.List != null)
            {
                ClickList(player, view, id);
                return;
            }
            if (!view.Editing || view.Prefs == null) return;

            switch (HudEditor.Click(id, LayoutSpec, view.Prefs, ref view.Selected))
            {
                case HudEditResult.None:
                    return;
                case HudEditResult.Close:
                    view.Token++;
                    SetEditor(player, view, false);
                    return;
                case HudEditResult.Side:
                    view.EditorLeft = !view.EditorLeft;
                    break;
            }
            DrawLayout(player, view);
        }
    }

    public static class HudPrefsStore
    {
        private static readonly string path = Path.Combine(Instance.ModuleDirectory, "configs", "hud_players.json");
        private static readonly object fileLock = new();
        private static Dictionary<ulong, HudLayoutPrefs>? players;
        private static volatile string pending = "";

        private static Dictionary<ulong, HudLayoutPrefs> Load()
        {
            if (players != null) return players;
            try
            {
                if (File.Exists(path))
                    players = JsonSerializer.Deserialize<Dictionary<ulong, HudLayoutPrefs>>(File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                Server.PrintToConsole($"[jRandomSkills] hud_players.json could not be read, a copy is kept as hud_players.json.bad: {ex.Message}");
                File.Copy(path, path + ".bad", true);
            }
            return players ??= [];
        }

        public static HudLayoutPrefs? Get(ulong steamId) => steamId == 0 ? null : Load().GetValueOrDefault(steamId);

        public static void Set(ulong steamId, HudLayoutPrefs prefs)
        {
            if (steamId == 0) return;

            var all = Load();
            if (prefs.IsDefault)
            {
                if (!all.Remove(steamId)) return;
            }
            else
                all[steamId] = prefs.Copy();

            pending = JsonSerializer.Serialize(all);
            Task.Run(() =>
            {
                lock (fileLock)
                {
                    try
                    {
                        File.WriteAllText(path + ".temp", pending);
                        File.Move(path + ".temp", path, true);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[jRandomSkills] hud_players.json could not be saved: {ex.Message}");
                    }
                }
            });
        }
    }
}
