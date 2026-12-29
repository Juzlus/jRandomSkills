using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.UserMessages;
using CounterStrikeSharp.API.Modules.Utils;
using src.player;

namespace src.utils
{
    public static class SkillSounds
    {
        private const int maxStarting = 64;
        private const float shortestReadyCooldown = 5f;

        private static readonly byte[] volumeParameter = [0xE9, 0x54, 0x60, 0xBD, 8, 4, 0];
        private static readonly byte[] positionParameter = [0x4D, 0xCE, 0x7C, 0x5A, 10, 12, 0];

        private static readonly Dictionary<string, float> fullVolumes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["jrs.curse_cast"] = .7f,
            ["jrs.curse_lift"] = .5f,
            ["jrs.dash"] = .6f,
            ["jrs.air_jump"] = .4f,
            ["jrs.hook"] = .5f,
            ["jrs.rewind_mark"] = .5f,
            ["jrs.rewind_cancel"] = .5f,
            ["jrs.tripwire"] = .5f,
            ["jrs.jester_on"] = .5f,
            ["jrs.jester_off"] = .5f,
            ["jrs.thunder"] = .5f,
            ["jrs.blink"] = .5f,
            ["jrs.ready"] = .7f,
            ["jrs.blocked"] = .7f,
            ["BaseCombatCharacter.AmmoPickup"] = 1f,
            ["c4.disarmstart"] = .7f,
            ["Default.WalkJump"] = .1f,
            ["FX_RicochetSound.Ricochet_Legacy"] = .3f,
            ["Healthshot.Success"] = .6f,
            ["Player.DamageBody.Victim"] = 1.5f,
            ["UI.ArmsRace.FinalKill_Tone"] = .3f,
            ["UIPanorama.container_sticker_reveal"] = .8f,
            ["UIPanorama.container_weapon_ticker"] = .4f,
            ["UIPanorama.generic_button_press"] = .3f,
            ["UIPanorama.sidemenu_select"] = .2f,
            ["Weapon_Knife.Hit.Heavy.Flesh"] = .9f,
            ["Weapon_Taser.ChargeReady"] = .3f,
            ["Weapon_Taser.Single"] = .35f,
        };

        private static readonly Dictionary<uint, byte[]> starting = [];
        private static readonly Dictionary<uint, int> lastBlocked = [];

        public static void EmitAt(Vector position, string soundEvent, float volume)
        {
            var world = Utilities.GetEntityFromIndex<CBaseEntity>(0);
            if (world != null)
                Emit(world, soundEvent, volume, null, [.. positionParameter, .. BitConverter.GetBytes(position.X), .. BitConverter.GetBytes(position.Y), .. BitConverter.GetBytes(position.Z)]);
        }

        public static void Emit(CBaseEntity source, string soundEvent, float volume, RecipientFilter? listeners = null, byte[]? position = null)
        {
            if (volume <= 0f) return;

            if (listeners == null)
            {
                listeners = [];
                listeners.AddAllPlayers();
            }

            uint guid = Convert.ToUInt32(source.EmitSound(soundEvent, listeners));
            if (!fullVolumes.TryGetValue(soundEvent, out float fullVolume))
            {
                if (volume == 1f && position == null) return;
                fullVolume = 1f;
            }

            if (starting.Count >= maxStarting) starting.Clear();
            starting[guid] = [.. position ?? [], .. volumeParameter, .. BitConverter.GetBytes(fullVolume * volume)];
        }

        public static void Ready(CCSPlayerController player, Skills skill)
        {
            if (player.IsAlive() && SkillsInfo.GetValue<float>(skill, "cooldown") >= shortestReadyCooldown)
                SkillUtils.EmitSoundToPlayer(player, WorkshopEffects.SoundOr("ready", "UIPanorama.generic_button_press"), Config.LoadedConfig.SkillReadySoundVolume);
        }

        public static void Blocked(CCSPlayerController? victim)
        {
            var pawn = victim?.PlayerPawn?.Value;
            if (pawn == null || !pawn.IsValid) return;

            uint key = victim!.Key();
            if (lastBlocked.TryGetValue(key, out int tick) && tick == SkillUtils.Tick) return;
            lastBlocked[key] = SkillUtils.Tick;

            Emit(pawn, WorkshopEffects.SoundOr("blocked", "SolidMetal.BulletImpact"), Config.LoadedConfig.BlockedHitSoundVolume);
        }

        public static void ForgetBlocked(uint playerKey) => lastBlocked.Remove(playerKey);

        public static void ApplyVolume(UserMessage sound)
        {
            if (starting.Count > 0 && starting.Remove(sound.ReadUInt("soundevent_guid"), out var parameters))
                sound.SetBytes("packed_params", [.. sound.ReadBytes("packed_params") ?? [], .. parameters]);
        }
    }
}
