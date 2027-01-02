using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;
using System.Collections.Concurrent;
using static src.jRandomSkills;

namespace src.player.skills
{
    public class Phoenix : ISkill
    {
        private const Skills skillName = Skills.Phoenix;
        private static readonly ConcurrentDictionary<uint, int> phoenixTicks = new();

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"), false);
        }

        public static void NewRound()
        {
            phoenixTicks.Clear();
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            if (player == null || !player.IsValid) return;
            phoenixTicks.TryRemove(player.Key(), out _);
        }

        public static void PlayerDisconnect(uint playerIndex)
        {
            phoenixTicks.TryRemove(playerIndex, out _);
        }

        public static void OnTakeDamage(CBaseEntity damagedEntity, CTakeDamageInfo damageInfo)
        {
            if (damagedEntity == null || !damagedEntity.IsValid || damageInfo == null) return;

            var victimPawn = damagedEntity.As<CCSPlayerPawn>();
            if (victimPawn == null || !victimPawn.IsValid || victimPawn.DesignerName != "player" || victimPawn.Health <= 0) return;

            var victimController = victimPawn.Controller.Value;
            if (victimController == null || !victimController.IsValid) return;

            var victim = victimController.As<CCSPlayerController>();
            if (victim == null || !victim.IsValid || !victim.PawnIsAlive) return;

            var victimInfo = PlayerManager.GetPlayer(PlayerManager.GetPlayerEvent(victim) ?? victim);
            if (victimInfo == null || victimInfo.Skill != skillName) return;

            if (SkillUtils.IsFriendlyFireBlocked(damageInfo, victimPawn)) return;

            if (JustRevived(victim))
            {
                damageInfo.Damage = 0;
                return;
            }

            if (!SkillUtils.IsPredictedLethal(damageInfo, victimPawn)) return;

            if (TryConsumeRevive(victim, victimPawn))
                damageInfo.Damage = 0;
        }

        public static float NextChance(float chance, float loss) => chance * (1f - Math.Clamp(loss, 0f, 1f));

        public static bool JustRevived(CCSPlayerController? victim) =>
            victim != null && phoenixTicks.TryGetValue(victim.Key(), out int savedTick) && SkillUtils.InReviveGrace(savedTick, SkillUtils.Tick);

        public static bool TryConsumeRevive(CCSPlayerController? victim, CCSPlayerPawn? victimPawn)
        {
            if (victim == null || !victim.IsValid || !victim.PawnIsAlive) return false;
            if (victimPawn == null || !victimPawn.IsValid) return false;

            var victimInfo = PlayerManager.GetPlayer(PlayerManager.GetPlayerEvent(victim) ?? victim);
            if (victimInfo == null || victimInfo.Skill != skillName) return false;

            if (victim.TeamChanged) return false;
            if (victimInfo.SkillChance is float chance)
            {
                if (Instance.Random.NextDouble() > chance) return false; // roll failed -> die
                victimInfo.SkillChance = NextChance(chance, SkillsInfo.GetValue<float>(skillName, "chanceLoss"));
            }

            phoenixTicks[victim.Key()] = SkillUtils.Tick;

            victimPawn.Health = 100;
            NetStateFast.Changed(victimPawn, "CBaseEntity", "m_iHealth");

            SkillUtils.PrintToChat(victim, $"{victim.GetTranslation("phoenix_respawn")} {victim.GetSkillDescription(skillName, victimInfo.SkillChance)}");

            Server.NextFrame(() =>
            {
                if (victim == null || !victim.IsValid) return;
                var pawn = victim.PlayerPawn.Value;
                if (pawn == null || !pawn.IsValid) return;

                WorkshopEffects.Burst("phoenix", pawn.AbsOrigin);

                var spawnpoint = SkillUtils.GetSpawnPointVector(victim);
                if (spawnpoint == null) return;

                pawn.Teleport(spawnpoint);
            });

            return true;
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo == null) return;

            float newChance = (float)Instance.Random.NextDouble() * (SkillsInfo.GetValue<float>(skillName, "ChanceTo") - SkillsInfo.GetValue<float>(skillName, "ChanceFrom")) + SkillsInfo.GetValue<float>(skillName, "ChanceFrom");
            playerInfo.SkillChance = newChance;

            SkillUtils.PrintToChat(player, $"{ChatColors.DarkRed}{player.GetSkillName(skillName)}{ChatColors.Lime}: {player.GetSkillDescription(skillName, newChance)}",
                border: !PlayerManager.GetTickPlayers().Any(p => p.Team == player.Team && p != player) ? "tb" : "t");
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Common, float chanceFrom = 0.15f, float chanceTo = 0.35f, float chanceLoss = 0.5f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float ChanceFrom { get; set; } = chanceFrom;
            public float ChanceTo { get; set; } = chanceTo;
            public float ChanceLoss { get; set; } = chanceLoss;
        }
    }
}
