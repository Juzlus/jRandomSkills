using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;
using System.Collections.Concurrent;

namespace src.player.skills
{
    public class Bowlegs : ISkill
    {
        private const Skills skillName = Skills.Bowlegs;
        private const float DuckSpeedScale = .34f;
        private const float WalkSpeedScale = .52f;
        private const float TickInterval = 1f / 64f;

        private static float accelerate = 5.5f;
        private static float friction = 5.2f;
        private static float stopSpeed = 80f;
        private static float airAccelerate = 12f;
        private static float airWishSpeed = 30f;

        private static readonly ConcurrentDictionary<uint, uint> ownerToTarget = [];
        private static readonly ConcurrentDictionary<uint, byte> targets = [];
        private static readonly Dictionary<uint, (int Tick, float X, float Y, float Limit)> expected = [];

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void NewRound()
        {
            accelerate = SkillUtils.CvarValue("sv_accelerate", 5.5f);
            friction = SkillUtils.CvarValue("sv_friction", 5.2f);
            stopSpeed = SkillUtils.CvarValue("sv_stopspeed", 80f);
            airAccelerate = SkillUtils.CvarValue("sv_airaccelerate", 12f);
            airWishSpeed = SkillUtils.CvarValue("sv_air_max_wishspeed", 30f);

            ownerToTarget.Clear();
            targets.Clear();
            expected.Clear();

            foreach (var player in PlayerManager.GetTickPlayers())
                SkillUtils.CloseMenu(player);
        }

        public static void PlayerDisconnect(uint playerIndex)
        {
            if (ownerToTarget.TryRemove(playerIndex, out uint target))
                ReleaseTarget(target);

            foreach (var kvp in ownerToTarget)
                if (kvp.Value == playerIndex)
                    ownerToTarget.TryRemove(kvp.Key, out _);

            targets.TryRemove(playerIndex, out _);
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo == null) return;
            playerInfo.SkillUsed = false;

            var playerEvent = PlayerManager.GetPlayerFromEvent(player);
            if (playerEvent == null || !playerEvent.IsValid) return;

            var enemies = SkillUtils.GetSelectableEnemies(player, true);
            if (enemies.Length > 0)
            {
                ConcurrentBag<(string, string)> menuItems = new(enemies.Select(e => (e.PlayerName, e.Key().ToString())));
                SkillUtils.CreateMenu(player, menuItems);
            }
            else
                playerEvent.PrintToChat($" {ChatColors.Red}{playerEvent.GetTranslation("selectplayerskill_incorrect_enemy_index")}");
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            if (player == null || !player.IsValid) return;

            if (ownerToTarget.TryRemove(player.Key(), out uint targetIndex))
            {
                ReleaseTarget(targetIndex);

                var target = PlayerManager.GetPlayerFromEvent(PlayerManager.GetController(targetIndex));
                if (target != null && target.IsValid && target.PawnIsAlive)
                    target.PrintToChat($" {ChatColors.Green}{target.GetTranslation("bowlegs_disable_info")}");
            }

            SkillUtils.CloseMenu(player);
        }

        private static void ReleaseTarget(uint targetIndex)
        {
            foreach (var kvp in ownerToTarget)
                if (kvp.Value == targetIndex)
                    return;

            targets.TryRemove(targetIndex, out _);
        }

        public static void PlayerDeath(EventPlayerDeath @event)
        {
            var victim = PlayerManager.GetPlayerEvent(@event.Userid);
            if (victim == null || !victim.IsValid) return;

            targets.TryRemove(victim.Key(), out _);
        }

        public static void TypeSkill(CCSPlayerController player, string[] commands)
        {
            if (player == null || !player.IsValid || !player.IsAlive()) return;

            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo?.Skill != skillName) return;

            var playerEvent = PlayerManager.GetPlayerFromEvent(player);
            if (playerEvent == null || !playerEvent.IsValid) return;

            if (playerInfo.SkillUsed)
            {
                playerEvent.PrintToChat($" {ChatColors.Red}{playerEvent.GetTranslation("areareaper_used_info")}");
                return;
            }

            if (commands.Length == 0 || !uint.TryParse(commands[0], out uint enemyIndex))
            {
                playerEvent.PrintToChat($" {ChatColors.Red}{playerEvent.GetTranslation("selectplayerskill_incorrect_enemy_index")}");
                return;
            }

            var enemy = PlayerManager.GetController(enemyIndex);
            if (enemy == null || !enemy.IsValid || enemy.Team == player.Team)
            {
                playerEvent.PrintToChat($" {ChatColors.Red}{playerEvent.GetTranslation("selectplayerskill_incorrect_enemy_index")}");
                return;
            }

            ownerToTarget[player.Key()] = enemy.Key();
            targets[enemy.Key()] = 0;
            playerInfo.SkillUsed = true;
            SkillUtils.CloseMenu(player);

            playerEvent.PrintToChat($" {ChatColors.Green}{playerEvent.GetTranslation("bowlegs_player_info", enemy.PlayerName)}");

