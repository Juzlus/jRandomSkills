using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using src.utils;
using System.Collections.Concurrent;
using System.Net;

namespace src.player.skills
{
    public class Partner : ISkill
    {
        private const Skills skillName = Skills.Partner;
        private const int Levels = 5;
        private const float ChestHeight = 42f;
        private const float LinkSlack = 32f;
        private const char FullBlock = '▓';
        private const char EmptyBlock = '░';

        private sealed class Bond
        {
            public uint PartnerKey;
            public int NextHealTick;
            public int RepickTick;
            public uint? Link;
            public CsTeam Team;
        }

        private static readonly ConcurrentDictionary<uint, Bond> bonds = [];
        private static readonly string[] bars = BuildBars();

        private static string[] BuildBars()
        {
            var result = new string[Levels + 1];
            for (int level = 0; level <= Levels; level++)
                result[level] = new string(FullBlock, level) + new string(EmptyBlock, Levels - level);
            return result;
        }

        public static void LoadSkill()
        {
            SkillUtils.RegisterSkill(skillName, SkillsInfo.GetValue<string>(skillName, "color"));
        }

        public static void NewRound()
        {
            bonds.Clear();

            foreach (var player in PlayerManager.GetTickPlayers())
                SkillUtils.CloseMenu(player);
        }

        public static void PlayerDisconnect(uint playerIndex) => Break(playerIndex);

        private static void Break(uint ownerKey)
        {
            if (bonds.TryRemove(ownerKey, out var bond)) HideLink(bond);
        }

        private static void HideLink(Bond bond)
        {
            if (bond.Link == null) return;
            WorkshopEffects.Hide(bond.Link.Value);
            bond.Link = null;
        }

        private static void MoveLinks()
        {
            foreach (var bond in bonds.Values)
            {
                if (bond.Link == null) continue;

                var origin = PlayerManager.GetController(bond.PartnerKey)?.PlayerPawn?.Value?.AbsOrigin;
                if (origin != null) WorkshopEffects.MoveEnd(bond.Link.Value, origin.X, origin.Y, origin.Z + ChestHeight);
            }
        }

        private static void ShowLink(Bond bond, uint ownerKey, CCSPlayerPawn ownerPawn, CCSPlayerPawn partnerPawn, CsTeam team)
        {
            if (bond.Link != null || !WorkshopEffects.Ready || partnerPawn.AbsOrigin == null) return;

            var origin = partnerPawn.AbsOrigin;
            bond.Link = WorkshopEffects.Line("bond", ownerPawn, new Vector(origin.X, origin.Y, origin.Z + ChestHeight), ownerKey);
            bond.Team = team;
            if (bond.Link != null) Event.EnableTransmit();
        }

        public static void CheckTransmit(TransmitList infoList)
        {
            foreach (var bond in bonds.Values)
            {
                if (bond.Link == null) continue;

                foreach (var (info, player) in infoList)
                    if (player != null && player.IsValid && player.Team is CsTeam.Terrorist or CsTeam.CounterTerrorist && player.Team != bond.Team)
                        SkillUtils.HideTransmit(info, bond.Link.Value);
            }
        }

        public static void EnableSkill(CCSPlayerController player)
        {
            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo == null) return;
            playerInfo.SkillUsed = false;

            var playerEvent = PlayerManager.GetPlayerFromEvent(player);
            if (playerEvent == null || !playerEvent.IsValid) return;

            if (!OpenPicker(player))
                playerEvent.PrintToChat($" {ChatColors.Red}{playerEvent.GetTranslation("partner_no_teammates")}");
        }

        private static bool OpenPicker(CCSPlayerController player)
        {
            var teammates = SkillUtils.GetSelectableTeammates(player);
            if (teammates.Length == 0) return false;

            ConcurrentBag<(string, string)> menuItems = new(teammates.Select(t => (t.PlayerName, t.Key().ToString())));
            SkillUtils.CreateMenu(player, menuItems);
            return true;
        }

        public static void DisableSkill(CCSPlayerController player)
        {
            if (player == null || !player.IsValid) return;

            Break(player.Key());
            SkillUtils.ResetPrintHTML(player);
            SkillUtils.CloseMenu(player);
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

            if (commands.Length == 0 || !uint.TryParse(commands[0], out uint partnerKey))
            {
                playerEvent.PrintToChat($" {ChatColors.Red}{playerEvent.GetTranslation("partner_no_teammates")}");
                return;
            }

            var partner = PlayerManager.GetController(partnerKey);
            if (partner == null || !partner.IsValid || partner.Team != player.Team || partner.Key() == player.Key())
            {
                playerEvent.PrintToChat($" {ChatColors.Red}{playerEvent.GetTranslation("partner_no_teammates")}");
                return;
            }

            Break(player.Key());
            bonds[player.Key()] = new Bond { PartnerKey = partner.Key(), NextHealTick = SkillUtils.Tick + SkillsInfo.GetValue<int>(skillName, "tickCooldown") };
            playerInfo.SkillUsed = true;
            SkillUtils.CloseMenu(player);

            playerEvent.PrintToChat($" {ChatColors.Green}{playerEvent.GetTranslation("partner_player_info", partner.PlayerName)}");

            var partnerEvent = PlayerManager.GetPlayerFromEvent(partner);
            if (partnerEvent != null && partnerEvent.IsValid)
                partnerEvent.PrintToChat($" {ChatColors.Green}{partnerEvent.GetTranslation("partner_teammate_info", player.PlayerName)}");
        }

