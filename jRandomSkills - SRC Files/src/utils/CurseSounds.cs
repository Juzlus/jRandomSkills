using CounterStrikeSharp.API.Core;
using src.player;

namespace src.utils
{
    public static class CurseSounds
    {
        private const float settleSeconds = .2f;
        private const float curserShare = .6f;

        private static readonly string[] instantCurses =
            [nameof(Skills.Bankrupt), nameof(Skills.LifeSwap), nameof(Skills.MoneySwap), nameof(Skills.Thief), nameof(Skills.Deactivator)];

        private static readonly Dictionary<uint, uint> victimByCurser = [];

        public static void Clear() => victimByCurser.Clear();

        public static void Cast(string skill, object[]? param)
        {
            if (param is not [CCSPlayerController curser, string[] { Length: > 0 } target]) return;
            if (!uint.TryParse(target[0], out uint victimKey)) return;

            var info = PlayerManager.GetPlayer(curser);
            if (info == null || info.SkillUsed || info.Skill.ToString() != skill) return;

            uint curserKey = curser.Key();
            SafeTimer.Add(settleSeconds, () =>
            {
                if (!info.SkillUsed && info.Skill.ToString() == skill) return;

                if (!instantCurses.Contains(skill)) victimByCurser[curserKey] = victimKey;
                Play(victimKey, "curse_cast", "UI.ArmsRace.FinalKill_Tone", 1f);
                Play(curserKey, "curse_cast", "UI.ArmsRace.FinalKill_Tone", curserShare);
            }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
        }

        public static void Lift(CCSPlayerController curser)
        {
            if (victimByCurser.Remove(curser.Key(), out uint victimKey) && PlayerManager.GetController(victimKey)?.IsAlive() == true)
                Play(victimKey, "curse_lift", "Healthshot.Success", 1f);
        }

        private static void Play(uint playerKey, string name, string stock, float share)
        {
            float volume = Config.LoadedConfig.CurseSoundVolume * share;
            if (volume > 0f)
                SkillUtils.EmitSoundToPlayer(PlayerManager.GetController(playerKey), WorkshopEffects.SoundOr(name, stock), volume);
        }
    }
}
