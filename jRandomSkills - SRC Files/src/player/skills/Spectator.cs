using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using static src.jRandomSkills;
using System.Collections.Concurrent;
using src.utils;

namespace src.player.skills
{
    public class Spectator : ISkill
    {
        private const Skills skillName = Skills.Spectator;
        private static readonly ConcurrentDictionary<uint, CameraInfo> cameras = [];
        private static readonly ConcurrentDictionary<uint, DateTime> lastUse = [];
        private static readonly ConcurrentDictionary<uint, QAngle> savedAngles = [];

        private class CameraInfo(uint originalCameraRaw)
        {
            public uint OriginalCameraRaw { get; } = originalCameraRaw;
            public uint CameraEntityIndex { get; set; }
            public uint TargetKey { get; set; }
            public uint? PostProcessEntityIndex { get; set; }
            public bool IsViewing => CameraEntityIndex != 0;
        }

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void NewRound()
        {
            foreach (var playerKey in cameras.Keys)
                RemoveCamera(playerKey);

            lastUse.Clear();
            savedAngles.Clear();
        }

        public static void PlayerDisconnect(uint playerIndex)
        {
            RemoveCamera(playerIndex);
            lastUse.TryRemove(playerIndex, out _);
            savedAngles.TryRemove(playerIndex, out _);
        }

        public static void WeaponPickup(EventItemPickup @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (!Instance.IsPlayerValid(player)) return;
            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo?.Skill != skillName) return;

            if (cameras.TryGetValue(player!.Key(), out var cameraInfo) && cameraInfo.IsViewing)
                BlockWeapon(player, true);
        }

        public static void UseSkill(CCSPlayerController player)
        {
            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn?.CBodyComponent == null) return;

            float cooldown = SkillsInfo.GetValue<float>(skillName, "useCooldown");
            if (lastUse.TryGetValue(player.Key(), out var last) && (DateTime.Now - last).TotalSeconds < cooldown) return;
            lastUse[player.Key()] = DateTime.Now;

