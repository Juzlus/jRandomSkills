using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Extensions;
using src.player;
using System.Globalization;
using System.Text;
using static src.jRandomSkills;

namespace src.utils
{
    public static partial class PanoramaHud
    {
        public sealed record ListEntry(string Name, string Description = "", string Color = "", Skills Icon = Skills.None, int Group = 0, bool Current = false);

        public sealed record ListMenu(string Kind, string Title, (string Name, string Color)[] Groups, ListEntry[] Entries, Action<CCSPlayerController, int>? Picked = null);

        private const string ListId = "js-list";
        private const string ListCloseId = "js-lx";
        private const string ListPrevId = "js-lprev";
        private const string ListNextId = "js-lnext";
        private const string ListSearchId = "js-lfind";
        private const float ListTypingSeconds = 20f;
        private const int ListTabs = 6;
        private const int ListRows = 6;
        private const int ListCards = 3 * ListRows;
        private static readonly string[] ListTabIds = [.. Enumerable.Range(0, ListTabs).Select(i => "js-lt" + i)];
        private static readonly string[] ListCardIds = [.. Enumerable.Range(0, ListCards).Select(i => "js-lc" + i)];
        private static readonly string[] ListIconIds = [.. Enumerable.Range(0, ListCards).Select(i => "js-lci" + i)];

        public static bool ToggleList(CCSPlayerController player, string kind, Func<ListMenu> build, string query = "")
        {
            if (!Active(player)) return false;

            var view = GetView(player);
            if (view.Editing) return true;

            bool close = view.List?.Kind == kind && query == "";
            CloseList(player, view);
            if (close) return true;

            view.List = build();
            view.ListGroup = -1;
            view.ListPage = 0;
            view.ListQuery = query;
            ShowList(player, view);
            return true;
        }

        public static bool TryTypeSearch(CCSPlayerController player, string text)
        {
            if (!views.TryGetValue(player.Slot, out var view) || view.Key != player.Key() || view.List == null || !view.ListTyping) return false;
            if (layout is not { IsValid: true }) return false;

            view.ListTyping = false;
            view.ListQuery = text.Trim();
            view.ListPage = 0;
            ShowList(player, view);
            return true;
        }

        private static void ToggleTyping(CCSPlayerController player, View view)
        {
            if (view.ListQuery != "")
            {
                view.ListQuery = "";
                view.ListPage = 0;
                DrawList(player, view);
                return;
            }

            view.ListTyping = true;
            int token = ++view.Token;
            layout!.SetInputCaptureEnabled(player, false);
            DrawList(player, view);

            uint key = player.Key();
            Instance.AddTimer(ListTypingSeconds, () =>
            {
                var target = PlayerManager.GetController(key);
                if (target == null || !target.IsValid || view.Token != token || !view.ListTyping || layout is not { IsValid: true }) return;
                view.ListTyping = false;
                ShowList(target, view);
            });
        }

