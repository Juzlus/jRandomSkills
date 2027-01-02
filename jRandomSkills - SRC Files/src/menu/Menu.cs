using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using System.Runtime.CompilerServices;
using src.player;
using src.player.skills;
using src.utils;
using WASDSharedAPI;
using static src.jRandomSkills;

namespace src.menu
{
    public static class Menu
    {
        public sealed record Label(string Kind, string Title, string Info, string Color);

        private const string SkillsKind = "skills";
        private const string LanguageKind = "language";
        private const string TitleColor = "#FFFFFF";
        private const string CurrentColor = "#5FD38A";

        private static readonly ConditionalWeakTable<IWasdMenu, Label> labels = new();

        public static Label? LabelOf(IWasdMenu? menu) => menu != null && labels.TryGetValue(menu, out var label) ? label : null;

        private static bool ToggleOff(CCSPlayerController player, string kind)
        {
            if (!SkillUtils.HasMenu(player)) return false;

            if (WASDMenuAPI.WASDMenuAPI.Players.TryGetValue(player.SteamID, out var menuPlayer)
                && LabelOf(menuPlayer.MainMenu) is { } label)
            {
                SkillUtils.CloseMenu(player);
                return label.Kind == kind;
            }
            return true;
        }

        private static IWasdMenu? Open(CCSPlayerController player, string kind, string title, string info)
        {
            var menu = SkillUtils.CreateListMenu(player, title, TitleColor, info);
            if (menu != null)
                labels.AddOrUpdate(menu, new Label(kind, title, info, TitleColor));
            return menu;
        }

        private static PanoramaHud.ListMenu SkillsWindow(CCSPlayerController player)
        {
            bool illiterate = Illiterate.CheckIlliterateSkill(player);
            var rarities = Enum.GetValues<Rarity>();
            var entries = SkillData.Skills
                .Where(s => s.Skill != Skills.None)
                .Select(s => new PanoramaHud.ListEntry(player.GetSkillName(s.Skill), player.GetSkillDescription(s.Skill), s.Color,
                    illiterate ? Skills.None : s.Skill, (int)RarityManager.Parse(SkillsInfo.GetSkillConfig(s.Skill)?.Rarity)))
                .OrderBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase);

            return new(SkillsKind, player.GetTranslationWithoutIlliterate("skills_menu"),
                [.. rarities.Select(rarity => (player.GetTranslationWithoutIlliterate($"rarity_{rarity.ToString().ToLowerInvariant()}"), RarityManager.ColorOf(rarity.ToString())))],
                [.. entries]);
        }

        private static PanoramaHud.ListMenu LanguageWindow(CCSPlayerController player)
        {
            string current = Localization.LangCodeOf(player);
            var languages = Languages(current);
            return new(LanguageKind, player.GetTranslationWithoutIlliterate("language_menu"), [],
                [.. languages.Select(l => new PanoramaHud.ListEntry(l.Name, Current: l.Code == current))],
                (p, index) => PickLanguage(p, languages[index].Code, languages[index].Name));
        }

        private static (string Code, string Name)[] Languages(string current) =>
            [.. Localization.LoadedLanguages()
                .Select(code => (Code: code, Name: LanguageName(code)))
                .OrderBy(l => l.Code != current)
                .ThenBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase)];

        private static void PickLanguage(CCSPlayerController player, string code, string name)
        {
            Localization.ChangePlayerLanguage(player, code);
            SkillUtils.PrintToChat(player, $"{ChatColors.Lime}{player.GetTranslationWithoutIlliterate("language_changed", name)}", border: "");
        }

        public static void DisplaySkillsList(CCSPlayerController player, string search = "")
        {
            if (PanoramaHud.ToggleList(player, SkillsKind, () => SkillsWindow(player), search.Trim())) return;
            if (ToggleOff(player, SkillsKind)) return;

            var menu = Open(player, SkillsKind, player.GetTranslationWithoutIlliterate("skills_menu"), "");
            if (menu == null) return;

            var skills = SkillData.Skills
                .Where(s => s.Skill != Skills.None)
                .Select(s => (Info: s, Name: player.GetSkillName(s.Skill)))
                .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase);

            foreach (var (skillInfo, name) in skills)
            {
                string color = skillInfo.Color is { Length: 7 } hex && hex[0] == '#' ? hex + "|" : "";
                menu.Add($"{color}‪{System.Net.WebUtility.HtmlEncode(name)}‬", (p, option) =>
                {
                    SkillUtils.CloseMenu(p);
                    SkillUtils.PrintToChat(p, $"{ChatColors.DarkRed}{p.GetSkillName(skillInfo.Skill)}{ChatColors.Lime}: {p.GetSkillDescription(skillInfo.Skill)}", border: "");
                });
            }

            SkillUtils.OpenMenu(player, menu);
        }

        public static void DisplayLanguageList(CCSPlayerController player)
        {
            if (PanoramaHud.ToggleList(player, LanguageKind, () => LanguageWindow(player))) return;
            if (ToggleOff(player, LanguageKind)) return;

            var menu = Open(player, LanguageKind, player.GetTranslationWithoutIlliterate("language_menu"), "");
            if (menu == null) return;

            string current = Localization.LangCodeOf(player);
            foreach (var (code, name) in Languages(current))
            {
                string color = code == current ? CurrentColor + "|" : "";
                menu.Add($"{color}‪{System.Net.WebUtility.HtmlEncode(name)}‬", (p, option) =>
                {
                    SkillUtils.CloseMenu(p);
                    PickLanguage(p, code, name);
                });
            }

            SkillUtils.OpenMenu(player, menu);
        }

        private static string LanguageName(string code)
        {
            string name = Localization.GetTranslation("language_name", code, null, false);
            return name == "language_name" ? code.ToUpperInvariant() : name;
        }
    }
}
