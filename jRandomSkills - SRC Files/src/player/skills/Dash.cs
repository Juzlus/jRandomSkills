using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;
using System.Collections.Concurrent;

namespace src.player.skills
{
    public class Dash : ISkill
    {
        private const Skills skillName = Skills.Dash;
        private static readonly ConcurrentDictionary<uint, PlayerSkillInfo> SkillPlayerInfo = [];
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
            }
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            SkillPlayerInfo.TryAdd(player.Key(), new PlayerSkillInfo
            {
                Username = player.PlayerName,
                CanUse = true,
                Cooldown = DateTime.MinValue,
                Jumps = 0,
                WasOnGround = true,
                JumpReleasedTicks = 10
            });
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            SkillPlayerInfo.TryRemove(player.Key(), out _);
            SkillUtils.ResetPrintHTML(player);
        }

        public static void OnTick()
        {
            if (SkillPlayerInfo.IsEmpty) return;

            foreach (var player in PlayerManager.GetTickPlayers())
            {
                if (player == null || !player.IsValid) continue;

                var eventPlayer = PlayerManager.GetPlayerEvent(player);
                var playerInfo = PlayerManager.GetPlayer(eventPlayer);

                if (playerInfo?.Skill == skillName)
                    if (SkillPlayerInfo.TryGetValue(eventPlayer!.Key(), out var skillInfo))
                    {
                        if (SkillUtils.IsHudFrame()) skillInfo.UpdateHud(player, skillName);
                        HandleDash(player, skillInfo);
                    }
            }
        }

        private static void HandleDash(CCSPlayerController player, PlayerSkillInfo skillInfo)
        {
            var eventPlayer = PlayerManager.GetPlayerEvent(player);
            var eventPlayerPawn = eventPlayer?.PlayerPawn?.Value;
            if (eventPlayerPawn == null || !eventPlayerPawn.IsValid) return;

            var playerPawn = player.PlayerPawn?.Value;
            if (playerPawn == null || !playerPawn.IsValid) return;

            var buttons = player.Buttons;

            bool jumpPressed = (buttons & PlayerButtons.Jump) != 0
                || (playerPawn.MovementServices?.QueuedButtonChangeMask & (ulong)PlayerButtons.Jump) != 0;

            bool isOnGround =
                eventPlayerPawn.GroundEntity != null
                && eventPlayerPawn.GroundEntity.IsValid;

            if (skillInfo.WasOnGround && !isOnGround && jumpPressed)
                skillInfo.Jumps = 0;
            else if (isOnGround)
                skillInfo.Jumps = 0;
            else if (!isOnGround && jumpPressed && skillInfo.Jumps < 1)
            {
                if (skillInfo.JumpReleasedTicks >= 3 && skillInfo.CanUse)
                {
                    skillInfo.Jumps++;
                    skillInfo.CanUse = false;
                    skillInfo.Cooldown = DateTime.Now;

                    float moveX = 0;
                    float moveY = 0;

                    PlayerButtons playerButtons = player.Buttons;
                    if (SkillsInfo.GetValue<bool>(skillName, "anyDirection"))
                    {
                        if (playerButtons.HasFlag(PlayerButtons.Forward))
                            moveY += 1;
                        if (playerButtons.HasFlag(PlayerButtons.Back))
                            moveY -= 1;
                        if (playerButtons.HasFlag(PlayerButtons.Moveleft))
                            moveX += 1;
                        if (playerButtons.HasFlag(PlayerButtons.Moveright))
                            moveX -= 1;

                        if (moveX == 0 && moveY == 0)
                            moveY = 1;
                    }
                    else
                        moveY = 1;

                    float moveAngle = MathF.Atan2(moveX, moveY) * (180f / MathF.PI);
                    QAngle dashAngles = new(0, eventPlayerPawn.EyeAngles.Y + moveAngle, 0);

                    Vector newVelocity = SkillUtils.GetForwardVector(dashAngles) * SkillsInfo.GetValue<float>(skillName, "pushVelocity");
                    newVelocity.Z = eventPlayerPawn.AbsVelocity.Z + SkillsInfo.GetValue<float>(skillName, "jumpVelocity");

                    eventPlayerPawn.AbsVelocity.X = newVelocity.X;
                    eventPlayerPawn.AbsVelocity.Y = newVelocity.Y;
                    eventPlayerPawn.AbsVelocity.Z = newVelocity.Z;

                    SkillSounds.Emit(eventPlayerPawn, WorkshopEffects.SoundOr("dash", "Default.WalkJump"), SkillsInfo.GetValue<float>(skillName, "soundVolume"));
                    WorkshopEffects.Trail("dash", eventPlayerPawn, eventPlayer!.Key());
                }
            }

            skillInfo.WasOnGround = isOnGround;

            if (!jumpPressed)
                skillInfo.JumpReleasedTicks++;
            else
                skillInfo.JumpReleasedTicks = 0;
        }

        public class PlayerSkillInfo : SkillCooldown
        {
            public string? Username { get; set; }
            public int Jumps { get; set; }
            public bool WasOnGround { get; set; }
            public int JumpReleasedTicks { get; set; }
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Uncommon, float jumpVelocity = 150f, float pushVelocity = 600f, bool anyDirection = true, float cooldown = 2f, float soundVolume = .6f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float SoundVolume { get; set; } = soundVolume;
            public float JumpVelocity { get; set; } = jumpVelocity;
            public float PushVelocity { get; set; } = pushVelocity;
            public bool AnyDirection { get; set; } = anyDirection;
            public float Cooldown { get; set; } = cooldown;
        }
    }
}