using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;
using static src.jRandomSkills;

namespace src.player.skills
{
    public class PawelJumper : ISkill
    {
        private const Skills skillName = Skills.PawelJumper;
        private const string jumpSound = "Default.WalkJump";
        private static readonly List<CCSPlayerController> holderBuffer = [];
        private static readonly int?[] J = new int?[64];
        private static readonly PlayerButtons[] LB = new PlayerButtons[64];

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"), false);
        }

        public static void OnTick()
        {
            PlayerManager.FillSkillHolders(skillName, holderBuffer);
            if (holderBuffer.Count == 0) return;

            foreach (var playerEvent in holderBuffer)
            {
                var player = PlayerManager.GetPlayerFromEvent(playerEvent) ?? playerEvent;
                if (player == null || !player.IsValid) continue;

                GiveAdditionalJump(player, playerEvent);
            }
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            var playerPawn = player.PlayerPawn.Value;
            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerPawn == null || playerInfo == null) return;

            var skillConfig = SkillsInfo.LoadedConfig.FirstOrDefault(s => s.Name == skillName.ToString());
            if (skillConfig == null) return;

            float extraJumps = (float)Instance.Random.Next(SkillsInfo.GetValue<int>(skillName, "extraJumpsMin"), SkillsInfo.GetValue<int>(skillName, "extraJumpsMax") + 1);
            playerInfo.SkillChance = extraJumps;
            SkillUtils.PrintToChat(player, $"{ChatColors.DarkRed}{player.GetSkillName(skillName)}{ChatColors.Lime}: {player.GetSkillDescription(skillName, extraJumps)}",
                border: !PlayerManager.GetTickPlayers().Any(p => p.Team == player.Team && p != player) ? "tb" : "t");
        }

        private static void GiveAdditionalJump(CCSPlayerController player, CCSPlayerController playerEvent)
        {
            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn == null || !playerPawn.IsValid) return;

            var playerEventPawn = playerEvent.PlayerPawn.Value;
            if (playerEventPawn == null || !playerEventPawn.IsValid) return;

            var flags = (PlayerFlags)playerEventPawn.Flags;
            var buttons = player.Buttons;

            bool isJumpDown = (playerPawn.MovementServices?.Buttons?.ButtonStates[0] & (ulong)PlayerButtons.Jump) != 0 || (buttons & PlayerButtons.Jump) != 0;
            bool wasJumpDown = (LB[player.Slot] & PlayerButtons.Jump) != 0;

            bool jumpPressed = (isJumpDown && !wasJumpDown)
                || (playerPawn.MovementServices?.QueuedButtonChangeMask & (ulong)PlayerButtons.Jump) != 0;

            var playerInfo = PlayerManager.GetPlayer(playerEvent);
            if (playerInfo == null) return;

            bool isOnGround = (flags & PlayerFlags.FL_ONGROUND) != 0;

            if (isOnGround)
                J[player.Slot] = 0;
            else if (jumpPressed && J[player.Slot] < playerInfo.SkillChance + 1)
            {
                J[player.Slot]++;
                playerEventPawn.AbsVelocity.Z = 300;

                if (J[player.Slot] > 1)
                {
                    WorkshopEffects.Burst("dash_ring", playerEventPawn.AbsOrigin);
                    SkillSounds.Emit(playerEventPawn, WorkshopEffects.SoundOr("air_jump", jumpSound), SkillsInfo.GetValue<float>(skillName, "soundVolume"));
                }
            }

            LB[player.Slot] = buttons;
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Common, int extraJumpsMin = 2, int extraJumpsMax = 5, float soundVolume = .6f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float SoundVolume { get; set; } = soundVolume;
            public int ExtraJumpsMin { get; set; } = extraJumpsMin;
            public int ExtraJumpsMax { get; set; } = extraJumpsMax;
        }
    }
}