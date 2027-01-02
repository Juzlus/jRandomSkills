using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes;
using CounterStrikeSharp.API.Modules.Utils;
using src.player;
using System.Collections.Concurrent;

namespace src.utils
{
    public sealed class CurseVolume
    {
        private readonly Skills skill;
        private readonly bool exposure;
        private readonly string textPrefix;
        private readonly ConcurrentDictionary<uint, uint> targets = [];
        private readonly ConcurrentDictionary<uint, uint> volumes = [];
        private readonly SpectatorMirror spectators;

        public CurseVolume(Skills skill, bool exposure)
        {
            this.skill = skill;
            this.exposure = exposure;
            textPrefix = skill.ToString().ToLowerInvariant();
            spectators = new SpectatorMirror(ApplyToSpectator, viewer => Remove(viewer.Key()));
        }

        public void LoadSkill()
        {
            SkillUtils.RegisterSkill(skill, SkillsInfo.GetValue<string>(skill, "color"));
            jRandomSkills.Instance.AddToManifest(SkillsInfo.GetValue<string>(skill, "postProcessing"));
        }

        public void NewRound()
        {
            Reset();

            foreach (var player in PlayerManager.GetTickPlayers())
                SkillUtils.CloseMenu(player);
        }

        public void OnTick()
        {
            if (SkillUtils.IsHudFrame())
                UpdateSpectators();

            if (SkillUtils.Tick % 32 != 0) return;
            foreach (var player in PlayerManager.GetTickPlayers())
            {
                var playerInfo = PlayerManager.GetPlayer(player);
                if (playerInfo == null || playerInfo.Skill != skill) continue;
                if (!SkillUtils.HasMenu(player)) continue;

                var enemies = SkillUtils.GetSelectableEnemies(player, true);
                ConcurrentBag<(string, string)> menuItems = [.. enemies.Select(e => (e.PlayerName, e.Key().ToString()))];
                SkillUtils.UpdateMenu(player, menuItems);
            }
        }

        public void EnableSkill(CCSPlayerController player)
        {
            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo == null) return;
            playerInfo.SkillUsed = false;

            var playerEvent = PlayerManager.GetPlayerFromEvent(player);
            if (playerEvent == null || !playerEvent.IsValid) return;

            var enemies = SkillUtils.GetSelectableEnemies(player, true);
            if (enemies.Length > 0)
            {
                ConcurrentBag<(string, string)> menuItems = [.. enemies.Select(e => (e.PlayerName, e.Key().ToString()))];
                SkillUtils.CreateMenu(player, menuItems);
            }
            else
                playerEvent.PrintToChat($" {ChatColors.Red}{playerEvent.GetTranslation("selectplayerskill_incorrect_enemy_index")}");
        }

        public void TypeSkill(CCSPlayerController player, string[] commands)
        {
            if (player == null || !player.IsValid || !player.IsAlive()) return;
            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo?.Skill != skill) return;

            var playerEvent = PlayerManager.GetPlayerFromEvent(player);
            if (playerEvent == null || !playerEvent.IsValid) return;

            if (playerInfo.SkillUsed)
            {
                playerEvent.PrintToChat($" {ChatColors.Red}{playerEvent.GetTranslation("areareaper_used_info")}");
                return;
            }

            if (!uint.TryParse(commands[0], out uint enemyIndex))
            {
                playerEvent.PrintToChat($" {ChatColors.Red}" + playerEvent.GetTranslation("selectplayerskill_incorrect_enemy_index"));
                return;
            }

            var enemy = PlayerManager.GetController(enemyIndex);
            if (enemy == null || !enemy.IsValid || enemy.Team == player.Team)
            {
                playerEvent.PrintToChat($" {ChatColors.Red}" + playerEvent.GetTranslation("selectplayerskill_incorrect_enemy_index"));
                return;
            }

            if (!Cast(player.Key(), enemy))
            {
                playerEvent.PrintToChat($" {ChatColors.Red}" + playerEvent.GetTranslation("selectplayerskill_incorrect_enemy_index"));
                return;
            }

            playerInfo.SkillUsed = true;

