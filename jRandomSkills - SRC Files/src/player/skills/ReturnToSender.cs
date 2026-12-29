using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using static src.jRandomSkills;
using System.Collections.Concurrent;
using src.utils;

namespace src.player.skills
{
    public class ReturnToSender : ISkill
    {
        private const Skills skillName = Skills.ReturnToSender;
        private static readonly ConcurrentDictionary<(uint Attacker, uint Victim), byte> playersToSender = [];

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void NewRound()
        {
            playersToSender.Clear();
        }

        public static void PlayerHurt(EventPlayerHurt @event)
        {
            var attacker = PlayerManager.GetPlayerEvent(@event.Attacker);
            var victim = PlayerManager.GetPlayerEvent(@event.Userid);

            if (!Instance.IsPlayerValid(attacker) || !Instance.IsPlayerValid(victim) || attacker == victim) return;
            var attackerInfo = PlayerManager.GetPlayer(attacker);
            if (attackerInfo == null || attackerInfo.Skill != skillName) return;

            if (playersToSender.ContainsKey((attacker!.Key(), victim!.Key())))
                return;

            var spawnpoint = SkillUtils.GetSpawnPointVector(victim);
            if (spawnpoint == null) return;

            WorkshopEffects.Blink(victim!.PlayerPawn!.Value!.AbsOrigin, spawnpoint);
            victim.PlayerPawn.Value.Teleport(spawnpoint);
            playersToSender.TryAdd((attacker.Key(), victim.Key()), 0);
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            foreach (var pair in playersToSender.Keys)
                if (pair.Attacker == player.Key())
                    playersToSender.TryRemove(pair, out _);
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Common) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
        }
    }
}