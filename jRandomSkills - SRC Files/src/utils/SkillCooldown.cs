using CounterStrikeSharp.API.Core;
using src.player;

namespace src.utils
{
    public class SkillCooldown
    {
        public bool CanUse { get; set; }
        public DateTime Cooldown { get; set; }

        public void UpdateHud(CCSPlayerController player, Skills skill)
        {
            double left = (Cooldown.AddSeconds(SkillsInfo.GetValue<float>(skill, "cooldown")) - DateTime.Now).TotalSeconds;
            int seconds = Math.Max((int)Math.Ceiling(left), 0);

            if (seconds == 0 && !CanUse)
            {
                CanUse = true;
                SkillSounds.Ready(player, skill);
            }

            var playerInfo = PlayerManager.GetPlayer(player);
            if (playerInfo == null) return;

            playerInfo.PrintHTML = seconds == 0 ? null : $"{player.GetTranslation("hud_info", $"<font color='#FF0000'>{seconds}</font>")}";
        }
    }
}
