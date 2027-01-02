using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands.Targeting;
using CounterStrikeSharp.API.Modules.Utils;
using jRandomSkills.src.utils;
using src.utils;
using System.Collections.Concurrent;
using System.Drawing;

namespace src.player.skills
{
    public class HotBomb : ISkill
    {
        private const Skills skillName = Skills.HotBomb;
        private const float alertSeconds = 4f;
        private const string hurtSound = "Player.DamageBody.Victim";
        private readonly static ConcurrentDictionary<uint, byte> players = [];

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void OnTick()
        {
            if (players.IsEmpty || jRandomSkills.Instance.GameRules?.FreezePeriod == true) return;

            int cooldown = Math.Max(1, (int)(SkillsInfo.GetValue<float>(skillName, "cooldown") * 64));
            if (SkillUtils.Tick % cooldown != 0) return;
            int damage = SkillsInfo.GetValue<int>(skillName, "damage");

            var owner = GetSkillOwner();

            foreach (var player in PlayerManager.GetTickPlayers().Where(p => p != null && p.IsValid && p.Team == CsTeam.Terrorist && p.PlayerPawn?.Value?.Health > 0))
            {
                var playerEvent = PlayerManager.GetPlayerFromEvent(player);
                if (playerEvent == null || !playerEvent.IsValid) continue;

                var pawn = player.PlayerPawn.Value;
                if (pawn == null || !pawn.IsValid || pawn.WeaponServices == null) continue;

                bool hasC4 = pawn.WeaponServices.MyWeapons.Any(w => w.Value?.DesignerName == "weapon_c4");
                if (!hasC4) continue;

                StatusCards.Show(playerEvent.Key(), skillName, damage, cooldown / 64f + .5f);
                SkillUtils.TakeHealth(pawn, damage, owner, KillfeedIcons.C4, skillName);
                SkillUtils.EmitSoundToPlayer(playerEvent, hurtSound, SkillsInfo.GetValue<float>(skillName, "soundVolume"));
            }
        }

        private static CCSPlayerController? GetSkillOwner()
        {
            foreach (var ownerIndex in players.Keys)
            {
                var owner = PlayerManager.GetController(ownerIndex);
                if (owner != null && owner.IsValid) return owner;
            }

            return null;
        }

        public static void WeaponPickup(EventItemPickup @event)
        {
            var weapon = @event.Item;
            if (string.IsNullOrEmpty(weapon) || weapon != "c4") return;

            // Gate on the bomb being hot (red), not on `players`: the fresh round's C4 is
            // handed out before NewRound clears `players`, but a new C4 spawns white, so colour is race-free.
            var bomb = PlayerManager.GetTickBomb();
            if (bomb == null || !bomb.IsValid) return;
            if (bomb.Render.R != 255 || bomb.Render.G != 0 || bomb.Render.B != 0) return;

            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null || !player.IsValid) return;

            StatusCards.Alert(player, skillName, "hotbomb_hint", alertSeconds);
        }

        private static void ChangeC4Color(Color color)
        {
            Server.NextFrame(() =>
            {
                var bomb = PlayerManager.GetTickBomb();
                if (bomb == null || !bomb.IsValid) return;

                bomb.Render = color;
                SkillUtils.NetworkChanged(bomb, "CBaseModelEntity", "m_clrRender");
            });
        }

        public static void PlayerDeath(EventPlayerDeath @event)
        {
            var player = PlayerManager.GetPlayerEvent(@event.Userid);
            if (player == null || !player.IsValid) return;
            players.TryRemove(player.Key(), out _);
        }

        public static void NewRound()
        {
            players.Clear();
        }

        public static void PlayerDisconnect(uint playerKey)
        {
            players.TryRemove(playerKey, out _);
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            SkillUtils.SetSkillHud(player, "hotbomb_hud", SkillsInfo.GetValue<float>(skillName, "cooldown"), SkillsInfo.GetValue<int>(skillName, "damage"));
            if (players.IsEmpty)
            {
                ChangeC4Color(Color.Red);
                foreach (var enemy in PlayerManager.GetTickPlayers().Where(p => p.IsValid && p.Team == CsTeam.Terrorist && p.PlayerPawn?.Value?.Health > 0))
                    StatusCards.Alert(enemy, skillName, "hotbomb_hint", alertSeconds);
            }

            players.TryAdd(player.Key(), 0);
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            SkillUtils.ResetPrintHTML(player);
            players.TryRemove(player.Key(), out _);

            if (players.IsEmpty && !SkillUtils.IsFreezeTime())
            {
                ChangeC4Color(Color.White);
                foreach (var enemy in PlayerManager.GetTickPlayers().Where(p => p.IsValid && p.Team == CsTeam.Terrorist && p.PlayerPawn?.Value?.Health > 0))
                    StatusCards.Alert(enemy, skillName, "hotbomb_disable_info", alertSeconds);
            }
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.CounterTerrorist, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = 1, Rarity rarity = Rarity.Epic, float cooldown = 1, int damage = 4, float soundVolume = .35f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float SoundVolume { get; set; } = soundVolume;
            public float Cooldown { get; set; } = cooldown;
            public int Damage { get; set; } = damage;
        }
    }
}