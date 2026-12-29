using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using jRandomSkills.src.utils;
using src.utils;
using System.Collections.Concurrent;

namespace src.player.skills
{
    public class Voodoo : ISkill
    {
        private const Skills skillName = Skills.Voodoo;
        private const float hitCardSeconds = 1.5f;

        private static readonly ConcurrentDictionary<uint, uint> ownerToVictim = [];
        private static readonly ConcurrentDictionary<uint, byte> reflecting = [];
        private static readonly Dictionary<uint, int> totals = [];

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void NewRound()
        {
            ownerToVictim.Clear();
            reflecting.Clear();
            totals.Clear();

            foreach (var player in PlayerManager.GetTickPlayers())
                SkillUtils.CloseMenu(player);
        }

        public static void PlayerDisconnect(uint playerIndex)
        {
            ownerToVictim.TryRemove(playerIndex, out _);
            reflecting.TryRemove(playerIndex, out _);
            totals.Remove(playerIndex);

            foreach (var kvp in ownerToVictim)
                if (kvp.Value == playerIndex)
                    ownerToVictim.TryRemove(kvp.Key, out _);
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo == null) return;
            playerInfo.SkillUsed = false;
            UpdateHud(player);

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

        private static void UpdateHud(CCSPlayerController player) =>
            SkillUtils.SetSkillHud(player, "voodoo_hud", totals.GetValueOrDefault(player.Key()), (int)MathF.Round(SkillsInfo.GetValue<float>(skillName, "reflectPercent") * 100f));

        public static void DisableSkill(CCSPlayerController player)
        {
            if (player == null || !player.IsValid) return;

            ownerToVictim.TryRemove(player.Key(), out _);
            totals.Remove(player.Key());
            SkillUtils.ResetPrintHTML(player);
            SkillUtils.CloseMenu(player);
        }

        public static void OnTick()
        {
            if (SkillUtils.Tick % 32 != 0) return;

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
            if (enemy == null || !enemy.IsValid || !SkillUtils.GetSelectableEnemies(player).Any(e => e.Key() == enemy.Key()))
            {
                playerEvent.PrintToChat($" {ChatColors.Red}{playerEvent.GetTranslation("selectplayerskill_incorrect_enemy_index")}");
                return;
            }

            ownerToVictim[player.Key()] = enemy.Key();
            playerInfo.SkillUsed = true;

            playerEvent.PrintToChat($" {ChatColors.Green}{playerEvent.GetTranslation("voodoo_player_info", enemy.PlayerName)}");

            var enemyEvent = PlayerManager.GetPlayerFromEvent(enemy);
            if (enemyEvent != null && enemyEvent.IsValid)
                enemyEvent.PrintToChat($" {ChatColors.Red}{enemyEvent.GetTranslation("voodoo_enemy_info")}");
        }

        public static void PlayerHurt(EventPlayerHurt @event)
        {
            if (ownerToVictim.IsEmpty) return;

            var owner = PlayerManager.GetPlayerEvent(@event.Userid);
            if (owner == null || !owner.IsValid) return;

            if (!ownerToVictim.TryGetValue(owner.Key(), out uint victimIndex)) return;
            if (@event.DmgHealth <= 0) return;

            if (!reflecting.TryAdd(owner.Key(), 0)) return;

            try
            {
                var victim = PlayerManager.GetController(victimIndex);
                if (victim == null || !victim.IsValid) return;

                var victimPawn = victim.PlayerPawn?.Value;
                if (victimPawn == null || !victimPawn.IsValid || victimPawn.Health <= 0) return;
                if (victimPawn.LifeState != (byte)LifeState_t.LIFE_ALIVE) return;

                int reflected = (int)MathF.Round(SkillUtils.CapToVictimHealth(owner, @event.DmgHealth) * SkillsInfo.GetValue<float>(skillName, "reflectPercent"));
                if (reflected < 1) return;

                if (!SkillUtils.TakeHealth(victimPawn, reflected, owner, KillfeedIcons.Fist, skillName)) return;

                StatusCards.Show(victimIndex, skillName, reflected, hitCardSeconds, "voodoo_hit");
                totals[owner.Key()] = totals.GetValueOrDefault(owner.Key()) + reflected;
                UpdateHud(owner);
            }
            finally
            {
                reflecting.TryRemove(owner.Key(), out _);
            }
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = 2, Rarity rarity = Rarity.Rare, float reflectPercent = .5f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float ReflectPercent { get; set; } = reflectPercent;
        }
    }
}