            ChangeCamera(player);
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            if (player == null) return;
            ChangeCamera(player, true);
            RemoveCamera(player.Key());
            EntityManager.DestroyPlayerEntities(player.Key());
            lastUse.TryRemove(player.Key(), out _);
            savedAngles.TryRemove(player.Key(), out _);
        }

        public static void OnTick()
        {
            if (cameras.IsEmpty) return;

            foreach (var player in PlayerManager.GetTickPlayers())
            {
                if (player == null || !player.IsValid) continue;
                if (!cameras.TryGetValue(player.Key(), out var cameraInfo) || !cameraInfo.IsViewing) continue;

                var enemyPawn = PlayerManager.GetController(cameraInfo.TargetKey)?.PlayerPawn?.Value;
                var pawn = player.PlayerPawn?.Value;

                if (enemyPawn == null || !enemyPawn.IsValid || enemyPawn.Health <= 0 || (pawn != null && pawn.Health <= 0))
                    ChangeCamera(player, true);
            }
        }

        public static void CheckTransmit(TransmitList infoList)
        {
            if (cameras.IsEmpty) return;

            foreach (var (info, viewer) in infoList)
            {
                if (viewer == null || !viewer.IsValid) continue;

                foreach (var (ownerKey, camera) in cameras)
                {
                    if (camera.PostProcessEntityIndex is not { } index) continue;
                    if (ownerKey == viewer.Key() && camera.IsViewing) continue;
                    SkillUtils.HideTransmit(info, index);
                }
            }
        }

        private static void ChangeCamera(CCSPlayerController player, bool forceToDefault = false)
        {
            if (player == null || !player.IsValid) return;

            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid || pawn.CameraServices == null) return;

            cameras.TryGetValue(player.Key(), out var cameraInfo);
            uint originalCameraRaw = cameraInfo?.OriginalCameraRaw ?? pawn.CameraServices.ViewEntity.Raw;
            bool wasViewing = cameraInfo?.IsViewing == true;

            if (wasViewing)
            {
                var oldCamera = Utilities.GetEntityFromIndex<CCSCustomPlayerCamera>((int)cameraInfo!.CameraEntityIndex);
                if (oldCamera != null && oldCamera.IsValid)
                    EntityManager.DestroyEntity(oldCamera.Index);
            }

            uint newCameraRaw = 0;
            if (!forceToDefault && (!wasViewing || pawn.CameraServices.ViewEntity.Raw == originalCameraRaw))
                newCameraRaw = CreateCamera(player);

            bool defaultCam = newCameraRaw == 0 || pawn.CameraServices.ViewEntity.Raw != originalCameraRaw;
            pawn.CameraServices.ViewEntity.Raw = defaultCam ? originalCameraRaw : newCameraRaw;
            NetStateFast.Changed(pawn, "CBasePlayerPawn", "m_pCameraServices");

            if (cameras.TryGetValue(player.Key(), out var current))
            {
                if (defaultCam)
                {
                    current.CameraEntityIndex = 0;
                    if (current.PostProcessEntityIndex is { } index)
                        EntityManager.DestroyEntity(index);

                    current.PostProcessEntityIndex = null;
                }
                else
                    EnsureVolume(player, pawn, current);
            }

            BlockWeapon(player, !defaultCam);
            AlignView(player, pawn, defaultCam);
        }

        private static void EnsureVolume(CCSPlayerController player, CCSPlayerPawn pawn, CameraInfo cameraInfo)
        {
            if (!WorkshopEffects.Ready || cameraInfo.PostProcessEntityIndex != null) return;
            cameraInfo.PostProcessEntityIndex = WorkshopEffects.Volume(WorkshopEffects.PostProcessing("spectate-eye"), pawn, player.Key(), $"Spectator_{player.Key()}", 0, 0, 0);
        }

        private static void RemoveCamera(uint playerKey)
        {
            if (!cameras.TryRemove(playerKey, out var cameraInfo)) return;

            if (cameraInfo.IsViewing)
                EntityManager.DestroyEntity(cameraInfo.CameraEntityIndex);

            if (cameraInfo.PostProcessEntityIndex is { } index)
                EntityManager.DestroyEntity(index);
        }

        private static void AlignView(CCSPlayerController player, CCSPlayerPawn pawn, bool defaultCam)
        {
            if (pawn.LifeState != (byte)LifeState_t.LIFE_ALIVE) return;

            if (defaultCam)
            {
                if (savedAngles.TryRemove(player.Key(), out var saved))
                    pawn.Look(saved);
                return;
            }

            if (!cameras.TryGetValue(player.Key(), out var cameraInfo)) return;

            var enemyPawn = PlayerManager.GetController(cameraInfo.TargetKey)?.PlayerPawn?.Value;
            if (enemyPawn == null || !enemyPawn.IsValid) return;

            savedAngles.TryAdd(player.Key(), new QAngle(pawn.V_angle.X, pawn.V_angle.Y, 0));
            pawn.Look(new QAngle(enemyPawn.EyeAngles.X, enemyPawn.EyeAngles.Y, 0));
        }

        private static uint CreateCamera(CCSPlayerController player)
        {
            var viewer = player.PlayerPawn.Value;
            if (viewer == null || !viewer.IsValid) return 0;

            var enemies = PlayerManager.GetTickPlayers().Where(p =>
                p != null &&
                p.IsValid &&
                p.Team != player.Team &&
                p.PlayerPawn?.Value != null &&
                p.PlayerPawn.Value.IsValid &&
                p.PlayerPawn.Value.Health > 0).ToList();

            if (enemies.Count == 0) return 0;

            cameras.TryGetValue(player.Key(), out var cameraInfo);
            uint lastTarget = cameraInfo?.TargetKey ?? 0;
            if (lastTarget != 0 && enemies.Count > 1)
                enemies.RemoveAll(p => p.Key() == lastTarget);

            var enemy = enemies[Random.Shared.Next(enemies.Count)];
            var pawn = enemy.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid) return 0;

            CBaseEntity target = pawn;
            bool followEyes = true;
            var entities = EntityManager.GetPlayerEntities(enemy.Key(), "empty_prop");
            if (entities.Count > 0)
            {
                var entity = Utilities.GetEntityFromIndex<CDynamicProp>((int)entities[0]);
                if (entity != null && entity.IsValid)
                {
                    target = entity;
                    followEyes = false;
                }
            }

            var camera = PlayerCamera.Create(player.Key(), viewer, CustomCameraMode_t.CUSTOM_CAMERA_MODE_FOLLOW_POSITION);
            if (camera == null) return 0;

            PlayerCamera.Follow(camera, target, SkillsInfo.GetValue<float>(skillName, "distance"), followEyes ? 0f : 34f, followEyes);

            if (cameraInfo == null)
            {
                cameraInfo = new CameraInfo(viewer.CameraServices?.ViewEntity.Raw ?? 0);
                cameras[player.Key()] = cameraInfo;
            }

            cameraInfo.CameraEntityIndex = camera.Index;
            cameraInfo.TargetKey = enemy.Key();
            return camera.EntityHandle.Raw;
        }

        private static void BlockWeapon(CCSPlayerController player, bool block)
        {
            if (player == null || !player.IsValid) return;
            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid || pawn.WeaponServices == null) return;

            foreach (var weapon in pawn.WeaponServices.MyWeapons)
                if (weapon != null && weapon.IsValid && weapon.Value != null && weapon.Value.IsValid)
                {
                    weapon.Value.NextPrimaryAttackTick = block ? int.MaxValue : SkillUtils.Tick;
                    weapon.Value.NextSecondaryAttackTick = block ? int.MaxValue : SkillUtils.Tick;

                    NetStateFast.Changed(weapon.Value, "CBasePlayerWeapon", "m_nNextPrimaryAttackTick");
                    NetStateFast.Changed(weapon.Value, "CBasePlayerWeapon", "m_nNextSecondaryAttackTick");
                }
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Rare, float distance = 135f, float useCooldown = .5f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float Distance { get; set; } = distance;
            public float UseCooldown { get; set; } = useCooldown;
        }
    }
}