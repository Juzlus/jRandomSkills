using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.player;

namespace src.utils
{
    public static class SkillDamage
    {
        public sealed record Entry(string Name, int Damage, bool Killed);
        public sealed record Block(Skills Skill, int Total, List<Entry> Victims);

        private readonly record struct Hit(uint Attacker, Skills Skill, float Share, int Tick);

        private static readonly Dictionary<(uint Attacker, Skills Skill), Dictionary<uint, Entry>> dealt = [];
        private static readonly Dictionary<uint, Hit> hits = [];

        private const float MinShare = 0.01f;

        private static readonly HashSet<Skills> grenadeSkills =
        [
            Skills.Grenadier, Skills.HolyHandGrenade, Skills.HomingNades, Skills.Miner, Skills.Weightless,
            Skills.Airstrike, Skills.Echo, Skills.SoulThrower
        ];
        private static readonly HashSet<Skills> fireSkills = [Skills.FireRain, Skills.Pyro, Skills.Airstrike, Skills.Echo];

        public static bool Enabled => Config.LoadedConfig.SkillDamageReport;

        public static void Clear()
        {
            dealt.Clear();
            hits.Clear();
        }

        public static void Add(CCSPlayerController? attacker, Skills skill, CCSPlayerController? victim, int damage, bool killed)
        {
            if (attacker != null && attacker.IsValid) Add(attacker.Key(), skill, victim, damage, killed);
        }

        private static void Add(uint attacker, Skills skill, CCSPlayerController? victim, int damage, bool killed)
        {
            if (!Enabled || skill == Skills.None || damage <= 0 || victim == null || !victim.IsValid || victim.Key() == attacker) return;

            if (!dealt.TryGetValue((attacker, skill), out var victims))
                dealt[(attacker, skill)] = victims = [];

            var old = victims.GetValueOrDefault(victim.Key());
            victims[victim.Key()] = new Entry(victim.PlayerName, damage + (old?.Damage ?? 0), killed || old?.Killed == true);
        }

        public static CCSPlayerController? AttackerOf(CTakeDamageInfo? info)
        {
            var entity = info?.Attacker?.Value;
            if (entity == null || !entity.IsValid || entity.DesignerName != "player") return null;

            var controller = new CCSPlayerPawn(entity.Handle).Controller?.Value;
            return controller == null || !controller.IsValid ? null : PlayerManager.GetPlayerEvent(controller.As<CCSPlayerController>());
        }

        private static CCSPlayerController? VictimOf(CBaseEntity? entity)
        {
            if (entity == null || !entity.IsValid || entity.DesignerName != "player") return null;

            var controller = new CCSPlayerPawn(entity.Handle).Controller?.Value;
            return controller == null || !controller.IsValid ? null : PlayerManager.GetPlayerEvent(controller.As<CCSPlayerController>());
        }

        public static void BeforeHit(CBaseEntity? entity)
        {
            if (Enabled && VictimOf(entity) is { } victim)
                hits.Remove(victim.Key());
        }

        public static void Changed(Skills skill, CBaseEntity? entity, CTakeDamageInfo? info, float before)
        {
            if (!Enabled || info == null) return;

            float after = info.Damage;
            if (after <= before || after <= 0f) return;

            var attacker = AttackerOf(info);
            if (attacker == null || PlayerManager.GetPlayer(attacker)?.Skill != skill) return;
            if (VictimOf(entity) is not { } victim) return;

            hits[victim.Key()] = new Hit(attacker.Key(), skill, (after - before) / after, SkillUtils.Tick);
        }

        public static void Credited(uint victim, uint attacker, Skills skill)
        {
            if (Enabled) hits[victim] = new Hit(attacker, skill, 1f, SkillUtils.Tick);
        }

        public static void Hurt(EventPlayerHurt @event)
        {
            if (!Enabled || @event.DmgHealth <= 0) return;

            var victim = PlayerManager.GetPlayerEvent(@event.Userid);
            if (victim == null || !victim.IsValid) return;

            int damage = SkillUtils.CapToVictimHealth(victim, @event.DmgHealth);
            bool killed = @event.Health <= 0;

            if (hits.Remove(victim.Key(), out var hit) && hit.Tick == SkillUtils.Tick && hit.Share >= MinShare)
            {
                Add(hit.Attacker, hit.Skill, victim, (int)MathF.Round(damage * hit.Share), killed);
                return;
            }

            var attacker = PlayerManager.GetPlayerEvent(@event.Attacker);
            if (attacker == null || !attacker.IsValid || PlayerManager.GetPlayer(attacker)?.Skill is not { } skill) return;

            bool own = @event.Weapon switch
            {
                "hegrenade" => grenadeSkills.Contains(skill),
                "inferno" or "molotov" or "incgrenade" => fireSkills.Contains(skill),
                _ => false
            };
            if (own) Add(attacker.Key(), skill, victim, damage, killed);
        }

        public static List<Block> BlocksOf(uint attacker) =>
        [
            .. dealt.Where(pair => pair.Key.Attacker == attacker)
                .Select(pair => new Block(pair.Key.Skill, pair.Value.Values.Sum(entry => entry.Damage), [.. pair.Value.Values.OrderByDescending(entry => entry.Damage)]))
                .OrderByDescending(block => block.Total)
        ];

        public static void ShowAll()
        {
            if (!Enabled || dealt.Count == 0) return;

            foreach (var player in Utilities.GetPlayers())
            {
                if (player == null || !player.IsValid || player.IsBot || player.IsHLTV) continue;

                var blocks = BlocksOf(player.Key());
                if (blocks.Count == 0 || PanoramaHud.ShowReport(player, blocks)) continue;

                foreach (var block in blocks)
                {
                    string victims = string.Join(", ", block.Victims.Select(entry =>
                        $"{ChatColors.LightRed}\u202A{entry.Name}\u202C {ChatColors.White}{entry.Damage}"));
                    player.PrintToChat($" {ChatColors.Lime}{player.GetSkillName(block.Skill)} ({block.Total}): {victims}");
                }
            }
        }
    }
}
