using CounterStrikeSharp.API.Core;

namespace src.utils
{
    public sealed record SkillHud(
        string PanelId,
        bool DisableOnScoreboard,
        bool DisableInBuyMenu,
        bool DisableOthers
    );

    public static partial class PanoramaHud
    {
        private const string ShowClass = "show";
        public const string IanaSkill = "js-skill-hologram";
        public const string CypherSkill = "js-skill-cypher";

        private static readonly string[] SkillHudIds = [
            IanaSkill, CypherSkill
        ];

        public static void ShowSkillHud(CCSPlayerController player, SkillHud hud)
        {
            if (!Active(player) || !IsAlive(player)) return;
            var view = GetView(player);
            view.SkillHuds[hud.PanelId] = hud;
            SetClass(player, view, hud.PanelId, ShowClass, true);
        }

        public static void HideSkillHud(CCSPlayerController player, string panelId)
        {
            if (!Active(player)) return;
            var view = GetView(player);
            view.SkillHuds.Remove(panelId);
            SetClass(player, view, panelId, ShowClass, false);
        }

        private static bool UpdateSkillHuds(CCSPlayerController player, View view, bool alive, bool scoreboard, bool buyMenu)
        {
            if (!alive) view.SkillHuds.Clear();

            bool disableOthers = false;
            foreach (var id in SkillHudIds)
            {
                bool visible = view.SkillHuds.TryGetValue(id, out var hud)
                    && !(hud.DisableOnScoreboard && scoreboard)
                    && !(hud.DisableInBuyMenu && buyMenu);

                SetClass(player, view, id, ShowClass, visible);
                if (visible && hud!.DisableOthers) disableOthers = true;
            }
            return disableOthers;
        }

        public static void UpdateSkillVars(CCSPlayerController player, string panelId, (string Name, string Value)[] vars)
        {
            if (!Active(player)) return;
            var view = GetView(player);

            foreach (var (varName, value) in vars)
                SetVar(player, view, panelId, varName, value);
        }
    }
}