            var enemyEvent = PlayerManager.GetPlayerFromEvent(enemy);
            playerEvent.PrintToChat($" {ChatColors.Green}" + playerEvent.GetTranslation($"{textPrefix}_player_info", enemy.PlayerName));

            if (enemyEvent != null && enemyEvent.IsValid)
                enemyEvent.PrintToChat($" {ChatColors.Red}" + enemyEvent.GetTranslation($"{textPrefix}_enemy_info"));
        }

        public void DisableSkill(CCSPlayerController player)
        {
            if (player == null || !player.IsValid) return;

            var target = Release(player.Key());
            if (target != null && target.IsValid && target.PawnIsAlive)
                target.PrintToChat($" {ChatColors.Green}" + target.GetTranslation($"{textPrefix}_disable_info"));

            SkillUtils.CloseMenu(player);
        }

        public void PlayerDeath(EventPlayerDeath @event)
        {
            var player = @event.Userid;
            if (player == null || !player.IsValid) return;

            Remove(player.Key());
        }

        private bool Cast(uint ownerKey, CCSPlayerController enemy)
        {
            if (!Apply(ownerKey, enemy.Key(), enemy.PlayerPawn?.Value)) return false;
            targets[ownerKey] = enemy.Key();
            return true;
        }

        private CCSPlayerController? Release(uint ownerKey)
        {
            if (!targets.TryRemove(ownerKey, out uint targetKey)) return null;

            Remove(targetKey);
            return PlayerManager.GetPlayerFromEvent(PlayerManager.GetController(targetKey));
        }

        public void PlayerDisconnect(uint playerKey)
        {
            Remove(playerKey);
            if (targets.TryRemove(playerKey, out uint targetKey)) Remove(targetKey);

            foreach (var (owner, target) in targets)
                if (target == playerKey) targets.TryRemove(owner, out _);

            spectators.Forget(playerKey);
        }

        private void Reset()
        {
            spectators.Reset();
            foreach (uint key in volumes.Keys) Remove(key);
            targets.Clear();
        }

        private void UpdateSpectators() => spectators.Update(IsCursed);

        public void CheckTransmit(TransmitList infoList)
        {
            if (volumes.IsEmpty) return;

            foreach (var (info, viewer) in infoList)
            {
                if (viewer == null || !viewer.IsValid) continue;

                uint viewerKey = viewer.Key();
                foreach (var (key, volume) in volumes)
                    if (key != viewerKey) SkillUtils.HideTransmit(info, volume);
            }
        }

        private void Remove(uint playerKey)
        {
            if (volumes.TryRemove(playerKey, out uint volume)) EntityManager.DestroyEntity(volume);
        }

        private bool IsCursed(uint playerKey)
        {
            foreach (var (_, target) in targets)
                if (target == playerKey) return true;
            return false;
        }

        private void ApplyToSpectator(CCSPlayerController viewer, uint targetKey)
        {
            uint ownerKey = 0;
            foreach (var (owner, target) in targets)
                if (target == targetKey) ownerKey = owner;

            Apply(ownerKey, viewer.Key(), PlayerManager.GetController(targetKey)?.PlayerPawn?.Value);
        }

        private bool Apply(uint ownerKey, uint recipientKey, CCSPlayerPawn? targetPawn)
        {
            if (targetPawn == null || !targetPawn.IsValid) return false;
            Remove(recipientKey);

            var volume = exposure
                ? WorkshopEffects.Volume(SkillsInfo.GetValue<string>(skill, "postProcessing"), targetPawn, ownerKey, $"{skill}_{recipientKey}",
                    SkillsInfo.GetValue<float>(skill, "fadeTime"), SkillsInfo.GetValue<float>(skill, "minExposure"), SkillsInfo.GetValue<float>(skill, "maxExposure"))
                : WorkshopEffects.Volume(SkillsInfo.GetValue<string>(skill, "postProcessing"), targetPawn, ownerKey, $"{skill}_{recipientKey}",
                    SkillsInfo.GetValue<float>(skill, "fadeTime"), exposure: false);
            if (volume == null) return false;

            volumes[recipientKey] = volume.Value;
            return true;
        }
    }
}
