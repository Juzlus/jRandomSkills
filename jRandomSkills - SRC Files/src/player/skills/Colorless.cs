using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;

namespace src.player.skills
{
    public class Colorless : ISkill
    {
        private const Skills skillName = Skills.Colorless;
        private static readonly CurseVolume curse = new(skillName, false);

        public static void LoadSkill() => curse.LoadSkill();
        public static void PlayerDisconnect(uint playerIndex) => curse.PlayerDisconnect(playerIndex);
        public static void NewRound() => curse.NewRound();
        public static void OnTick() => curse.OnTick();
        public static void EnableSkill(CCSPlayerController player) => curse.EnableSkill(player);
        public static void TypeSkill(CCSPlayerController player, string[] commands) => curse.TypeSkill(player, commands);
        public static void DisableSkill(CCSPlayerController player) => curse.DisableSkill(player);
        public static void PlayerDeath(EventPlayerDeath @event) => curse.PlayerDeath(@event);
        public static void CheckTransmit(TransmitList infoList) => curse.CheckTransmit(infoList);

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Uncommon, string postProcessing = "lighting/postprocessing/effects/pet_bw.vpost", float fadeTime = .5f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public string PostProcessing { get; set; } = postProcessing;
            public float FadeTime { get; set; } = fadeTime;
        }
    }
}
