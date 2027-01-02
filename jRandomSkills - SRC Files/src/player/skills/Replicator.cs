using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.Utils;
using jRandomSkills.src.utils;
using src.utils;
using System.Collections.Concurrent;

namespace src.player.skills
{
    public class Replicator : ISkill
    {
        private const Skills skillName = Skills.Replicator;
        private static readonly ConcurrentDictionary<uint, PlayerSkillInfo> SkillPlayerInfo = [];
        private static readonly ConcurrentDictionary<uint, byte> consumedReplicas = [];
        private static readonly object setLock = new();

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void NewRound()
        {
            lock (setLock)
            {
                SkillPlayerInfo.Clear();
                consumedReplicas.Clear();
            }
        }

        public static void OnTick()
        {
            if (!SkillUtils.IsHudFrame()) return;
            foreach (var player in PlayerManager.GetTickPlayers())
            {
                var playerInfo = PlayerManager.GetPlayer(player);
                if (playerInfo?.Skill == skillName)
                    if (SkillPlayerInfo.TryGetValue(player.Key(), out var skillInfo))
                        skillInfo.UpdateHud(player, skillName);
            }
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            SkillPlayerInfo.TryAdd(player.Key(), new PlayerSkillInfo
            {
                SteamID = player.Key(),
                CanUse = true,
                Cooldown = DateTime.MinValue,
            });
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            if (player == null || !player.IsValid) return;
            SkillPlayerInfo.TryRemove(player.Key(), out _);
            EntityManager.DestroyPlayerEntities(player.Key());
            SkillUtils.ResetPrintHTML(player);
        }

        public static void UseSkill(CCSPlayerController player)
        {
            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn?.CBodyComponent == null) return;

            if (SkillPlayerInfo.TryGetValue(player.Key(), out var skillInfo))
            {
                if (!player.IsValid || !player.IsAlive()) return;
                if (skillInfo.CanUse)
                {
                    skillInfo.CanUse = false;
                    skillInfo.Cooldown = DateTime.Now;
                    CreateReplica(player);
                }
            }
        }

        private static void CreateReplica(CCSPlayerController player)
        {
            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn == null || !playerPawn.IsValid || playerPawn.AbsOrigin == null || playerPawn.AbsRotation == null)
                return;

            string idleAnim = "idle_for_turns_stand_knife";
            string idleDuckAnim = "idle_for_turns_crouch_knife";
            string enityName = $"Replica_{SkillUtils.Tick}_{(player.Team == CsTeam.CounterTerrorist ? "CT" : "TT")}";

            var (replica, clone) = EntityManager.CreatePlayerReplica(enityName, player, 40f, idleAnim, idleDuckAnim);
            if (replica == null || !replica.IsValid || clone == null || !clone.IsValid) return;

            consumedReplicas.TryRemove(replica.Index, out _);
        }

        public static void OnTakeDamage(CBaseEntity damagedEntity, CTakeDamageInfo damageInfo)
        {
            if (SkillsInfo.GetValue<bool>(skillName, "disableOnFreezeTime") && SkillUtils.IsFreezeTime()) return;

            if (damagedEntity == null || damagedEntity.Entity == null || damageInfo == null || damageInfo.Attacker == null || damageInfo.Attacker.Value == null)
                return;

            if (string.IsNullOrEmpty(damagedEntity.Entity.Name)) return;
            if (!damagedEntity.Entity.Name.StartsWith("Replica_")) return;

            var replica = damagedEntity.As<CPhysicsPropMultiplayer>();
            if (replica == null || !replica.IsValid) return;

            if (!consumedReplicas.TryAdd(replica.Index, 0)) return;

            SkillSounds.Emit(replica, "GlassBottle.BulletImpact", SkillsInfo.GetValue<float>(skillName, "soundVolume"));

            var owner = GetReplicaOwner(replica.Index);
            EntityManager.DestroyEntity(replica.Index);
            EntityManager.DestroyEntityByType($"Clone_{replica.Entity?.Name}");

            CCSPlayerPawn attackerPawn = new(damageInfo.Attacker.Value.Handle);
            if (attackerPawn.DesignerName != "player")
                return;

            var attackerTeam = attackerPawn.TeamNum;
            var replicaTeam = (replica.Entity?.Name ?? "").EndsWith("CT") ? 3 : 2;

            SkillUtils.TakeHealth(attackerPawn, attackerTeam != replicaTeam ? SkillsInfo.GetValue<int>(skillName, "EnemyTeamDamage") : SkillsInfo.GetValue<int>(skillName, "YourTeamDamage"), owner, KillfeedIcons.Player, skillName);
        }

        private static CCSPlayerController? GetReplicaOwner(uint replicaIndex)
        {
            var ownerIndex = EntityManager.GetEntityOwner(replicaIndex);
            if (ownerIndex == null) return null;

            return PlayerManager.GetController(ownerIndex.Value);
        }

        public class PlayerSkillInfo : SkillCooldown
        {
            public ulong SteamID { get; set; }
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = true, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = 2, Rarity rarity = Rarity.Common, float cooldown = 15f, int yourTeamDamage = 10, int enemyTeamDamage = 20, float soundVolume = .6f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float SoundVolume { get; set; } = soundVolume;
            public float Cooldown { get; set; } = cooldown;
            public int YourTeamDamage { get; set; } = yourTeamDamage;
            public int EnemyTeamDamage { get; set; } = enemyTeamDamage;
        }
    }
}