        public static void OnTick()
        {
            int tick = SkillUtils.Tick;

            if (tick % 32 == 0)
                RefreshMenus();

            if (bonds.IsEmpty) return;
            MoveLinks();
            if (!SkillUtils.IsHudFrame()) return;

            float minDistance = Math.Max(0f, SkillsInfo.GetValue<float>(skillName, "minDistance"));
            float maxDistance = Math.Max(minDistance + 1f, SkillsInfo.GetValue<float>(skillName, "maxDistance"));
            int minHeal = Math.Max(0, SkillsInfo.GetValue<int>(skillName, "minHeal"));
            int maxHeal = Math.Max(minHeal, SkillsInfo.GetValue<int>(skillName, "maxHeal"));
            int cooldown = Math.Max(1, SkillsInfo.GetValue<int>(skillName, "tickCooldown"));
            int repick = (int)(Math.Max(0f, SkillsInfo.GetValue<float>(skillName, "repickTime")) * 64);

            foreach (var (ownerKey, bond) in bonds)
            {
                var owner = PlayerManager.GetController(ownerKey);
                var ownerPawn = owner?.PlayerPawn?.Value;
                if (owner == null || ownerPawn == null || !ownerPawn.IsValid || ownerPawn.LifeState != (byte)LifeState_t.LIFE_ALIVE)
                {
                    HideLink(bond);
                    continue;
                }

                var ownerInfo = PlayerManager.GetPlayer(owner);
                if (ownerInfo == null || ownerInfo.Skill != skillName) continue;

                var partner = PlayerManager.GetController(bond.PartnerKey);
                var partnerPawn = partner?.PlayerPawn?.Value;
                bool partnerAlive = partner != null && partner.Team == owner.Team
                    && partnerPawn != null && partnerPawn.IsValid && partnerPawn.LifeState == (byte)LifeState_t.LIFE_ALIVE;

                if (partnerAlive)
                    bond.RepickTick = 0;
                else if (bond.RepickTick == 0)
                    bond.RepickTick = tick + repick;
                else if (tick >= bond.RepickTick && OpenPicker(owner))
                {
                    Break(ownerKey);
                    ownerInfo.SkillUsed = false;
                    SkillUtils.ResetPrintHTML(owner);
                    continue;
                }

                int level = 0;
                float distance = float.MaxValue;
                if (partnerAlive && ownerPawn.AbsOrigin != null && partnerPawn!.AbsOrigin != null)
                {
                    distance = ownerPawn.AbsOrigin.Distance(partnerPawn.AbsOrigin);
                    level = LevelFor(distance, minDistance, maxDistance);
                }

                if (level > 0) ShowLink(bond, ownerKey, ownerPawn, partnerPawn!, owner.Team);
                else if (distance > maxDistance + LinkSlack) HideLink(bond);

                string name = partner == null ? "?" : WebUtility.HtmlEncode(partner.PlayerName);
                string color = level >= 4 ? "#3ad15a" : level >= 2 ? "#f2c94c" : level >= 1 ? "#ff8a3d" : "#7a7a7a";
                ownerInfo.PrintHTML = partnerAlive
                    ? $"{name}: <font color='{color}'>{bars[level]}</font>"
                    : $"<font color='#7a7a7a'>{(tick < bond.RepickTick ? owner.GetTranslation("partner_dead_info", (bond.RepickTick - tick + 63) / 64) : owner.GetTranslation("partner_no_teammates"))}</font>";

                if (level == 0)
                {
                    bond.NextHealTick = tick + cooldown;
                    continue;
                }

                if (tick < bond.NextHealTick) continue;
                bond.NextHealTick = tick + cooldown;

                int heal = minHeal + (level - 1) * (maxHeal - minHeal) / (Levels - 1);
                if (heal <= 0) continue;

                SkillUtils.AddHealth(ownerPawn, heal);
                SkillUtils.AddHealth(partnerPawn, heal);
            }
        }

        private static int LevelFor(float distance, float minDistance, float maxDistance)
        {
            if (distance > maxDistance) return 0;
            if (distance <= minDistance) return Levels;

            float fraction = (distance - minDistance) / (maxDistance - minDistance);
            return Math.Clamp(Levels - (int)(fraction * Levels), 1, Levels);
        }

        private static void RefreshMenus()
        {
            foreach (var player in PlayerManager.GetTickPlayers())
            {
                var playerInfo = PlayerManager.GetPlayer(player);
                if (playerInfo == null || playerInfo.Skill != skillName) continue;
                if (!SkillUtils.HasMenu(player)) continue;

                var teammates = SkillUtils.GetSelectableTeammates(player);
                ConcurrentBag<(string, string)> menuItems = new(teammates.Select(t => (t.PlayerName, t.Key().ToString())));
                SkillUtils.UpdateMenu(player, menuItems);
            }
        }

        public class SkillConfig(Skills skill = skillName, bool active = true, CsTeam onlyTeam = CsTeam.None, bool disableOnFreezeTime = false, bool needsTeammates = true, string requiredPermission = "", float? hudDuration = null, float? descriptionHudDuration = null, int maxPerServer = -1, Rarity rarity = Rarity.Uncommon, float minDistance = 75f, float maxDistance = 450f, int minHeal = 1, int maxHeal = 5, int tickCooldown = 64, float repickTime = 5f) : SkillsInfo.DefaultSkillInfo(skill, active, onlyTeam, disableOnFreezeTime, needsTeammates, requiredPermission, hudDuration, descriptionHudDuration, maxPerServer, rarity)
        {
            public float MinDistance { get; set; } = minDistance;
            public float MaxDistance { get; set; } = maxDistance;
            public int MinHeal { get; set; } = minHeal;
            public int MaxHeal { get; set; } = maxHeal;
            public int TickCooldown { get; set; } = tickCooldown;
            public float RepickTime { get; set; } = repickTime;
        }
    }
}
