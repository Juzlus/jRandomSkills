using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;
using System.Collections.Concurrent;
using System.Drawing;
using System.Xml.Linq;

namespace src.player.skills
{
    public class Rewind : ISkill
    {
        private const Skills skillName = Skills.Rewind;
        private const string clickSound = "UIPanorama.generic_button_press";
        private const int DoublePressTicks = 16;

        private static readonly ConcurrentDictionary<uint, PlayerSkillInfo> SkillPlayerInfo = [];

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
            Localization.RegisterDescriptionArgs(skillName, () => [SkillsInfo.GetValue<float>(skillName, "returnDelay")]);
        }

        public static void NewRound()
        {
            foreach (var skillInfo in SkillPlayerInfo.Values)
                DestroyMarker(skillInfo);

            SkillPlayerInfo.Clear();
        }

        public static void RoundEnd()
        {
            foreach (var skillInfo in SkillPlayerInfo.Values)
                DestroyMarker(skillInfo);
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

        public static void DisableSkill(CCSPlayerController player)
        {
            if (player == null) return;

            if (SkillPlayerInfo.TryRemove(player.Key(), out var skillInfo))
                DestroyMarker(skillInfo);

            SkillUtils.ResetPrintHTML(player);
        }

        public static void PlayerDisconnect(uint playerIndex)
        {
            if (SkillPlayerInfo.TryRemove(playerIndex, out var skillInfo))
                DestroyMarker(skillInfo);
        }

        public static void PlayerDeath(EventPlayerDeath @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null || !player.IsValid) return;

            if (SkillPlayerInfo.TryGetValue(player.Key(), out var skillInfo))
            {
                skillInfo.ReturnTick = 0;
                DestroyMarker(skillInfo);
            }
        }

        public static void UseSkill(CCSPlayerController player)
        {
            if (player == null || !player.IsValid || !player.IsAlive()) return;
            if (!SkillPlayerInfo.TryGetValue(player.Key(), out var skillInfo)) return;
            if (skillInfo.ReturnTick != 0)
            {
                CancelReturn(player, skillInfo);
                return;
            }
            if (!skillInfo.CanUse) return;

            var pawn = player.PlayerPawn?.Value;
            if (pawn == null || !pawn.IsValid || pawn.AbsOrigin == null) return;

            skillInfo.Mark = new Vector(pawn.AbsOrigin.X, pawn.AbsOrigin.Y, pawn.AbsOrigin.Z);
            skillInfo.MarkAngle = new QAngle(0, pawn.V_angle.Y, 0);
            skillInfo.MarkTick = SkillUtils.Tick;
            skillInfo.ReturnTick = SkillUtils.Tick + (int)(SkillsInfo.GetValue<float>(skillName, "returnDelay") * 64);
            skillInfo.CanUse = false;
            skillInfo.Cooldown = DateTime.Now;

            SpawnMarker(player, skillInfo);
            SkillUtils.EmitSoundToPlayer(player, WorkshopEffects.SoundOr("rewind_mark", clickSound), SkillsInfo.GetValue<float>(skillName, "soundVolume"));
        }

        private static void CancelReturn(CCSPlayerController player, PlayerSkillInfo skillInfo)
        {
            if (SkillUtils.Tick - skillInfo.MarkTick < DoublePressTicks) return;

            skillInfo.ReturnTick = 0;
            skillInfo.Mark = null;
            DestroyMarker(skillInfo);
            player.PrintToChat($" {ChatColors.Lime}{player.GetTranslation("rewind_cancel_info")}");
            SkillUtils.EmitSoundToPlayer(player, WorkshopEffects.SoundOr("rewind_cancel", clickSound), SkillsInfo.GetValue<float>(skillName, "soundVolume"));
        }

