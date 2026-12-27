using CounterStrikeSharp.API.Core;
using src.player;

namespace src.utils
{
    public static partial class PanoramaHud
    {
        private const string ReportId = "js-rep";
        private const int ReportBlocks = 2;
        private const int ReportRows = 5;
        private static readonly string[] ReportBlockIds = [.. Enumerable.Range(0, ReportBlocks).Select(b => "js-rb" + b)];
        private static readonly string[] ReportIconIds = [.. Enumerable.Range(0, ReportBlocks).Select(b => "js-ri" + b)];
        private static readonly string[] ReportMoreIds = [.. Enumerable.Range(0, ReportBlocks).Select(b => "js-rm" + b)];
        private static readonly string[][] ReportRowIds = [.. Enumerable.Range(0, ReportBlocks).Select(b => Enumerable.Range(0, ReportRows).Select(i => $"js-r{b}{i}").ToArray())];

        public static bool ShowReport(CCSPlayerController player, List<SkillDamage.Block> blocks)
        {
            if (!Active(player)) return false;

            var view = GetView(player);
            view.ReportShown = true;
            if (!view.Editing) DrawReport(player, view, blocks);
            return true;
        }

        public static void HideReports()
        {
            foreach (var player in PlayerManager.GetTickPlayers())
            {
                if (player == null || !player.IsValid || !views.TryGetValue(player.Slot, out var view) || !view.ReportShown) continue;

                view.ReportShown = false;
                if (!view.Editing) HideReport(player, view);
            }
        }

        private static void HideReport(CCSPlayerController player, View view)
        {
            SetClass(player, view, ReportId, OffClass, true);
            SetClass(player, view, ScopeId, "is-rep", false);
        }

        private static void DrawReport(CCSPlayerController player, View view, List<SkillDamage.Block> blocks)
        {
            for (int b = 0; b < ReportBlocks; b++)
            {
                SetClass(player, view, ReportBlockIds[b], OffClass, b >= blocks.Count);
                if (b >= blocks.Count) continue;

                var block = blocks[b];
                string color = SkillColor(block.Skill);
                SetIcon(player, view, ReportIconIds[b], block.Skill);
                SwapClass(player, view, ReportIconIds[b], "color", color);
                SwapClass(player, view, ReportBlockIds[b], "color", color);
                SetVar(player, view, ReportBlockIds[b], "name", Plain(player.GetSkillName(block.Skill)));
                SetVar(player, view, ReportBlockIds[b], "sum", block.Total.ToString());

                for (int i = 0; i < ReportRows; i++)
                {
                    string row = ReportRowIds[b][i];
                    SetClass(player, view, row, OffClass, i >= block.Victims.Count);
                    if (i >= block.Victims.Count) continue;

                    var entry = block.Victims[i];
                    SetVar(player, view, row, "name", entry.Name);
                    SetVar(player, view, row, "dmg", entry.Damage.ToString());
                    SetClass(player, view, row, "is-kill", entry.Killed);
                }

                int more = block.Victims.Count - ReportRows;
                SetClass(player, view, ReportMoreIds[b], OffClass, more <= 0);
                if (more > 0) SetVar(player, view, ReportMoreIds[b], "more", "+" + more);
            }

            SetClass(player, view, ScopeId, "is-rep", true);
            SetClass(player, view, ReportId, OffClass, false);
        }
    }
}
