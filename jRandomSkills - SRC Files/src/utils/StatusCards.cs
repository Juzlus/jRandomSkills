using CounterStrikeSharp.API.Core;
using src.player;

namespace src.utils
{
    public static class StatusCards
    {
        public sealed class Card
        {
            public required Skills Skill { get; init; }
            public string TextKey { get; set; } = "";
            public object? Value { get; set; }
            public int EndTick { get; set; }
            public int Version { get; set; }
        }

        public const float HitSeconds = 3f;

        private static readonly Dictionary<uint, List<Card>> cards = [];
        private static readonly List<Card> none = [];

        public static void Show(uint playerKey, Skills skill, object? value = null, float seconds = 0f, string? textKey = null)
        {
            int endTick = seconds > 0f ? SkillUtils.Tick + (int)(seconds * 64) : int.MaxValue;
            textKey ??= TextKeys[(int)skill];

            if (!cards.TryGetValue(playerKey, out var list))
                cards[playerKey] = list = [];

            foreach (var card in list)
            {
                if (card.Skill != skill) continue;
                if (card.TextKey != textKey || !Equals(card.Value, value))
                {
                    card.TextKey = textKey;
                    card.Value = value;
                    card.Version++;
                }
                card.EndTick = endTick;
                return;
            }

            list.Add(new Card { Skill = skill, TextKey = textKey, Value = value, EndTick = endTick });
        }

        private static readonly Dictionary<int, string> TextKeys =
            Enum.GetValues<Skills>().ToDictionary(skill => (int)skill, skill => skill.ToString().ToLowerInvariant() + "_enemy_info");

        public static void Hide(uint playerKey, Skills skill)
        {
            if (cards.TryGetValue(playerKey, out var list))
                list.RemoveAll(card => card.Skill == skill);
        }

        public static List<Card> Of(uint playerKey)
        {
            if (cards.Count == 0 || !cards.TryGetValue(playerKey, out var list)) return none;

            int tick = SkillUtils.Tick;
            for (int i = list.Count - 1; i >= 0; i--)
                if (tick >= list[i].EndTick) list.RemoveAt(i);
            return list;
        }

        public static void Forget(uint playerKey) => cards.Remove(playerKey);

        public static void Clear() => cards.Clear();

        public static void Alert(CCSPlayerController? player, Skills skill, string textKey, float seconds, object? value = null)
        {
            if (player == null || !player.IsValid) return;

            if (PanoramaHud.Active(player))
                Show((PlayerManager.GetPlayerEvent(player) ?? player).Key(), skill, value, seconds, textKey);
            else
                player.PrintToCenterAlert(value == null ? player.GetTranslation(textKey) : player.GetTranslation(textKey, value));
        }
    }
}
