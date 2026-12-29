using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;
using System.Collections.Concurrent;
using System.Drawing;
using static src.jRandomSkills;

namespace src.player.skills
{
    public class GodMode : ISkill
    {
        private const Skills skillName = Skills.GodMode;
        private static readonly ConcurrentDictionary<uint, PlayerSkillInfo> SkillPlayerInfo = [];
        private static readonly object setLock = new();
        private const string aura = "aura_godmode";

        public static bool HaveHodMode(uint playerIndex) => SkillPlayerInfo.TryGetValue(playerIndex, out var skillInfo) && skillInfo.HaveGodMode;

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void NewRound()
        {
            lock (setLock)
                SkillPlayerInfo.Clear();
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            SkillPlayerInfo.TryAdd(player.Key(), new PlayerSkillInfo
            {
                SteamID = player.Key(),
                CanUse = true,
                HaveGodMode = false,
                Cooldown = DateTime.MinValue,
            });

            if (SkillPlayerInfo.TryGetValue(player.Key(), out var skillInfo))
            {
                skillInfo.ReadyHudShown = false;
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
                        UpdateHUD(player, skillInfo);
            }
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            SkillPlayerInfo.TryRemove(player.Key(), out var skillInfo);
            SkillUtils.ResetPrintHTML(player);

            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn != null && playerPawn.IsValid)
            {
                playerPawn.TakesDamage = true;
                RestoreRender(playerPawn, skillInfo?.OriginalRender);
                PlayerAura.Set(player, aura, false);
            }
        }

        private static void SetGodModeRender(CCSPlayerPawn pawn, PlayerSkillInfo skillInfo)
        {
            if (pawn == null || !pawn.IsValid) return;

            var current = pawn.Render;
            skillInfo.OriginalRender ??= current;

            pawn.Render = Color.FromArgb(current.A, 255, 255, 0);
            SkillUtils.NetworkChanged(pawn, "CBaseModelEntity", "m_clrRender");
        }

        private static void RestoreRender(CCSPlayerPawn? pawn, Color? originalRender)
        {
            if (pawn == null || !pawn.IsValid || originalRender == null) return;

            pawn.Render = originalRender.Value;
            SkillUtils.NetworkChanged(pawn, "CBaseModelEntity", "m_clrRender");
        }

        private static void UpdateHUD(CCSPlayerController player, PlayerSkillInfo skillInfo)
        {
            float cooldown = 0;
            if (skillInfo != null)
            {
                float time = (int)Math.Ceiling((skillInfo.Cooldown.AddSeconds(SkillsInfo.GetValue<float>(skillName, "cooldown")) - DateTime.Now).TotalSeconds);
                cooldown = Math.Max(time, 0);

                if (cooldown == 0 && skillInfo?.CanUse == false)
                {
                    skillInfo.CanUse = true;
                    SkillSounds.Ready(player, skillName);
                }
            }

            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo == null) return;

            if (cooldown == 0)
            {
                if (skillInfo == null || skillInfo.ReadyHudShown) return;
                skillInfo.ReadyHudShown = true;
                SkillUtils.SetSkillHud(player, "godmode_hud", SkillsInfo.GetValue<float>(skillName, "duration"));
            }
            else
            {
                if (skillInfo != null) skillInfo.ReadyHudShown = false;
                playerInfo.PrintHTML = $"{player.GetTranslation("hud_info", $"<font color='#FF0000'>{cooldown}</font>")}";
            }
        }

        public static void UseSkill(CCSPlayerController player)
        {
            var playerPawn = player.PlayerPawn.Value;
            if (playerPawn?.CBodyComponent == null) return;

            uint playerIndex = player.Key();

            if (SkillPlayerInfo.TryGetValue(playerIndex, out var skillInfo))
            {
                if (!player.IsValid || !player.IsAlive() || player.PlayerPawn.Value == null || !player.PlayerPawn.Value.IsValid) return;
                if (skillInfo.CanUse)
                {
                    skillInfo.CanUse = false;
                    skillInfo.Cooldown = DateTime.Now;
                    skillInfo.HaveGodMode = true;

                    PlayerManager.GetPlayerFromEvent(player)?.PrintToChat($" {ChatColors.Green} {player.GetTranslation("godmode_on")}");
                    player.PlayerPawn.Value.TakesDamage = false;
                    SetGodModeRender(player.PlayerPawn.Value, skillInfo);
                    PlayerAura.Set(player, aura, true);

                    Instance.AddTimer(SkillsInfo.GetValue<float>(skillName, "duration"), () =>
                    {
                        Color? originalRender = null;
                        if (SkillPlayerInfo.TryGetValue(playerIndex, out var skillInfo))
                        {
                            skillInfo.HaveGodMode = false;
                            originalRender = skillInfo.OriginalRender;
                            skillInfo.OriginalRender = null;
                        }

                        var player = PlayerManager.GetController(playerIndex);
                        if (player != null && player.IsValid)
                        {
                            if (player.PlayerPawn == null || player.PlayerPawn.Value == null || !player.PlayerPawn.Value.IsValid) return;

                            player.PlayerPawn.Value.TakesDamage = true;
                            RestoreRender(player.PlayerPawn.Value, originalRender);
                            PlayerAura.Set(player, aura, false);
                            PlayerManager.GetPlayerFromEvent(player)?.PrintToChat($" {ChatColors.Red} {player.GetTranslation("godmode_off")}");

                            if (player.PlayerPawn.Value.Health <= 0)
                                player.CommitSuicide(false, true);
                        }
                    }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
                }
            }
        }

        public class PlayerSkillInfo
        {
            public ulong SteamID { get; set; }
            public bool CanUse { get; set; }
            public bool HaveGodMode { get; set; }
            public bool ReadyHudShown { get; set; }
            public DateTime Cooldown { get; set; }
            public Color? OriginalRender { get; set; }
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = true, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Epic, float cooldown = 25f, float duration = 3f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float Cooldown { get; set; } = cooldown;
            public float Duration { get; set; } = duration;
        }
    }
}