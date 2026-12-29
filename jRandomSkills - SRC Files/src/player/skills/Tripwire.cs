using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;
using System.Collections.Concurrent;
using System.Drawing;
using Vector = CounterStrikeSharp.API.Modules.Utils.Vector;

namespace src.player.skills
{
    public class Tripwire : ISkill
    {
        private const Skills skillName = Skills.Tripwire;
        private const string triggerSound = "Weapon_Taser.ChargeReady";

        private static readonly ConcurrentDictionary<uint, WireInfo> wires = [];
        private static readonly ConcurrentDictionary<uint, PlayerSkillInfo> SkillPlayerInfo = [];
        private static readonly ConcurrentDictionary<(uint Owner, uint Target), (int Slot, int ExpiryTick)> revealed = [];
        private static readonly ConcurrentDictionary<uint, int> slowed = [];
        private static readonly object setLock = new();

        private static readonly Color terroristWire = Color.FromArgb(255, 255, 64, 64);
        private static readonly Color counterTerroristWire = Color.FromArgb(255, 64, 128, 255);

        private const double attemptCooldown = .5;
        private const float slowSpeed = .5f;

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void NewRound()
        {
            lock (setLock)
            {
                foreach (var wire in wires.Values)
                    DestroyWire(wire.BeamIndex);

                wires.Clear();
                SkillPlayerInfo.Clear();
                revealed.Clear();
                slowed.Clear();
            }
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            if (player == null || !player.IsValid) return;

            SkillPlayerInfo[player.Key()] = new PlayerSkillInfo
            {
                CanUse = true,
                Cooldown = DateTime.MinValue,
            };
        }

        public static void PlayerDisconnect(uint playerIndex)
        {
            RemovePlayerWires(playerIndex);

            foreach (var key in revealed.Keys)
                if (key.Owner == playerIndex || key.Target == playerIndex)
                    revealed.TryRemove(key, out _);

            slowed.TryRemove(playerIndex, out _);
            SkillPlayerInfo.TryRemove(playerIndex, out _);
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            if (player == null) return;
            ClearOwner(player.Key());
            SkillUtils.ResetPrintHTML(player);
        }

        public static void PlayerDeath(EventPlayerDeath @event)
        {
            var player = @event.Userid;
            if (player == null || !player.IsValid) return;

            ClearOwner(player.Key());
            SkillUtils.ResetPrintHTML(player);
        }

        private static void ClearOwner(uint ownerIndex)
        {
            RemovePlayerWires(ownerIndex);

            foreach (var key in revealed.Keys)
                if (key.Owner == ownerIndex)
                    revealed.TryRemove(key, out _);
        }

        private static void RemovePlayerWires(uint ownerIndex)
        {
            foreach (var kvp in wires)
            {
                if (kvp.Value.OwnerIndex != ownerIndex) continue;

                DestroyWire(kvp.Key);
                wires.TryRemove(kvp.Key, out _);
            }

            SkillPlayerInfo.TryRemove(ownerIndex, out _);
        }

        private static void DestroyWire(uint beamIndex)
        {
            EntityManager.DestroyBeam(beamIndex);
        }

        public static void UseSkill(CCSPlayerController player)
        {
            if (player == null || !player.IsValid || !player.IsAlive()) return;

            var playerEvent = PlayerManager.GetPlayerFromEvent(player);
            if (playerEvent == null || !playerEvent.IsValid) return;

            if (!SkillPlayerInfo.TryGetValue(player.Key(), out var skillInfo) || !skillInfo.CanUse) return;

            if ((DateTime.Now - skillInfo.LastAttempt).TotalSeconds < attemptCooldown) return;
            skillInfo.LastAttempt = DateTime.Now;

            if (!TryPlaceWire(player))
            {
                playerEvent.PrintToChat($" {ChatColors.Red}" + playerEvent.GetTranslation("tripwire_no_wall_info"));
                return;
            }

            skillInfo.CanUse = false;
            skillInfo.Cooldown = DateTime.Now;

            playerEvent.PrintToChat($" {ChatColors.Green}" + playerEvent.GetTranslation("tripwire_placed_info"));
        }

        private static void UpdateHUD(CCSPlayerController player, PlayerSkillInfo skillInfo)
        {
            float time = (int)Math.Ceiling((skillInfo.Cooldown.AddSeconds(SkillsInfo.GetValue<float>(skillName, "cooldown")) - DateTime.Now).TotalSeconds);
            float cooldown = Math.Max(time, 0);

            if (cooldown == 0 && !skillInfo.CanUse)
            {
                skillInfo.CanUse = true;
                SkillSounds.Ready(player, skillName);
            }

            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo == null) return;

