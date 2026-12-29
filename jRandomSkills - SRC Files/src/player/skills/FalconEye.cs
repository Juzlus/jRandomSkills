using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using static src.jRandomSkills;
using System.Collections.Concurrent;
using src.utils;

namespace src.player.skills
{
    public class FalconEye : ISkill
    {
        private const Skills skillName = Skills.FalconEye;
        private static readonly ConcurrentDictionary<uint, CameraInfo> cameras = [];

        private class CameraInfo(uint originalCameraRaw, uint cameraEntityIndex, uint? postProcessEntityIndex)
        {
            public uint OriginalCameraRaw { get; } = originalCameraRaw;
            public uint CameraEntityIndex { get; } = cameraEntityIndex;
            public uint? PostProcessEntityIndex { get; set; } = postProcessEntityIndex;
            public bool IsViewing { get; set; }
        }

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void NewRound()
        {
            foreach (var playerKey in cameras.Keys)
                RemoveCamera(playerKey);
        }

        public static void PlayerDisconnect(uint playerIndex)
        {
            RemoveCamera(playerIndex);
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
            ChangeCamera(player);
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            if (player == null) return;
            ChangeCamera(player, true);
            RemoveCamera(player.Key());
            EntityManager.DestroyPlayerEntities(player.Key());
        }

        public static void OnTick()
        {
            if (cameras.IsEmpty) return;

            foreach (var (playerKey, cameraInfo) in cameras)
            {
                if (!cameraInfo.IsViewing) continue;

                var player = PlayerManager.GetController(playerKey);
                if (player == null) continue;

                var pawn = player.PlayerPawn.Value;
                if (pawn == null || !pawn.IsValid) continue;

                if (pawn.LifeState != (byte)LifeState_t.LIFE_ALIVE)
                {
                    ChangeCamera(player, true);
                    continue;
                }

                var camera = Utilities.GetEntityFromIndex<CCSCustomPlayerCamera>((int)cameraInfo.CameraEntityIndex);
                if (camera != null && camera.IsValid)
                    camera.Teleport(null, new QAngle(90, pawn.V_angle.Y, 0), null);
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
            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid || pawn.CameraServices == null) return;

            cameras.TryGetValue(player.Key(), out var cameraInfo);

            if (forceToDefault || cameraInfo?.IsViewing == true)
            {
                if (cameraInfo != null)
                {
                    cameraInfo.IsViewing = false;
                    SetVolume(player, pawn, cameraInfo, false);
                    PlayerCamera.SetView(player.Key(), pawn, cameraInfo.OriginalCameraRaw, false);
                }

                BlockWeapon(player, false);
                return;
            }

            var camera = cameraInfo == null ? null
                : Utilities.GetEntityFromIndex<CCSCustomPlayerCamera>((int)cameraInfo.CameraEntityIndex);

            if (camera == null || !camera.IsValid)
            {
                RemoveCamera(player.Key());
                cameraInfo = CreateCamera(player);
                if (cameraInfo == null) return;

                camera = Utilities.GetEntityFromIndex<CCSCustomPlayerCamera>((int)cameraInfo.CameraEntityIndex);
                if (camera == null || !camera.IsValid) return;
            }

            cameraInfo!.IsViewing = true;
            SetVolume(player, pawn, cameraInfo, true);
            PlayerCamera.SetView(player.Key(), pawn, camera.EntityHandle.Raw, true);
            BlockWeapon(player, true);
        }

        private static CameraInfo? CreateCamera(CCSPlayerController player)
        {
            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid || pawn.AbsOrigin == null || pawn.CameraServices == null) return null;
            Vector pos = new(pawn.AbsOrigin.X, pawn.AbsOrigin.Y, pawn.AbsOrigin.Z + SkillsInfo.GetValue<float>(skillName, "distance"));

            var camera = PlayerCamera.Create(player.Key(), pawn, CustomCameraMode_t.CUSTOM_CAMERA_MODE_CONTROLLED, pos, new QAngle(90, pawn.AbsRotation?.Y ?? 0, 0));
            if (camera == null) return null;

            camera.AcceptInput("SetParent", pawn, pawn, "!activator");

            var cameraInfo = new CameraInfo(pawn.CameraServices.ViewEntity.Raw, camera.Index, null);
            cameras[player.Key()] = cameraInfo;
            return cameraInfo;
        }

        private static void RemoveCamera(uint playerKey)
        {
            if (!cameras.TryRemove(playerKey, out var cameraInfo)) return;

            EntityManager.DestroyEntity(cameraInfo.CameraEntityIndex);
            if (cameraInfo.PostProcessEntityIndex is { } index)
                EntityManager.DestroyEntity(index);
        }

        private static void BlockWeapon(CCSPlayerController player, bool block)
        {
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

        private static void SetVolume(CCSPlayerController player, CCSPlayerPawn pawn, CameraInfo info, bool on)
        {
            if (!on)
            {
                if (info.PostProcessEntityIndex is { } index)
                    EntityManager.DestroyEntity(index);

                info.PostProcessEntityIndex = null;
                return;
            }

            if (info.PostProcessEntityIndex == null && WorkshopEffects.Ready)
                info.PostProcessEntityIndex = WorkshopEffects.Volume(WorkshopEffects.PostProcessing("spectate-eye"), pawn, player.Key(), $"FalconEye_{player.Key()}", fadeTime: 0f);
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Uncommon, float distance = 1200f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float Distance { get; set; } = distance;
        }
    }
}