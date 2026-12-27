using System.Net;
using System.Text.RegularExpressions;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using WASDMenuAPI;
using src.player;
using src.player.skills;

namespace src.utils
{
    public static partial class PanoramaHud
    {
        private const int MenuHideTicks = 4;

        [GeneratedRegex(@"^\s*(\S+)\s+[-–—]\s+(.+)$", RegexOptions.CultureInvariant)]
        private static partial Regex KeyHintRegex();

        [GeneratedRegex("^#[0-9a-fA-F]{6}\\|", RegexOptions.CultureInvariant)]
        private static partial Regex OptionColorRegex();

        public static int? MenuOptions(WasdMenuPlayer menuPlayer) =>
            Active(menuPlayer.Player) ? Math.Clamp(Config.LoadedConfig.PanoramaHud!.MenuVisibleItems, 1, MenuSlots) : null;

        private static void RenderKeys(CCSPlayerController player, View view, bool closable)
        {
            for (int i = 0; i < MenuKeys.Length; i++)
            {
                bool hidden = MenuKeys[i] == "close" && !closable;
                SetClass(player, view, FootIds[i], OffClass, hidden);
                if (hidden) continue;

                string hint = Plain(player.GetTranslationWithoutIlliterate($"menu_controlls_{MenuKeys[i]}"));
                var match = KeyHintRegex().Match(hint);
                SetVar(player, view, FootIds[i], "key", match.Success ? match.Groups[1].Value : "");
                SetVar(player, view, FootIds[i], "text", match.Success ? match.Groups[2].Value : hint);
            }
        }

        public static bool RenderMenu(WasdMenuPlayer menuPlayer)
        {
            var player = menuPlayer.Player;
            if (menuPlayer.MainMenu == null || !Active(player)) return false;

            var view = GetView(player);
            if (view.Editing) return true;
            string title = "", select = "", color = "";
            var icon = Skills.None;
            var label = menu.Menu.LabelOf(menuPlayer.MainMenu);
            if (label != null)
            {
                title = label.Title;
                select = label.Info;
            }
            else if (PlayerManager.GetPlayer(player) is { } info)
            {
                title = Plain(player.GetSkillName(info.Skill));
                string key = $"{info.Skill.ToString().ToLowerInvariant()}_select_info";
                string text = player.GetTranslation(key);
                select = text == key ? "" : Plain(text);
                color = SkillColor(info.Skill);
                if (!Illiterate.CheckIlliterateSkill(player)) icon = info.Skill;
            }

            SetVar(player, view, MenuId, "title", title);
            SetVar(player, view, MenuId, "info", select);
            SetClass(player, view, MenuId, "no-info", select == "");
            SwapClass(player, view, MenuId, "color", color);
            SwapClass(player, view, MenuIconId, "color", color);
            SetIcon(player, view, MenuIconId, icon);

            int position = (menuPlayer.CurrentChoice?.Value.Index ?? 0) + 1;
            int total = menuPlayer.MainMenu.Options?.Count ?? 0;
            SetVar(player, view, MenuId, "pos", $"{position}/{total}");
            RenderKeys(player, view, label != null);

            var node = menuPlayer.MenuStart;
            int visible = Math.Min(menuPlayer.VisibleOptions, MenuSlots);
            for (int i = 0; i < MenuSlots; i++)
            {
                string id = MenuRowIds[i];
                if (i >= visible || node == null)
                {
                    SetClass(player, view, id, OffClass, true);
                    continue;
                }

                string raw = (node.Value.OptionDisplay ?? "")
                    .Replace("​", "").Replace("‌", "").Replace("‪", "").Replace("‬", "");
                string rowColor = "";
                if (OptionColorRegex().IsMatch(raw))
                {
                    rowColor = ColorClass(raw[..7]);
                    raw = raw[8..];
                }

                SetVar(player, view, id, "text", WebUtility.HtmlDecode(raw));
                SetClass(player, view, id, "is-sel", node == menuPlayer.CurrentChoice);
                SwapClass(player, view, id, "color", rowColor);
                SetClass(player, view, id, OffClass, false);
                node = node.Next;
            }

            if (!view.MenuShown)
            {
                view.MenuShown = true;
                SetClass(player, view, SkillId, OffClass, true);
                SetClass(player, view, MenuId, OffClass, false);
            }
            view.LastMenuTick = SkillUtils.Tick;
            return true;
        }

        public static void NoteOtherHtml(CCSPlayerController player) =>
            GetView(player).OtherHtmlUntil = SkillUtils.Tick + 15;

        public static bool OtherHtmlActive(CCSPlayerController player) =>
            Enabled && views.TryGetValue(player.Slot, out var view) && view.Key == player.Key() && view.OtherHtmlUntil > SkillUtils.Tick;

        private static void TickMenu(CCSPlayerController player, View view, int tick)
        {
            SetClass(player, view, ScopeId, "is-other", view.OtherHtmlUntil > tick);
            if (!view.MenuShown || tick - view.LastMenuTick <= MenuHideTicks) return;

            view.MenuShown = false;
            SetClass(player, view, MenuId, OffClass, true);
            if (view.SkillShown)
                SetClass(player, view, SkillId, OffClass, false);
        }
    }
}