        public static void OnTick()
        {
            if (SkillPlayerInfo.IsEmpty) return;

            bool hudFrame = SkillUtils.IsHudFrame();

            foreach (var player in PlayerManager.GetTickPlayers())
            {
                if (player == null || !player.IsValid) continue;
                if (!SkillPlayerInfo.TryGetValue(player.Key(), out var skillInfo)) continue;
                if (PlayerManager.GetPlayer(player)?.Skill != skillName) continue;

                if (skillInfo.ReturnTick != 0 && SkillUtils.Tick >= skillInfo.ReturnTick)
                {
                    skillInfo.ReturnTick = 0;
                    Teleport(player, skillInfo);
                    DestroyMarker(skillInfo);
                }

                if (hudFrame)
                    UpdateHUD(player, skillInfo);
            }
        }

        private static void Teleport(CCSPlayerController player, PlayerSkillInfo skillInfo)
        {
            if (skillInfo.Mark == null) return;

            var pawn = player.PlayerPawn?.Value;
            if (pawn == null || !pawn.IsValid || pawn.LifeState != (byte)LifeState_t.LIFE_ALIVE)
            {
                skillInfo.Mark = null;
                return;
            }

            WorkshopEffects.Blink(pawn.AbsOrigin, skillInfo.Mark);
            pawn.Teleport(skillInfo.Mark, skillInfo.MarkAngle, new Vector(0, 0, 0));
            skillInfo.Mark = null;
        }

        private static void SpawnMarker(CCSPlayerController player, PlayerSkillInfo skillInfo)
        {
            if (skillInfo.Mark == null) return;
            if (EntityManager.OverBudget()) return;

            Color color = Color.White;
            try { color = ColorTranslator.FromHtml(SkillsInfo.GetValue<string>(skillName, "color")); }
            catch (Exception ex)
            {
                Debug.WriteToDebug($"Rewind: invalid marker color, using white ({ex.Message})", DebugCategory.Skill);
            }

            string idleAnim = "idle_for_turns_stand_knife";
            var (replica, clone) = EntityManager.CreatePlayerReplica($"Rewind_Marker_{SkillUtils.Tick}", player, 0f, idleAnim, idleAnim);
            if (replica == null || !replica.IsValid || clone == null || !clone.IsValid) return;
            
            clone.Render = Color.FromArgb(150, color.R, color.G, color.B);
            SkillUtils.NetworkChanged(clone, "CBaseModelEntity", "m_clrRender");

            skillInfo.MarkerIndex = (replica.Index, clone.Index);
        }

        private static void DestroyMarker(PlayerSkillInfo skillInfo)
        {
            if (skillInfo.MarkerIndex == null) return;

            var (replicaIndex, cloneIndex) = skillInfo.MarkerIndex.Value;
            skillInfo.MarkerIndex = null;

            EntityManager.DestroyEntity(replicaIndex);
            EntityManager.DestroyEntity(cloneIndex);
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

            if (skillInfo.ReturnTick != 0)
            {
                int remaining = (int)Math.Ceiling((skillInfo.ReturnTick - SkillUtils.Tick) / 64f);
                playerInfo.PrintHTML = $"<font color='#00FF00'>{player.GetTranslation("rewind_pending_info", Math.Max(remaining, 0))}</font>";
            }
            else if (cooldown == 0)
                playerInfo.PrintHTML = null;
            else
                playerInfo.PrintHTML = $"{player.GetTranslation("hud_info", $"<font color='#FF0000'>{cooldown}</font>")}";
        }

        public class PlayerSkillInfo
        {
            public bool CanUse { get; set; }
            public DateTime Cooldown { get; set; }
            public Vector? Mark { get; set; }
            public QAngle? MarkAngle { get; set; }
            public (uint, uint)? MarkerIndex { get; set; }
            public int ReturnTick { get; set; }
            public int MarkTick { get; set; }
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = true, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Uncommon, float returnDelay = 4f, float cooldown = 30f, float soundVolume = .5f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float SoundVolume { get; set; } = soundVolume;
            public float ReturnDelay { get; set; } = returnDelay;
            public float Cooldown { get; set; } = cooldown;
        }
    }
}