            if (cooldown == 0)
                playerInfo.PrintHTML = null;
            else
                playerInfo.PrintHTML = $"{player.GetTranslation("hud_info", $"<font color='#FF0000'>{cooldown}</font>")}";
        }

        private static bool TryPlaceWire(CCSPlayerController player)
        {
            var pawn = player.PlayerPawn?.Value;
            if (pawn == null || !pawn.IsValid || pawn.AbsOrigin == null) return false;
            if (!RayTrace.IsAvailable) return false;

            float height = SkillsInfo.GetValue<float>(skillName, "wireHeight");
            float maxDistance = SkillsInfo.GetValue<float>(skillName, "maxWallDistance");

            Vector origin = new(pawn.AbsOrigin.X, pawn.AbsOrigin.Y, pawn.AbsOrigin.Z + height);
            float yaw = pawn.EyeAngles.Y;

            Vector rightDir = SkillUtils.GetForwardVector(new QAngle(0, yaw - 90, 0));
            Vector leftDir = SkillUtils.GetForwardVector(new QAngle(0, yaw + 90, 0));

            ulong wallMask = (ulong)Masks.SolidBrushOnly;

            var rightHit = RayTrace.TraceShape(player, origin, origin + rightDir * maxDistance, wallMask, 0);
            var leftHit = RayTrace.TraceShape(player, origin, origin + leftDir * maxDistance, wallMask, 0);

            if (rightHit == null || leftHit == null) return false;
            if (!rightHit.Value.DidHit || !leftHit.Value.DidHit) return false;
            if (rightHit.Value.HitPlayer(out _) || leftHit.Value.HitPlayer(out _)) return false;

            Vector start = new(rightHit.Value.EndPos.X, rightHit.Value.EndPos.Y, rightHit.Value.EndPos.Z);
            Vector end = new(leftHit.Value.EndPos.X, leftHit.Value.EndPos.Y, leftHit.Value.EndPos.Z);

            if (EntityManager.OverBudget()) return false;

            Color wireColor = player.Team == CsTeam.Terrorist ? terroristWire : counterTerroristWire;

            var beam = EntityManager.CreateTrackedBeam(player.Key(), start, end, wireColor);
            if (beam == null || !beam.IsValid) return false;

            beam.Width = SkillsInfo.GetValue<float>(skillName, "wireWidth");

            wires[beam.Index] = new WireInfo
            {
                OwnerIndex = player.Key(),
                BeamIndex = beam.Index,
                Start = start,
                End = end,
            };

            return true;
        }

        public static void OnTick()
        {
            if (!SkillPlayerInfo.IsEmpty && SkillUtils.Tick % 8 == 0)
            {
                foreach (var player in PlayerManager.GetTickPlayers())
                {
                    if (player == null || !player.IsValid) continue;
                    if (!SkillPlayerInfo.TryGetValue(player.Key(), out var skillInfo)) continue;

                    if (PlayerManager.GetPlayer(player)?.Skill == skillName)
                        UpdateHUD(player, skillInfo);
                }
            }

            if (revealed.IsEmpty && wires.IsEmpty && slowed.IsEmpty) return;

            int tick = SkillUtils.Tick;
            SlowDown(tick);

            foreach (var kvp in revealed)
            {
                if (kvp.Value.ExpiryTick <= tick)
                {
                    revealed.TryRemove(kvp.Key, out _);
                    continue;
                }

                RevealOnRadar(kvp.Key.Target, kvp.Value.Slot);
            }

            if (wires.IsEmpty || tick % 4 != 0) return;

            float radius = SkillsInfo.GetValue<float>(skillName, "triggerRadius");
            int revealTicks = (int)(SkillsInfo.GetValue<float>(skillName, "radarDuration") * 64);
            int slowTicks = (int)(SkillsInfo.GetValue<float>(skillName, "slowSeconds") * 64);
            float bodyHeight = SkillsInfo.GetValue<float>(skillName, "wireHeight");

            foreach (var wire in wires.Values)
            {
                var owner = PlayerManager.GetController(wire.OwnerIndex);
                if (owner == null || !owner.IsValid) continue;

                foreach (var enemy in PlayerManager.GetTickPlayers())
                {
                    if (enemy == null || !enemy.IsValid || enemy.Team == owner.Team) continue;

                    var enemyEvent = PlayerManager.GetPlayerEvent(enemy);
                    if (enemyEvent == null || !enemyEvent.IsValid) continue;

                    var enemyPawn = enemyEvent.PlayerPawn?.Value;
                    if (enemyPawn == null || !enemyPawn.IsValid || enemyPawn.Health <= 0 || enemyPawn.AbsOrigin == null) continue;

                    var key = (wire.OwnerIndex, enemyEvent.Key());
                    if (revealed.ContainsKey(key)) continue;

                    Vector body = new(enemyPawn.AbsOrigin.X, enemyPawn.AbsOrigin.Y, enemyPawn.AbsOrigin.Z + bodyHeight);
                    if (DistanceToSegment(body, wire.Start, wire.End) > radius) continue;

                    revealed[key] = (owner.Slot, tick + revealTicks);
                    if (!Heavyweight.Resists(enemyEvent)) slowed[enemyEvent.Key()] = tick + slowTicks;

                    var ownerEvent = PlayerManager.GetPlayerFromEvent(owner);
                    if (ownerEvent != null && ownerEvent.IsValid)
                    {
                        SkillUtils.EmitSoundToPlayer(ownerEvent, WorkshopEffects.SoundOr("tripwire", triggerSound), SkillsInfo.GetValue<float>(skillName, "soundVolume"));
                        ownerEvent.PrintToChat($" {ChatColors.Red}" + ownerEvent.GetTranslation("tripwire_triggered_info", enemyEvent.PlayerName));
                    }
                }
            }
        }

