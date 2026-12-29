using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;
using static src.jRandomSkills;

namespace src.player.skills
{
    public class BladeMaster : ISkill
    {
        private const Skills skillName = Skills.BladeMaster;
        private static readonly string[] noReflectionWeapon = ["inferno", "flashbang", "smokegrenade", "decoy", "hegrenade", "knife", "taser", "bayonet"];
        private static readonly List<CCSPlayerController> holderBuffer = [];
        private const string sparkParticle = "particles/impact_fx/impact_helmet_headshot_spark.vpcf";
        private const float sparkDistance = 18f;
        private const float sparkHeight = 46f;

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
            Instance.AddToManifest(sparkParticle);
        }

        public static void OnTick()
        {
            var modifier = SkillsInfo.GetValue<float>(skillName, "velocityModifier");

            PlayerManager.FillSkillHolders(skillName, holderBuffer);
            if (holderBuffer.Count == 0) return;

            foreach (var player in holderBuffer)
            {
                var playerPawn = player.PlayerPawn?.Value;
                if (playerPawn == null || !playerPawn.IsValid || playerPawn.VelocityModifier == 0) continue;

                var weaponServices = playerPawn.WeaponServices;
                if (weaponServices == null) continue;

                if (weaponServices.ActiveWeapon == null
                    || !weaponServices.ActiveWeapon.IsValid
                    || weaponServices.ActiveWeapon.Value == null
                    || !weaponServices.ActiveWeapon.Value.IsValid
                    || (weaponServices.ActiveWeapon.Value.DesignerName != "weapon_knife"
                        && weaponServices.ActiveWeapon.Value.DesignerName != "weapon_bayonet"))
                    continue;

                playerPawn.VelocityModifier = modifier;
            }
        }

        public static bool PlayerHurtPre(EventPlayerHurt @event)
        {
            var attacker = PlayerManager.GetPlayerEvent(@event.Attacker);
            var victim = PlayerManager.GetPlayerEvent(@event.Userid);
            var weapon = @event.Weapon;
            int hitgroup = @event.Hitgroup;

            if (victim == null || !victim.IsValid || attacker == null || !attacker.IsValid || attacker == victim) return false;

            var playerInfo = PlayerManager.GetPlayer(victim);
            if (playerInfo?.Skill != skillName) return false;

            if (string.IsNullOrEmpty(weapon) || noReflectionWeapon.Contains(weapon)) return false;

            float chance = (hitgroup == (int)HitGroup_t.HITGROUP_LEFTLEG || hitgroup == (int)HitGroup_t.HITGROUP_RIGHTLEG)
                ? SkillsInfo.GetValue<float>(skillName, "legReflectionChance")
                : SkillsInfo.GetValue<float>(skillName, "torseReflectionChance");

            var victimPawn = victim.PlayerPawn?.Value;
            if (victimPawn == null || !victimPawn.IsValid || Instance.Random.NextDouble() > chance)
                return false;

            var weaponServices = victimPawn.WeaponServices;
            if (weaponServices == null) return false;

            if (weaponServices.ActiveWeapon == null
                || !weaponServices.ActiveWeapon.IsValid
                || weaponServices.ActiveWeapon.Value == null
                || !weaponServices.ActiveWeapon.Value.IsValid
                || (weaponServices.ActiveWeapon.Value.DesignerName != "weapon_knife"
                    && weaponServices.ActiveWeapon.Value.DesignerName != "weapon_bayonet"))
                return false;

            SkillUtils.RestoreHealth(victim);
            SkillSounds.Blocked(victim);
            Sparks(victimPawn, victim.Key());
            return true;
        }

        private static void Sparks(CCSPlayerPawn pawn, uint ownerKey)
        {
            if (pawn.AbsOrigin == null) return;

            var ahead = SkillUtils.GetForwardVector(new QAngle(0, pawn.EyeAngles.Y, 0)) * sparkDistance;
            EntityManager.CreateTrackedParticleSystem(ownerKey, sparkParticle, 1f, new Vector(pawn.AbsOrigin.X + ahead.X, pawn.AbsOrigin.Y + ahead.Y, pawn.AbsOrigin.Z + sparkHeight));
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Rare, float torseReflectionChance = 0.92f, float legReflectionChance = 0.75f, float velocityModifier = .85f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float TorseReflectionChance { get; set; } = torseReflectionChance;
            public float LegReflectionChance { get; set; } = legReflectionChance;
            public float VelocityModifier { get; set; } = velocityModifier;
        }
    }
}