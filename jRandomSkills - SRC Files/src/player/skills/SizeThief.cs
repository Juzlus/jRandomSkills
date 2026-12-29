using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;

namespace src.player.skills
{
    public class SizeThief : ISkill
    {
        private const Skills skillName = Skills.SizeThief;

        private static readonly Dictionary<uint, float> shrunk = [];
        private static readonly Dictionary<uint, float> grown = [];
        private static readonly Dictionary<ulong, int> cooldowns = [];

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static float Shift(uint playerKey) => grown.GetValueOrDefault(playerKey) - shrunk.GetValueOrDefault(playerKey);

        public static float Stolen(float steal, float alreadyMoved, float limit) => Math.Max(0f, Math.Min(steal, limit - alreadyMoved));

        public static void NewRound()
        {
            uint[] changed = [.. shrunk.Keys.Union(grown.Keys)];
            shrunk.Clear();
            grown.Clear();
            cooldowns.Clear();

            foreach (uint key in changed)
                Giant.ApplyScale(PlayerManager.GetController(key));
        }

        public static void PlayerDisconnect(uint playerIndex)
        {
            shrunk.Remove(playerIndex);
            grown.Remove(playerIndex);
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            SkillUtils.SetSkillHud(player, "sizethief_hud", 100 - Percent(shrunk.GetValueOrDefault(player.Key())));
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            SkillUtils.ResetPrintHTML(player);
            if (shrunk.Remove(player.Key())) Giant.ApplyScale(player);
        }

        public static void PlayerDeath(EventPlayerDeath @event)
        {
            var victim = PlayerManager.GetPlayerEvent(@event.Userid);
            if (victim == null || !victim.IsValid) return;

            if (shrunk.Remove(victim.Key()) | grown.Remove(victim.Key()))
                Giant.ApplyScale(victim);
        }

        public static void PlayerHurt(EventPlayerHurt @event)
        {
            if (@event.DmgHealth <= 0 || !SkillUtils.FiresBullets(@event.Weapon)) return;

            var attacker = PlayerManager.GetPlayerEvent(@event.Attacker);
            var victim = PlayerManager.GetPlayerEvent(@event.Userid);
            if (attacker == null || !attacker.IsValid || victim == null || !victim.IsValid) return;
            if (attacker.Key() == victim.Key() || attacker.Team == victim.Team) return;
            if (PlayerManager.GetPlayer(attacker)?.Skill != skillName) return;
            if (PlayerManager.GetPlayer(victim)?.Skill == Skills.Chicken) return;

            int tick = SkillUtils.Tick;
            ulong pair = (ulong)attacker.Key() << 32 | victim.Key();
            if (cooldowns.TryGetValue(pair, out int readyTick) && tick < readyTick) return;

            float victimGrown = grown.GetValueOrDefault(victim.Key());
            float moved = Stolen(SkillsInfo.GetValue<float>(skillName, "stealPerHit"), victimGrown, SkillsInfo.GetValue<float>(skillName, "maxSizeGain"));
            if (moved <= 0f) return;

            cooldowns[pair] = tick + (int)(Math.Max(0f, SkillsInfo.GetValue<float>(skillName, "cooldown")) * 64);

            if (@event.Health > 0)
            {
                grown[victim.Key()] = victimGrown + moved;
                Giant.ApplyScale(victim);
                StatusCards.Show(victim.Key(), skillName, Percent(victimGrown + moved), StatusCards.HitSeconds);
            }

            float size = Math.Min(shrunk.GetValueOrDefault(attacker.Key()) + moved, Math.Max(0f, SkillsInfo.GetValue<float>(skillName, "maxSizeLoss")));
            shrunk[attacker.Key()] = size;
            Giant.ApplyScale(attacker);
            SkillUtils.SetSkillHud(attacker, "sizethief_hud", 100 - Percent(size));
        }

        private static int Percent(float value) => (int)MathF.Round(value * 100f);

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = false, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Common, float stealPerHit = .05f, float maxSizeLoss = .3f, float maxSizeGain = .5f, float cooldown = 1.5f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float StealPerHit { get; set; } = stealPerHit;
            public float MaxSizeLoss { get; set; } = maxSizeLoss;
            public float MaxSizeGain { get; set; } = maxSizeGain;
            public float Cooldown { get; set; } = cooldown;
        }
    }
}
