using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;
using System.Collections.Concurrent;
using System.Drawing;
using static src.jRandomSkills;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;

namespace src.player.skills
{
    public class Jester : ISkill
    {
        private const Skills skillName = Skills.Jester;
        private const string toggleSound = "Weapon_Taser.ChargeReady";
        private static readonly ConcurrentDictionary<uint, JesterInfo> jesters = [];

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void PlayerDisconnect(uint playerIndex)
        {
            if (!jesters.TryRemove(playerIndex, out var jester)) return;

            jester.Generation++;
            jester.Active = false;
            SafeTimer.Kill(jester.Timer);
            jester.Timer = null;
        }

        public static void NewRound()
        {
            Server.NextWorldUpdate(() =>
            {
                foreach (var jester in jesters.Values)
                {
                    if (jester.Timer != null)
                    {
                        SafeTimer.Kill(jester.Timer);
                        jester.Timer = null;
                    }

                    var player = PlayerManager.GetController(jester.PlayerIndex);
                    if (player != null && player.IsValid)
                    {
                        SkillUtils.ResetPrintHTML(player);

                        var pawn = player.PlayerPawn.Value;
                        if (pawn == null || !pawn.IsValid || !player.IsAlive()) continue;

                        var color = Color.FromArgb(255, 255, 255, 255);
                        pawn.Render = color;
                        SkillUtils.NetworkChanged(pawn, "CBaseModelEntity", "m_clrRender");
                    }
                }
                jesters.Clear();
            });
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            var jester = GetJesterInfo(player.Key());
            if (jester == null) return;

            jester.Generation++;
            jester.Active = false;
            jester.Timer = null;

            jesters.TryRemove(player.Key(), out _);

            Server.NextWorldUpdate(() =>
            {
                SkillUtils.ResetPrintHTML(player);
                SetPlayerColor(player, true);

            });
        }

        public static void BombBegindefuse(EventBombBegindefuse @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null || !player.IsValid) return;

            uint playerIndex = player.Key();
            var jester = GetJesterInfo(playerIndex);
            if (jester == null) return;

            if (jester.Timer != null)
            {
                SafeTimer.Kill(jester.Timer);
                jester.Timer = null;
            }

            jester.Timer = SafeTimer.Add(1, () =>
            {
                ChangeMode(playerIndex, false);
            }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
        }

        public static void BombBeginplant(EventBombBeginplant @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null || !player.IsValid) return;

            uint playerIndex = player.Key();
            var jester = GetJesterInfo(playerIndex);
            if (jester == null) return;

            if (jester.Timer != null)
            {
                SafeTimer.Kill(jester.Timer);
                jester.Timer = null;
            }

            jester.Timer = SafeTimer.Add(1, () =>
            {
                if (player != null && player.IsValid)
                    ChangeMode(playerIndex, false);
            }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
        }

        public static bool PlayerHurtPre(EventPlayerHurt @event)
        {
            var victim = PlayerManager.GetPlayerEvent(@event.Userid);
            if (!Instance.IsPlayerValid(victim)) return false;

            if (!IsActiveJester(victim!.Key()))
            {
                var attacker = PlayerManager.GetPlayerEvent(@event.Attacker);
                if (!Instance.IsPlayerValid(attacker) || !IsActiveJester(attacker!.Key())) return false;
            }

            SkillUtils.RestoreHealth(victim);
            return true;
        }

        public static bool IsHarmlessHit(CBaseEntity? victim, CTakeDamageInfo? damageInfo)
        {
            if (jesters.IsEmpty || victim is not { IsValid: true, DesignerName: "player" }) return false;
            if (damageInfo?.Attacker?.Value is not { IsValid: true, DesignerName: "player" } attackerPawn) return false;

            var attacker = PlayerManager.GetPlayerEvent(attackerPawn.As<CCSPlayerPawn>().Controller.Value?.As<CCSPlayerController>());
            return Instance.IsPlayerValid(attacker) && IsActiveJester(attacker.Key());
        }