            var enemyEvent = PlayerManager.GetPlayerFromEvent(enemy);
            if (enemyEvent != null && enemyEvent.IsValid)
                enemyEvent.PrintToChat($" {ChatColors.Red}{enemyEvent.GetTranslation("bowlegs_enemy_info")}");
        }

        public static void OnTick()
        {
            if (SkillUtils.Tick % 32 == 0)
                RefreshMenus();

            if (targets.IsEmpty) return;

            foreach (var targetKey in targets.Keys)
            {
                var target = PlayerManager.GetController(targetKey);
                if (target == null || !target.IsValid) continue;

                var pawn = target.PlayerPawn?.Value;
                if (pawn == null || !pawn.IsValid || pawn.LifeState != (byte)LifeState_t.LIFE_ALIVE) continue;
                if (pawn.MoveType != MoveType_t.MOVETYPE_WALK) continue;
                var velocity = pawn.AbsVelocity;
                if (velocity == null) continue;

                bool onGround = ((PlayerFlags)pawn.Flags).HasFlag(PlayerFlags.FL_ONGROUND);
                float vx = velocity.X, vy = velocity.Y;

                if (!onGround && expected.TryGetValue(targetKey, out var last) && last.Tick == SkillUtils.Tick - 1
                    && IsInputError(vx - last.X, vy - last.Y, last.Limit))
                {
                    velocity.X = vx = last.X;
                    velocity.Y = vy = last.Y;
                }

                var buttons = (PlayerManager.GetPlayerFromEvent(target) ?? target).Buttons;
                float forward = (buttons.HasFlag(PlayerButtons.Forward) ? 1f : 0f) - (buttons.HasFlag(PlayerButtons.Back) ? 1f : 0f);
                float right = (buttons.HasFlag(PlayerButtons.Moveright) ? 1f : 0f) - (buttons.HasFlag(PlayerButtons.Moveleft) ? 1f : 0f);
                if (forward == 0f && right == 0f) continue;

                float yaw = pawn.EyeAngles.Y * MathF.PI / 180f;
                float cos = MathF.Cos(yaw), sin = MathF.Sin(yaw);
                float wishX = cos * forward + sin * right;
                float wishY = sin * forward - cos * right;
                float length = MathF.Sqrt(wishX * wishX + wishY * wishY);
                if (length < .001f) continue;

                float speed = MaxSpeed(pawn) * Math.Max(pawn.VelocityModifier, .1f);
                if (buttons.HasFlag(PlayerButtons.Duck)) speed *= DuckSpeedScale;
                else if (buttons.HasFlag(PlayerButtons.Speed)) speed *= WalkSpeedScale;

                float forwardX = wishX / length, forwardY = wishY / length;

                if (!onGround)
                {
                    float airPush = airAccelerate * speed * TickInterval * (pawn.MovementServices?.As<CCSPlayer_MovementServices>().SurfaceFriction ?? 1f);
                    float along = vx * forwardX + vy * forwardY;
                    float shift = AirShift(along, airPush, airWishSpeed);
                    float result = shift + Math.Clamp(airWishSpeed - along - shift, 0f, airPush);
                    velocity.X = vx + forwardX * shift;
                    velocity.Y = vy + forwardY * shift;
                    expected[targetKey] = (SkillUtils.Tick, vx + forwardX * result, vy + forwardY * result, airAccelerate * MaxSpeed(pawn) * TickInterval * 2f + 1f);
                    continue;
                }

                float current = MathF.Sqrt(vx * vx + vy * vy);
                if (current > .1f)
                {
                    float slowed = Math.Max(current - Math.Max(current, stopSpeed) * friction * TickInterval, 0f);
                    vx *= slowed / current;
                    vy *= slowed / current;
                }

                float push = accelerate * speed * TickInterval;
                float add = speed - (vx * -forwardX + vy * -forwardY);
                if (add > 0f)
                {
                    float gain = Math.Min(push, add);
                    vx -= forwardX * gain;
                    vy -= forwardY * gain;
                }

                float ux = vx - forwardX * push, uy = vy - forwardY * push;
                float u = MathF.Sqrt(ux * ux + uy * uy);
                if (u < .1f)
                {
                    velocity.X = ux;
                    velocity.Y = uy;
                    continue;
                }

                float frictionDrop = friction * TickInterval;
                float set = u / (1f - frictionDrop) >= stopSpeed ? u / (1f - frictionDrop) : u + stopSpeed * frictionDrop;
                velocity.X = ux / u * set;
                velocity.Y = uy / u * set;
                expected[targetKey] = (SkillUtils.Tick, vx, vy, (push + set - u) * 2f + 1f);
            }
        }

        public static float AirShift(float along, float push, float maxWishSpeed)
        {
            float wanted = along - Math.Clamp(maxWishSpeed + along, 0f, push);
            return (wanted <= maxWishSpeed ? wanted - push : wanted) - along;
        }

        public static bool IsInputError(float x, float y, float limit) => x * x + y * y <= limit * limit;

        private static float MaxSpeed(CCSPlayerPawn pawn)
        {
            float speed = pawn.MovementServices?.Maxspeed ?? 0f;
            return speed > 1f ? speed : 250f;
        }

        private static void RefreshMenus()
        {
            foreach (var player in PlayerManager.GetTickPlayers())
            {
                var playerInfo = PlayerManager.GetPlayer(player);
                if (playerInfo == null || playerInfo.Skill != skillName) continue;
                if (!SkillUtils.HasMenu(player)) continue;

                var enemies = SkillUtils.GetSelectableEnemies(player, true);
                ConcurrentBag<(string, string)> menuItems = new(enemies.Select(e => (e.PlayerName, e.Key().ToString())));
                SkillUtils.UpdateMenu(player, menuItems);
            }
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = 2, Rarity rarity = Rarity.Rare) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
        }
    }
}
