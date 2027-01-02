using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Utils;
using jRandomSkills.src.utils;
using src.utils;
using System.Collections.Concurrent;

namespace src.player.skills
{
    public class ToxicSmoke : ISkill
    {
        private const Skills skillName = Skills.ToxicSmoke;
        private static readonly ConcurrentDictionary<Vector, (uint Owner, uint? Effect)> smokes = [];

        private static void RemoveOwnerSmokes(uint ownerIndex)
        {
            foreach (var smoke in smokes)
                if (smoke.Value.Owner == ownerIndex)
                    RemoveSmoke(smoke.Key);
        }

        private static void RemoveSmoke(Vector position)
        {
            if (smokes.TryRemove(position, out var smoke) && smoke.Effect != null)
                WorkshopEffects.Hide(smoke.Effect.Value);
        }
        private readonly static ConcurrentDictionary<uint, int> playersWithSkill = [];

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void PlayerDisconnect(uint playerIndex)
        {
            playersWithSkill.TryRemove(playerIndex, out _);
        }

        public static void NewRound()
        {
            smokes.Clear();
        }

        public static void SmokegrenadeDetonate(EventSmokegrenadeDetonate @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null || !player.IsValid) return;

            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo?.Skill != skillName) return;

            Vector position = new(@event.X, @event.Y, @event.Z);
            uint? effect = WorkshopEffects.Ready ? WorkshopEffects.Show("toxic", position, SkillsInfo.GetValue<float>(skillName, "smokeRadius"), 0f) : null;
            smokes.TryAdd(position, (player.Key(), effect));
        }

        public static void SmokegrenadeExpired(EventSmokegrenadeExpired @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null || !player.IsValid) return;

            foreach (var smoke in smokes.Keys.Where(v => v.X == @event.X && v.Y == @event.Y && v.Z == @event.Z))
                RemoveSmoke(smoke);
        }

        public static void OnEntitySpawned(CEntityInstance entity)
        {
            var name = entity.DesignerName;
            if (name != "smokegrenade_projectile") return;

            var grenade = entity.As<CBaseCSGrenadeProjectile>();
            if (grenade == null || !grenade.IsValid || grenade.OwnerEntity == null || !grenade.OwnerEntity.IsValid || grenade.OwnerEntity.Value == null || !grenade.OwnerEntity.Value.IsValid) return;

            var pawn = grenade.OwnerEntity.Value.As<CCSPlayerPawn>();
            if (pawn == null || !pawn.IsValid || pawn.Controller == null || !pawn.Controller.IsValid || pawn.Controller.Value == null || !pawn.Controller.Value.IsValid) return;

            var player = pawn.Controller.Value.As<CCSPlayerController>();
            if (player == null || !player.IsValid) return;

            var playerInfo = PlayerManager.GetPlayer(PlayerManager.GetPlayerEvent(player) ?? player);
            if (playerInfo?.Skill != skillName) return;

            Server.NextFrame(() =>
            {
                if (entity == null || !entity.IsValid) return;
                var smoke = entity.As<CSmokeGrenadeProjectile>();
                smoke.SmokeColor.X = 255;
                smoke.SmokeColor.Y = 0;
                smoke.SmokeColor.Z = 255;
            });
        }

        public static void OnTick()
        {
            int tick = Math.Max(1, SkillsInfo.GetValue<int>(skillName, "tickCooldown"));
            if (SkillUtils.Tick % tick != 0) return;

            float smokeRadius = SkillsInfo.GetValue<float>(skillName, "smokeRadius");
            int smokeDamage = SkillsInfo.GetValue<int>(skillName, "smokeDamage");

            foreach (var smoke in smokes)
            {
                var thrower = PlayerManager.GetController(smoke.Value.Owner);
                if (thrower != null && !thrower.IsValid) thrower = null;

                foreach (var player in PlayerManager.GetTickPlayers().Where(p => p.IsValid))
                {
                    var eventPlayer = PlayerManager.GetPlayerEvent(player);
                    if (eventPlayer == null || !eventPlayer.IsValid) continue;

                    var pawn = eventPlayer.PlayerPawn.Value;
                    if (pawn == null || !pawn.IsValid || pawn.AbsOrigin == null) continue;

                    if (SkillUtils.GetDistance(smoke.Key, pawn.AbsOrigin) > smokeRadius) continue;

                    int damage = smokeDamage;
                    if (thrower != null && eventPlayer.Key() != thrower.Key() && pawn.TeamNum == thrower.TeamNum)
                    {
                        if (!SkillsInfo.GetValue<bool>(skillName, "friendlyFire")) continue;

                        damage = (int)MathF.Round(smokeDamage * SkillUtils.GetTeamDamageMultiplier(skillName));
                        if (damage <= 0) continue;
                    }

                    StatusCards.Show(eventPlayer.Key(), skillName, damage, tick / 64f + .5f);
                    if (SkillUtils.TakeHealth(pawn, damage, thrower, KillfeedIcons.Smokegrenade, skillName))
                        SkillUtils.EmitSoundToPlayer(eventPlayer, "Player.DamageBody.Victim", SkillsInfo.GetValue<float>(skillName, "soundVolume"));
                }
            }
        }

        public static void GrenadeThrown(EventGrenadeThrown @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null || !player.IsValid) return;

            var weapon = @event.Weapon;
            if (weapon != "smokegrenade") return;

            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo?.Skill != skillName) return;

            if (playersWithSkill.TryGetValue(player.Key(), out int grenadesLeft) && grenadesLeft > 1)
            {
                playersWithSkill[player.Key()] = grenadesLeft - 1;
                SkillUtils.UpdateGrenadeCount(player, CsItem.SmokeGrenade, grenadesLeft - 1);
            }
        }

        public static void WeaponEquip(EventItemEquip @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            var weapon = @event.Item;
            if (player == null || !player.IsValid) return;

            if (playersWithSkill.TryGetValue(player.Key(), out int grenadesLeft) && grenadesLeft > 1 && SkillUtils.ThrewGrenadeRecently(player))
                SkillUtils.UpdateGrenadeCount(player, CsItem.SmokeGrenade, grenadesLeft);
        }

        public static void WeaponPickup(EventItemPickup @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null || !player.IsValid) return;

            var weapon = @event.Item;
            if (string.IsNullOrEmpty(weapon) || weapon != "smokegrenade") return;

            if (playersWithSkill.TryGetValue(player.Key(), out int grenadesLeft))
                playersWithSkill[player.Key()] = SkillUtils.ClampGrenadeAfterPickup(player, CsItem.SmokeGrenade, grenadesLeft);
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            if (player == null || !player.IsValid) return;
            SkillUtils.SetSkillHud(player, "toxicsmoke_hud", Math.Round(SkillsInfo.GetValue<int>(skillName, "smokeDamage") * 64f / Math.Max(1, SkillsInfo.GetValue<int>(skillName, "tickCooldown")), 1));


            int grenadeLimit = SkillsInfo.GetValue<int>(skillName, "grenadeLimit");
            SkillUtils.TryGiveWeapon(player, CsItem.SmokeGrenade);
            playersWithSkill[player.Key()] = grenadeLimit;

            SkillUtils.UpdateGrenadeCount(player, CsItem.SmokeGrenade, grenadeLimit);
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            SkillUtils.ResetPrintHTML(player);
            if (player == null || !player.IsValid) return;

            playersWithSkill.TryRemove(player.Key(), out _);
            RemoveOwnerSmokes(player.Key());
            SkillUtils.UpdateGrenadeCount(player, CsItem.SmokeGrenade, 1);
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Common, int smokeDamage = 6, float smokeRadius = 180, int tickCooldown = 17, int grenadeLimit = 1, float dmgReductionForTeamates = 0.5f, float soundVolume = .3f, bool friendlyFire = true) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float SoundVolume { get; set; } = soundVolume;
            public int SmokeDamage { get; set; } = smokeDamage;
            public float SmokeRadius { get; set; } = smokeRadius;
            public int TickCooldown { get; set; } = tickCooldown;
            public int GrenadeLimit { get; set; } = grenadeLimit;
            public float DmgReductionForTeamates { get; set; } = dmgReductionForTeamates;
            public bool FriendlyFire { get; set; } = friendlyFire;
        }
    }
}