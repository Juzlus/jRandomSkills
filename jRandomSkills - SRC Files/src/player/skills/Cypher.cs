using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;
using System.Collections.Concurrent;
using System.Numerics;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;
using Vector = CounterStrikeSharp.API.Modules.Utils.Vector;

namespace src.player.skills
{
    public class Cypher : ISkill
    {
        private const Skills skillName = Skills.Cypher;
        private static readonly ConcurrentDictionary<uint, PlayerSkill> playersInfo = new();
        private static readonly ConcurrentDictionary<(uint Owner, uint Target), int> seen = [];
        private static readonly object setLock = new();
        private const int watchTicks = 16;
        private const float watchDistance = 3000f;
        private const float watchDot = .7f;
        private const float lensDistance = 25f;

        private const string cameraPropModel = "models/props/de_train/hr_train_s2/train_electronics/train_electronics_security_camera_01.vmdl";

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
            jRandomSkills.Instance.AddToManifest(cameraPropModel);
        }

        public static void NewRound()
        {
            foreach (var playerSkill in playersInfo.Values)
                KillCamera(playerSkill);
            lock (setLock)
            {
                playersInfo.Clear();
                seen.Clear();
            }
        }

        public static void UseSkill(CCSPlayerController player)
        {
            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn?.CBodyComponent == null) return;
            if (playersInfo.TryGetValue(player.Key(), out var playerSkill))
                ChangeCamera(playerSkill);
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            if (player.PlayerPawn.Value == null || player.PlayerPawn.Value.CameraServices == null) return;
            playersInfo.TryAdd(player.Key(), new PlayerSkill
            {
                Player = player.Key(),
                CameraProp = null,
                CameraView = null,
                CameraActive = false,
                NextCamera = 0,
                NoSpace = 0,
                PlayerCameraRaw = player.PlayerPawn.Value.CameraServices.ViewEntity.Raw,
                LastPlayerAngle = QAngle.Zero,
                LastCameraAngle = QAngle.Zero
            });
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            if (playersInfo.TryGetValue(player.Key(), out var playerSkill))
            {
                ChangeCamera(playerSkill, true);
                KillCamera(playerSkill);
            }
            playersInfo.TryRemove(player.Key(), out _);
            SkillUtils.ResetPrintHTML(player);
        }

        private static void KillCamera(PlayerSkill playerSkill)
        {
            if (playerSkill == null) return;

            if (playerSkill.CameraView.HasValue && playerSkill.CameraView.Value != 0)
            {
                SkillUtils.SafeKillEntity<CDynamicProp>(playerSkill.CameraView);
                playerSkill.CameraView = null;
            }

            if (playerSkill.CameraProp.HasValue && playerSkill.CameraProp.Value != 0)
            {
                var cameraProp = Utilities.GetEntityFromIndex<CDynamicProp>((int)playerSkill.CameraProp);
                if (cameraProp != null && cameraProp.IsValid)
                    SkillSounds.Emit(cameraProp, "SolidMetal.BulletImpact", SkillsInfo.GetValue<float>(skillName, "soundVolume"));

                SkillUtils.SafeKillEntity<CDynamicProp>(playerSkill.CameraProp);
                playerSkill.CameraProp = null;
            }

            playerSkill.CameraActive = false;
            playerSkill.NextCamera = SkillUtils.Tick + SkillsInfo.GetValue<float>(skillName, "Cooldown") * 64;
            playerSkill.Recharging = true;

            HideCameraHud(playerSkill.Player);
        }

        public static void OnTick()
        {
            if (!playersInfo.IsEmpty && SkillUtils.Tick % watchTicks == 0)
                foreach (var playerSkill in playersInfo.Values)
                    Watch(playerSkill);
            ShowSeen();

            foreach (var player in PlayerManager.GetTickPlayers())
            {
                var playerSkill = playersInfo.GetValueOrDefault(player.Key());
                if (playerSkill == null) continue;

                if (playerSkill.CameraActive && playerSkill.CameraView != null && playerSkill.CameraView != 0)
                {
                    var enemy = PlayerManager.GetController(playerSkill.Player);
                    if (enemy == null || !enemy.IsValid || enemy.PlayerPawn == null) continue;

                    var enemyPawn = enemy.PlayerPawn.Value;
                    if (enemyPawn == null || !enemyPawn.IsValid) continue;

                    if (enemyPawn.LifeState != (byte)LifeState_t.LIFE_ALIVE)
                    {
                        DisableSkill(enemy);
                        continue;
                    }

                    if ((enemy.Buttons & PlayerButtons.Attack) == 0)
                        playerSkill.FireReady = true;
                    else if (playerSkill.FireReady)
                    {
                        ChangeCamera(playerSkill, true);
                        KillCamera(playerSkill);
                        BlockWeapon(enemy, false, 32);
                    }
                }

                if (SkillUtils.IsHudFrame()) UpdateHUD(playerSkill);
            }
        }

        private static void Watch(PlayerSkill playerSkill)
        {
            float seconds = SkillsInfo.GetValue<float>(skillName, "radarDuration");
            if (seconds <= 0f || !playerSkill.CameraProp.HasValue) return;

            var owner = PlayerManager.GetController(playerSkill.Player);
            var camera = Utilities.GetEntityFromIndex<CDynamicProp>((int)playerSkill.CameraProp.Value);
            if (owner == null || !owner.IsValid || camera == null || !camera.IsValid || camera.AbsOrigin == null || camera.AbsRotation == null) return;

            var ownerPawn = owner.PlayerPawn?.Value;
            var angle = playerSkill.CameraActive && ownerPawn != null && ownerPawn.IsValid ? ownerPawn.V_angle
                : playerSkill.LastCameraAngle != QAngle.Zero ? playerSkill.LastCameraAngle : camera.AbsRotation;

            Vector forward = SkillUtils.GetForwardVector(angle);
            Vector lens = camera.AbsOrigin + SkillUtils.GetForwardVector(camera.AbsRotation) * lensDistance;
            ulong mask = (ulong)(Contents.Solid | Contents.Window | Contents.PassBullets);

            foreach (var enemy in PlayerManager.GetAliveSnapshot())
            {
                if (enemy.Team == owner.Team || enemy.Controller.PlayerPawn?.Value is not { Render.A: >= 200 }) continue;

                Vector toEnemy = new(enemy.X - lens.X, enemy.Y - lens.Y, enemy.Z + 50f - lens.Z);
                float distance = toEnemy.Length();
                if (distance > watchDistance || distance < 1f) continue;
                if ((toEnemy.X * forward.X + toEnemy.Y * forward.Y + toEnemy.Z * forward.Z) / distance < watchDot) continue;

                var trace = RayTrace.TraceShape(owner, lens, lens + toEnemy, mask);
                if (trace.HasValue && trace.Value.HitWorld(out _)) continue;

                seen[(playerSkill.Player, enemy.Controller.Key())] = SkillUtils.Tick + (int)(seconds * 64);
            }
        }

        private static void ShowSeen()
        {
            foreach (var (pair, end) in seen)
            {
                var owner = PlayerManager.GetController(pair.Owner);
                var pawn = PlayerManager.GetController(pair.Target)?.PlayerPawn?.Value;
                if (SkillUtils.Tick >= end || owner == null || !owner.IsValid || pawn == null || !pawn.IsValid || pawn.Health <= 0)
                {
                    seen.TryRemove(pair, out _);
                    continue;
                }

                SkillUtils.ShowOnRadar(pawn, owner.Slot);
            }
        }

        private static void ChangeCamera(PlayerSkill playerInfo, bool forceToDefault = false)
        {
            var player = PlayerManager.GetController(playerInfo.Player);
            if (player == null || !player.IsValid) return;

            playerInfo.CameraActive = forceToDefault ? false : !playerInfo.CameraActive;
            playerInfo.FireReady = false;
            if (playerInfo.CameraProp == null && !forceToDefault)
            {
                if (playerInfo.NextCamera > SkillUtils.Tick) return;

                var newProp = CreateCameraProp(player);
                playerInfo.CameraProp = newProp?.Index ?? null;

                if (playerInfo.CameraProp == null)
                {
                    playerInfo.NoSpace = SkillUtils.Tick + (64 * 2);
                    return;
                }
                else
                    playerInfo.CameraView = CreateCameraView(newProp, player)?.Index ?? null;

                if (playerInfo.CameraView == null) return;
            }

            var pawn = player.PlayerPawn.Value;
            if (playerInfo.PlayerCameraRaw == 0)
                return;

            BlockWeapon(player, playerInfo.CameraActive);

            Server.NextWorldUpdate(() =>
            {
                if (pawn == null || !pawn.IsValid || pawn.CameraServices == null) return;

                if (pawn.LifeState == (byte)LifeState_t.LIFE_ALIVE)
                {
                    if (playerInfo.CameraActive && playerInfo.CameraProp != null)
                    {
                        if (pawn.AbsRotation != null)
                            playerInfo.LastPlayerAngle = new QAngle(pawn.V_angle.X, pawn.V_angle.Y, 0);

                        var cameraProp = Utilities.GetEntityFromIndex<CDynamicProp>((int)playerInfo.CameraProp);
                        if (cameraProp == null || !cameraProp.IsValid || cameraProp.AbsRotation == null) return;

                        if (playerInfo.LastCameraAngle == QAngle.Zero)
                            playerInfo.LastCameraAngle = new QAngle(cameraProp.AbsRotation.X, cameraProp.AbsRotation.Y, 0);

                        pawn.Look(playerInfo.LastCameraAngle);
                    }
                    else if (!forceToDefault)
                    {
                        playerInfo.LastCameraAngle = new QAngle(pawn.V_angle.X, pawn.V_angle.Y, 0);
                        pawn.Look(playerInfo.LastPlayerAngle);
                    }
                }

                if (playerInfo.CameraActive && playerInfo.CameraView != null)
                {
                    var cameraView = Utilities.GetEntityFromIndex<CCSCustomPlayerCamera>((int)playerInfo.CameraView);
                    if (cameraView == null || !cameraView.IsValid) return;

                    PlayerCamera.SetView(playerInfo.Player, pawn, cameraView.EntityHandle.Raw, true);
                    ShowCameraHud(player);

                    var eventTarget = PlayerManager.GetPlayerFromEvent(player);
                    if (eventTarget != null && eventTarget.IsValid)
                        SkillUtils.ApplyScreenColor(eventTarget, 0, 0, 255, 20, 100, 1020);

                    uint playerIndex = player.Key();

                    Timer? cameraTimer = null;
                    cameraTimer = SafeTimer.Add(2f, () =>
                    {
                        var target = PlayerManager.GetTickPlayers().FirstOrDefault(p => p.IsValid && p.Key() == playerIndex);
                        if (target == null || !target.IsValid || !target.IsAlive())
                        {
                            SafeTimer.Kill(cameraTimer);
                            return;
                        }

                        if (!playersInfo.TryGetValue(target.Key(), out var playerSkill) || playerSkill.CameraActive == false)
                        {
                            SafeTimer.Kill(cameraTimer);
                            return;
                        }

                        var eventTarget = PlayerManager.GetPlayerFromEvent(player);
                        if (eventTarget == null || !eventTarget.IsValid)
                        {
                            SafeTimer.Kill(cameraTimer);
                            return;
                        }

                        SkillUtils.ApplyScreenColor(eventTarget, 0, 0, 255, 20, 100, 1020);
                    }, TimerFlags.STOP_ON_MAPCHANGE | TimerFlags.REPEAT);
                }
                else
                {
                    PlayerCamera.SetView(playerInfo.Player, pawn, playerInfo.PlayerCameraRaw, false);
                    HideCameraHud(playerInfo.Player);
                }
            });
        }

        private static CDynamicProp? CreateCameraProp(CCSPlayerController player)
        {
            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn == null || !playerPawn.IsValid) return null;

            Vector? cameraVector = GetNewCameraPosition(player);
            if (cameraVector == null) return null;

            Vector diffVector = SkillUtils.GetForwardVector(playerPawn.V_angle) * 10;
            Vector finalPos = new(cameraVector.X + diffVector.X, cameraVector.Y + diffVector.Y, cameraVector.Z);

            if (!CheckCameraPosition(finalPos, player))
                return null;

            var camera = EntityManager.CreateTrackedPropOverride(player.Key());
            if (camera == null || !camera.IsValid) return null;

            camera.Collision.SolidType = SolidType_t.SOLID_VPHYSICS;
            camera.CBodyComponent!.SceneNode!.Owner!.Entity!.Flags = (uint)(camera.CBodyComponent!.SceneNode!.Owner!.Entity!.Flags & ~(1 << 2));
            camera.Entity!.Name = $"CypherCamera_{SkillUtils.Tick}_{player.Key()}";

            camera.SetModel(WorkshopEffects.ModelOr("camera", cameraPropModel));
            camera.Teleport(cameraVector, new QAngle(0, playerPawn.V_angle.Y + 180, 0));
            camera.DispatchSpawn();

            return camera;
        }

        private static CCSCustomPlayerCamera? CreateCameraView(CDynamicProp? cameraProp, CCSPlayerController player)
        {
            if (cameraProp == null || !cameraProp.IsValid || cameraProp.AbsRotation == null || cameraProp.AbsOrigin == null)
                return null;

            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid) return null;

            Vector diffVector = SkillUtils.GetForwardVector(cameraProp.AbsRotation) * 25;
            Vector finalPos = cameraProp.AbsOrigin + diffVector;
            var camRot = new QAngle(cameraProp.AbsRotation.X, cameraProp.AbsRotation.Y, cameraProp.AbsRotation.Z);

            return PlayerCamera.Create(player.Key(), pawn, CustomCameraMode_t.CUSTOM_CAMERA_MODE_CONTROLLED_POSITION, finalPos, camRot);
        }

        public static void OnTakeDamage(CBaseEntity damagedEntity, CTakeDamageInfo damageInfo)
        {
            if (SkillsInfo.GetValue<bool>(skillName, "disableOnFreezeTime") && SkillUtils.IsFreezeTime()) return;

            if (damagedEntity == null || damagedEntity.Entity == null || damageInfo == null || damageInfo.Attacker == null || damageInfo.Attacker.Value == null)
                return;

            if (string.IsNullOrEmpty(damagedEntity.Entity.Name)) return;
            if (!damagedEntity.Entity.Name.StartsWith("CypherCamera_")) return;

            var nameParams = damagedEntity.Entity.Name.Split('_')[2];
            _ = uint.TryParse(nameParams, out uint userIndex);
            if (userIndex == 0) return;

            var player = PlayerManager.GetController(userIndex);
            if (player == null) return;

            if (SkillUtils.IsFriendlyFireBlocked(damageInfo, player.PlayerPawn.Value))
            {
                damageInfo.Damage = 0;
                return;
            }

            if (playersInfo.TryGetValue(player.Key(), out var playerSkill))
            {
                ChangeCamera(playerSkill, true);
                KillCamera(playerSkill);
            }
        }

        private static void BlockWeapon(CCSPlayerController player, bool block, int delay = 0)
        {
            if (player == null || !player.IsValid) return;
            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid || pawn.WeaponServices == null) return;

            foreach (var weapon in pawn.WeaponServices.MyWeapons)
                if (weapon != null && weapon.IsValid && weapon.Value != null && weapon.Value.IsValid)
                {
                    weapon.Value.NextPrimaryAttackTick = block ? int.MaxValue : SkillUtils.Tick + delay;
                    weapon.Value.NextSecondaryAttackTick = block ? int.MaxValue : SkillUtils.Tick + delay;

                    NetStateFast.Changed(weapon.Value, "CBasePlayerWeapon", "m_nNextPrimaryAttackTick");
                    NetStateFast.Changed(weapon.Value, "CBasePlayerWeapon", "m_nNextSecondaryAttackTick");
                }
        }

        private static Vector? GetNewCameraPosition(CCSPlayerController player)
        {
            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn == null || !playerPawn.IsValid || playerPawn.AbsOrigin == null) return null;

            Vector eyePos = new(playerPawn.AbsOrigin.X, playerPawn.AbsOrigin.Y, playerPawn.AbsOrigin.Z + playerPawn.ViewOffset.Z);
            Vector endPos = eyePos + SkillUtils.GetForwardVector(playerPawn.V_angle) * 4096f;

            ulong mask = (ulong)(Contents.Solid | Contents.Window | Contents.PassBullets);
            var result = RayTrace.TraceShape(player, eyePos, endPos, mask);

            if (result.HasValue && result.Value.HitWorld(out _))
            {
                Vector3 hitPost = result.Value.EndPos;
                Vector3 normal = result.Value.Normal;

                float offset = 8;
                Vector finalPos = new(
                        hitPost.X + (normal.X * offset),
                        hitPost.Y + (normal.Y * offset),
                        hitPost.Z + (normal.Z * offset)
                    );

                return finalPos;
            }

            return null;
        }

        private static bool CheckCameraPosition(Vector cameraVector, CCSPlayerController player)
        {
            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn == null || !playerPawn.IsValid || playerPawn.AbsOrigin == null) return false;

            Vector endPos = cameraVector + SkillUtils.GetForwardVector(new QAngle(0, playerPawn.V_angle.Y + 180, 0)) * -5;
            cameraVector += SkillUtils.GetForwardVector(new QAngle(0, playerPawn.V_angle.Y + 180, 0)) * 5;

            ulong mask = (ulong)(Contents.Solid | Contents.Window | Contents.PassBullets);
            var result = RayTrace.TraceShape(player, cameraVector, endPos, mask);

            if (result.HasValue && result.Value.HitWorld(out _))
                return true;

            return false;
        }

        private static void UpdateHUD(PlayerSkill playerSkill)
        {
            if (playerSkill == null) return;

            var player = PlayerManager.GetController(playerSkill.Player);
            if (player == null || !player.IsValid) return;

            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo == null) return;

            float ticksLeft = playerSkill.NextCamera - SkillUtils.Tick;
            int secondsLeft = (int)Math.Ceiling(Math.Max(ticksLeft / 64.0f, 0));

            if (secondsLeft == 0 && playerSkill.Recharging)
            {
                playerSkill.Recharging = false;
                SkillSounds.Ready(player, skillName);
            }

            if (playerSkill.NoSpace >= SkillUtils.Tick)
                playerInfo.PrintHTML = $"<font color='#FF0000'>{player.GetTranslation("cypher_nospace")}</font>";
            else if (secondsLeft > 0 && playerSkill.CameraProp == null)
                playerInfo.PrintHTML = $"{player.GetTranslation("hud_info", $"<font color='#FF0000'>{secondsLeft}</font>")}";
            else
                playerInfo.PrintHTML = playerSkill.CameraActive ? player.GetTranslation("cypher_break_info") : null;
        }

        private static void ShowCameraHud(CCSPlayerController player)
        {
            PanoramaHud.ShowSkillHud(player, new SkillHud(PanoramaHud.CypherSkill,
                SkillsInfo.GetValue<bool>(skillName, "hudDisableOnScoreboard"),
                SkillsInfo.GetValue<bool>(skillName, "hudDisableInBuyMenu"),
                SkillsInfo.GetValue<bool>(skillName, "hudDisableOthers")));

            UpdateCameraHud(player);
            SkillUtils.SetPlayerHideHUD(player, skillName, SkillUtils.HideHudFlags.All, false);
            SkillUtils.SetMoneyHud(player, skillName, false);
        }

        private static void UpdateCameraHud(CCSPlayerController player)
        {
            var now = DateTime.Now;
            string formattedDate = now.ToString("yyyy-MM-dd");
            string formattedTime = now.ToString("HH:mm:ss");

            (string Name, string Value)[] texts =
            [
                ("cypher_hud_date", player.GetTranslationWithoutIlliterate("cypher_hud_date", [formattedDate])),
                ("cypher_hud_encryption", player.GetTranslationWithoutIlliterate("cypher_hud_encryption")),
                ("cypher_hud_rec", player.GetTranslationWithoutIlliterate("cypher_hud_rec")),
                ("cypher_hud_time", player.GetTranslationWithoutIlliterate("cypher_hud_time", [formattedTime])),
                ("cypher_hud_live", player.GetTranslationWithoutIlliterate("cypher_hud_live")),
                ("cypher_hud_camera_name", player.GetTranslationWithoutIlliterate("cypher_hud_camera_name", [player.PlayerName])),
                ("cypher_hud_system", player.GetTranslationWithoutIlliterate("cypher_hud_system")),
                ("cypher_hud_signal", player.GetTranslationWithoutIlliterate("cypher_hud_signal")),
                ("cypher_hud_zoom", player.GetTranslationWithoutIlliterate("cypher_hud_zoom")),
                ("cypher_hud_track", $"{player.GetTranslationWithoutIlliterate("cypher_hud_track")}\n{player.GetTranslationWithoutIlliterate("cypher_break_info")}"),
            ];

            PanoramaHud.UpdateSkillVars(player, PanoramaHud.CypherSkill, texts);
        }

        private static void HideCameraHud(uint playerKey)
        {
            var player = PlayerManager.GetController(playerKey);
            if (player == null || !player.IsValid) return;

            PanoramaHud.HideSkillHud(player, PanoramaHud.CypherSkill);
            SkillUtils.SetPlayerHideHUD(player, skillName, SkillUtils.HideHudFlags.All, true);
            SkillUtils.SetMoneyHud(player, skillName, true);
        }

        public class PlayerSkill
        {
            public required uint Player { get; set; }
            public uint? CameraProp { get; set; }
            public uint? CameraView { get; set; }
            public uint PlayerCameraRaw { get; set; }
            public bool CameraActive { get; set; }
            public bool FireReady { get; set; }
            public float NextCamera { get; set; }
            public bool Recharging { get; set; }
            public float NoSpace { get; set; }
            public required QAngle LastPlayerAngle { get; set; }
            public required QAngle LastCameraAngle { get; set; }
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = true, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Common, float cooldown = 15, float radarDuration = 2f, float soundVolume = .6f, bool hudDisableOnScoreboard = false, bool hudDisableInBuyMenu = false, bool hudDisableOthers = true) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float RadarDuration { get; set; } = radarDuration;
            public float SoundVolume { get; set; } = soundVolume;
            public float Cooldown { get; set; } = cooldown;
            public bool HudDisableOnScoreboard { get; set; } = hudDisableOnScoreboard;
            public bool HudDisableInBuyMenu { get; set; } = hudDisableInBuyMenu;
            public bool HudDisableOthers { get; set; } = hudDisableOthers;
        }
    }
}