        private static void RevealOnRadar(uint targetIndex, int ownerSlot)
        {
            var target = PlayerManager.GetController(targetIndex);
            if (target == null || !target.IsValid) return;

            var targetPawn = target.PlayerPawn?.Value;
            if (targetPawn == null || !targetPawn.IsValid || targetPawn.Health <= 0) return;

            SkillUtils.ShowOnRadar(targetPawn, ownerSlot);
        }

        private static void SlowDown(int tick)
        {
            foreach (var (key, end) in slowed)
            {
                var pawn = PlayerManager.GetController(key)?.PlayerPawn?.Value;
                if (tick >= end || pawn == null || !pawn.IsValid)
                {
                    slowed.TryRemove(key, out _);
                    continue;
                }

                if (pawn.VelocityModifier > slowSpeed) pawn.VelocityModifier = slowSpeed;
            }
        }

        private static float DistanceToSegment(Vector point, Vector start, Vector end)
        {
            Vector line = new(end.X - start.X, end.Y - start.Y, end.Z - start.Z);
            float lengthSquared = line.X * line.X + line.Y * line.Y + line.Z * line.Z;
            if (lengthSquared <= .0001f) return (float)SkillUtils.GetDistance(point, start);

            Vector toPoint = new(point.X - start.X, point.Y - start.Y, point.Z - start.Z);
            float t = (toPoint.X * line.X + toPoint.Y * line.Y + toPoint.Z * line.Z) / lengthSquared;
            t = Math.Clamp(t, 0f, 1f);

            Vector closest = new(start.X + line.X * t, start.Y + line.Y * t, start.Z + line.Z * t);
            return (float)SkillUtils.GetDistance(point, closest);
        }

        private class WireInfo
        {
            public required uint OwnerIndex { get; set; }
            public required uint BeamIndex { get; set; }
            public required Vector Start { get; set; }
            public required Vector End { get; set; }
        }

        public class PlayerSkillInfo
        {
            public bool CanUse { get; set; }
            public DateTime Cooldown { get; set; }
            public DateTime LastAttempt { get; set; }
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Rare, float radarDuration = 5f, float slowSeconds = 1f, float triggerRadius = 24f, float wireHeight = 30f, float wireWidth = 0.7f, float maxWallDistance = 400f, float cooldown = 20f, float soundVolume = .5f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float SoundVolume { get; set; } = soundVolume;
            public float RadarDuration { get; set; } = radarDuration;
            public float SlowSeconds { get; set; } = slowSeconds;
            public float TriggerRadius { get; set; } = triggerRadius;
            public float WireHeight { get; set; } = wireHeight;
            public float WireWidth { get; set; } = wireWidth;
            public float MaxWallDistance { get; set; } = maxWallDistance;
            public float Cooldown { get; set; } = cooldown;
        }
    }
}