        public static string Fold(string text)
        {
            var result = new StringBuilder(text.Length);
            foreach (char c in text.Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    result.Append(c == 'ı' ? 'i' : char.ToLowerInvariant(c));
            return result.ToString();
        }

        public static int[] Search(IReadOnlyList<ListEntry> entries, int group, string query)
        {
            string wanted = Fold(query);
            List<int> names = [], descriptions = [];
            for (int i = 0; i < entries.Count; i++)
            {
                if (group >= 0 && entries[i].Group != group) continue;
                if (wanted == "" || Fold(entries[i].Name).Contains(wanted, StringComparison.Ordinal)) names.Add(i);
                else if (Fold(entries[i].Description).Contains(wanted, StringComparison.Ordinal)) descriptions.Add(i);
            }
            return [.. names, .. descriptions];
        }

        private static void ShowList(CCSPlayerController player, View view)
        {
            DrawList(player, view);
            SetClass(player, view, ScopeId, "is-list", true);
            SetClass(player, view, ListId, OffClass, false);

            int token = ++view.Token;
            WithPlayer(player, () => view.List != null && view.Token == token, target => layout!.SetInputCaptureEnabled(target, true));
        }

        private static void CloseList(CCSPlayerController player, View view)
        {
            if (view.List == null) return;

            view.List = null;
            view.ListTyping = false;
            view.Token++;
            SetClass(player, view, ListId, OffClass, true);
            SetClass(player, view, ScopeId, "is-list", false);
            layout!.SetInputCaptureEnabled(player, false);
        }

        private static int[] ListShown(View view) => Search(view.List!.Entries, view.ListGroup, view.ListQuery);

        private static int ListColumns(View view) => view.List!.Picked != null ? 2 : 3;

        private static int ListIndex(View view, int card)
        {
            int columns = ListColumns(view), column = card / ListRows;
            return column < columns ? (view.ListPage * ListRows + card % ListRows) * columns + column : int.MaxValue;
        }

        private static void DrawList(CCSPlayerController player, View view)
        {
            var list = view.List!;
            var shown = ListShown(view);
            int perPage = ListColumns(view) * ListRows;
            int pages = Math.Max(1, (shown.Length + perPage - 1) / perPage);
            view.ListPage = Math.Clamp(view.ListPage, 0, pages - 1);

            SetClass(player, view, ListId, "is-pick", list.Picked != null);
            SetClass(player, view, ListId, "one-page", pages == 1);
            SetVar(player, view, ListId, "title", list.Title);
            SetVar(player, view, ListId, "page", $"{view.ListPage + 1} / {pages}");
            SetVar(player, view, ListSearchId, "find", view.ListTyping ? player.GetTranslationWithoutIlliterate("skills_search_type")
                : view.ListQuery == "" ? player.GetTranslationWithoutIlliterate("skills_search") : view.ListQuery);
            SetClass(player, view, ListSearchId, "is-typing", view.ListTyping);
            SetClass(player, view, ListSearchId, "is-on", !view.ListTyping && view.ListQuery != "");
            SetVar(player, view, ListId, "none", player.GetTranslationWithoutIlliterate("skills_search_none"));
            SetClass(player, view, ListId, "is-none", shown.Length == 0);
            SetClass(player, view, ListPrevId, "is-end", view.ListPage == 0);
            SetClass(player, view, ListNextId, "is-end", view.ListPage == pages - 1);

            for (int i = 0; i < ListTabs; i++)
            {
                int count = i == 0 ? list.Entries.Length : list.Entries.Count(entry => entry.Group == i - 1);
                bool hidden = count == 0 || list.Groups.Length == 0 || i > list.Groups.Length;
                SetClass(player, view, ListTabIds[i], OffClass, hidden);
                if (hidden) continue;

                SetVar(player, view, ListTabIds[i], "name", i == 0 ? player.GetTranslationWithoutIlliterate("skills_menu_all") : list.Groups[i - 1].Name);
                SetVar(player, view, ListTabIds[i], "count", count.ToString());
                SwapClass(player, view, ListTabIds[i], "color", i == 0 ? "" : ColorClass(list.Groups[i - 1].Color));
                SetClass(player, view, ListTabIds[i], "is-sel", view.ListGroup == i - 1);
            }

            for (int i = 0; i < ListCards; i++)
            {
                int index = ListIndex(view, i);
                SetClass(player, view, ListCardIds[i], OffClass, index >= shown.Length);
                if (index >= shown.Length) continue;

                var entry = list.Entries[shown[index]];
                string color = ColorClass(entry.Color);
                SetVar(player, view, ListCardIds[i], "name", Plain(entry.Name));
                SetVar(player, view, ListCardIds[i], "info", Plain(entry.Description));
                SwapClass(player, view, ListCardIds[i], "color", color);
                SwapClass(player, view, ListIconIds[i], "color", color);
                SetIcon(player, view, ListIconIds[i], entry.Icon);
                SetClass(player, view, ListCardIds[i], "is-now", entry.Current);
            }
        }

        private static void ClickList(CCSPlayerController player, View view, string id)
        {
            int tab = Array.IndexOf(ListTabIds, id);
            int card = Array.IndexOf(ListCardIds, id);

            if (id == ListCloseId)
                CloseList(player, view);
            else if (id == ListSearchId)
                ToggleTyping(player, view);
            else if (id is ListPrevId or ListNextId || tab >= 0)
            {
                if (tab >= 0) (view.ListGroup, view.ListPage) = (tab - 1, 0);
                else view.ListPage += id == ListNextId ? 1 : -1;
                DrawList(player, view);
            }
            else if (card >= 0 && view.List!.Picked is { } picked)
            {
                var shown = ListShown(view);
                int index = ListIndex(view, card);
                if (index >= shown.Length) return;
                CloseList(player, view);
                picked(player, shown[index]);
            }
        }
    }
}