        public static bool IsActiveJester(uint playerIndex)
        {
            if (GetJesterInfo(playerIndex)?.Active != true) return false;
            return PlayerManager.GetPlayerByKey(playerIndex)?.Skill == skillName;
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            var minTime = SkillsInfo.GetValue<float>(skillName, "minTime");
            var maxTime = SkillsInfo.GetValue<float>(skillName, "maxTime");
            float wait = (float)Instance.Random.NextDouble() * (maxTime - minTime) + minTime;

            uint playerIndex = player.Key();

            if (!jesters.TryGetValue(playerIndex, out var jester))
            {
                jester = new JesterInfo
                {
                    PlayerIndex = playerIndex,
                    Active = false,
                    Generation = 0
                };

                jesters[playerIndex] = jester;
            }

            jester.Generation++;
            int generation = jester.Generation;

            jester.Timer = SafeTimer.Add(wait, () =>
            {
                if (!jesters.TryGetValue(playerIndex, out var info))
                    return;

                if (info.Generation != generation)
                    return;

                ChangeMode(playerIndex);
            }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
        }

        private static void ChangeMode(uint playerIndex, bool? forceActive = null)
        {
            if (!jesters.TryGetValue(playerIndex, out var jester)) return;

            var player = PlayerManager.GetController(playerIndex);
            if (player == null || !player.IsValid || !player.IsAlive())
            {
                jesters.TryRemove(playerIndex, out _);
                return;
            }

            bool previousState = jester.Active;
            jester.Active = forceActive ?? !jester.Active;

            if (jester.Active != previousState)
            {
                SetPlayerColor(player);

                var playerEvent = PlayerManager.GetPlayerFromEvent(player);
                if (playerEvent != null && playerEvent.IsValid)
                    SkillUtils.EmitSoundToPlayer(playerEvent, WorkshopEffects.SoundOr(jester.Active ? "jester_on" : "jester_off", toggleSound), SkillsInfo.GetValue<float>(skillName, "soundVolume"));
            }

            var minTime = SkillsInfo.GetValue<float>(skillName, "minTime");
            var maxTime = SkillsInfo.GetValue<float>(skillName, "maxTime");
            float wait = (float)Instance.Random.NextDouble() * (maxTime - minTime) + minTime;

            jester.Generation++;
            int generation = jester.Generation;

            jester.Timer = SafeTimer.Add(wait, () =>
            {
                if (!jesters.TryGetValue(playerIndex, out var info))
                    return;

                if (info.Generation != generation)
                    return;

                ChangeMode(playerIndex);
            }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
        }

        private static void SetPlayerColor(CCSPlayerController? player, bool forceDisable = false)
        {
            if (player == null || !player.IsValid) return;

            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid) return;

            var jester = GetJesterInfo(player.Key());
            if (!forceDisable && jester == null) return;

            bool active = jester?.Active == true && !forceDisable;
            PlayerAura.Set(player, "aura_jester", active);
            PlayerAura.Set(player, "jester_hat", active);

            var color = active ? Color.FromArgb(255, 128, 0, 128) : Color.FromArgb(255, 255, 255, 255);
            pawn.Render = color;
            SkillUtils.NetworkChanged(pawn, "CBaseModelEntity", "m_clrRender");
        }

        public static void OnTick()
        {
            if (!SkillUtils.IsHudFrame()) return;
            if (SkillUtils.IsFreezeTime()) return;
            foreach (var player in PlayerManager.GetTickPlayers())
            {
                var playeEvent = PlayerManager.GetPlayerEvent(player);
                if (playeEvent == null || !playeEvent.IsValid || playeEvent.PlayerPawn.Value == null || !playeEvent.PlayerPawn.Value.IsValid) continue;

                var playerInfo = PlayerManager.GetPlayer(playeEvent);

                if (playerInfo?.Skill == skillName)
                    UpdateHUD(playeEvent);
            }
        }

        private static void UpdateHUD(CCSPlayerController player)
        {
            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo == null) return;

            var jester = GetJesterInfo(player.Key());
            if (jester == null) return;

            playerInfo.PrintHTML = $"{player.GetTranslation("jester_mode")}: <font color='{(jester.Active ? "#00ff00" : "#ff0000")}'>{player.GetTranslation(jester.Active ? "jester_on" : "jester_off")}</font>";
        }

        public static JesterInfo? GetJesterInfo(uint playerIndex)
        {
            if (jesters.TryGetValue(playerIndex, value: out var info))
                return info;
            return null;
        }

        public class JesterInfo()
        {
            public required uint PlayerIndex { get; set; }
            public bool Active { get; set; } = false;
            public int Generation { get; set; } = 0;
            public Timer? Timer { get; set; } = null;
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Rare, float minTime = 5f, float maxTime = 15f, float soundVolume = .5f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float SoundVolume { get; set; } = soundVolume;
            public float MinTime { get; set; } = minTime;
            public float MaxTime { get; set; } = maxTime;
        }
    }
}