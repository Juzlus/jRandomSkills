using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Utils;

namespace src.utils
{
    public static class WorkshopEffects
    {
        private const float fadeOutSeconds = .6f;
        private const float burstSeconds = 2f;
        private const int strengthControlPoint = 3;
        private const string soundEvents = "soundevents/soundevents_jrandomskills.vsndevts";

        private static readonly string[] particles =
        [
            "airstrike_aim", "airstrike", "magnetic", "gravity", "frozen", "breach", "storm", "firerain", "heal", "heal_chicken", "toxic",
            "blink", "blink_in", "dash", "dash_ring", "heal_tick", "phoenix", "second_life", "emp", "shield_break", "soul", "knife_smoke", "rope",
            "aura_shield", "aura_godmode", "aura_zombie", "aura_jester", "aura_adrenaline", "aura_berserker", "aura_punisher", "aura_regeneration", "aura_jetpack", "aura_push", "aura_poison",
            "deathbomb", "bond",
        ];

        private static readonly string[] models =
        [
            "barricade", "holy_grenade", "baseball", "grapple_hook", "barrel", "bunny_ears", "jester_hat", "turtle_shell", "astronaut_helmet", "astronaut_helmet_mask", "headlamp", "headlamp_lit", "jetpack", "money", "camera", "headcrab", "animset_ct",
        ];

        private static readonly string[] postProcessings =
        [
            "black-white", "blur", "negative", "spectate-eye",
        ];

        private static bool precached;

        private static bool Enabled => PanoramaHud.Enabled && Config.LoadedConfig.PanoramaHud!.SkillEffects;

        public static bool Ready => precached && Enabled;

        public static string Particle(string name) => $"particles/custom_game/jrandomskills/{name}.vpcf";

        public static string Model(string name) => $"models/custom_game/jrandomskills/{name}.vmdl";

        public static string ModelOr(string name, string stock) => Ready ? Model(name) : stock;

        public static string SoundOr(string name, string stock) => Ready ? $"jrs.{name}" : stock;

        public static string PostProcessing(string name) => $"lighting/postprocessing/effects/jrandomskills/{name}.vpost";

        public static void Precache(ResourceManifest manifest)
        {
            precached = Enabled;
            if (!precached) return;

            manifest.AddResource(soundEvents);
            foreach (var name in particles)
                manifest.AddResource(Particle(name));

            foreach (var name in models)
                manifest.AddResource(Model(name));

            foreach (var name in postProcessings)
                manifest.AddResource(PostProcessing(name));
        }

        public static uint? Show(string name, Vector position, float radius, float seconds)
        {
            return Spawn(name, position, EntityManager.SystemOwnerIndex, particle => SetControlPoint(particle, 1, radius, seconds));
        }

        public static void Burst(string name, Vector? position, string? sound = null)
        {
            if (!Ready || position == null) return;
            if (sound != null) SkillSounds.EmitAt(position, $"jrs.{sound}", Config.LoadedConfig.TeleportSoundVolume);
            if (Spawn(name, position, EntityManager.SystemOwnerIndex) is { } index)
                EntityManager.ScheduleAutoDestroy(index, burstSeconds);
        }

        public static void Blink(Vector? from, Vector? to, string? sound = "blink")
        {
            Burst("blink", from, sound);
            Burst("blink_in", to, sound);
        }

        public static uint? Attach(string name, CBaseEntity target, uint ownerKey, float radius = 0f, float strength = 1f, string? attachment = null)
        {
            if (!Ready || target.AbsOrigin == null) return null;

            return Follow(target, Spawn(name, target.AbsOrigin, ownerKey, particle =>
            {
                if (radius > 0) SetControlPoint(particle, 1, radius, 0f);
                else SetControlPoint(particle, strengthControlPoint, strength, 0f);
            }), attachment);
        }

        public static void Trail(string name, CBaseEntity target, uint ownerKey)
        {
            if (Attach(name, target, ownerKey) is { } index)
                EntityManager.ScheduleAutoDestroy(index, burstSeconds);
        }

        public static void Area(string name, Vector? position, float radius)
        {
            if (Ready && position != null && Show(name, position, radius, 0f) is { } index)
                EntityManager.ScheduleAutoDestroy(index, burstSeconds);
        }

        public static uint? Line(string name, CBaseEntity holder, Vector end, uint ownerKey)
        {
            return holder.AbsOrigin == null ? null
                : Follow(holder, Spawn(name, holder.AbsOrigin, ownerKey, particle => SetControlPoint(particle, 1, end.X, end.Y, end.Z)));
        }

        private static uint? Follow(CBaseEntity target, uint? index, string? attachment = null)
        {
            if (index == null || Find(index.Value) is not { } particle) return index;

            particle.AcceptInput("SetParent", target, null, "!activator");
            if (attachment != null) particle.AcceptInput("SetParentAttachment", target, null, attachment);
            return index;
        }

        public static void SetStrength(uint index, float strength) => Change(index, strengthControlPoint, strength, 0f);

        public static void MoveEnd(uint index, float x, float y, float z) => Change(index, 1, x, y, z);

        private static void Change(uint index, int controlPoint, float x, float y, float z = 0f)
        {
            var particle = Find(index);
            if (particle == null) return;

            SetControlPoint(particle, controlPoint, x, y, z);
            NetStateFast.Changed(particle, "CParticleSystem", "m_vServerControlPoints");
        }

        public static void Move(uint index, Vector position)
        {
            Find(index)?.Teleport(position);
        }

        public static void Hide(uint index)
        {
            Find(index)?.AcceptInput("StopPlayEndCap");
            EntityManager.DestroyEntity(index, fadeOutSeconds, false);
        }

        private static CParticleSystem? Find(uint index)
        {
            var particle = Utilities.GetEntityFromIndex<CParticleSystem>((int)index);
            return particle != null && particle.IsValid && particle.DesignerName == "info_particle_system" ? particle : null;
        }

        private static void SetControlPoint(CParticleSystem particle, int controlPoint, float x, float y, float z = 0f)
        {
            var value = new Vector(particle.Handle + Schema.GetSchemaOffset("CParticleSystem", "m_vServerControlPoints"));
            value.X = x;
            value.Y = y;
            value.Z = z;
            particle.ServerControlPointAssignments[0] = (byte)controlPoint;
        }

        private static uint? Spawn(string name, Vector position, uint ownerKey, Action<CParticleSystem>? setup = null)
        {
            if (EntityManager.OverBudget()) return null;

            var particle = Utilities.CreateEntityByName<CParticleSystem>("info_particle_system");
            if (particle == null || !particle.IsValid) return null;

            particle.EffectName = Particle(name);
            particle.StartActive = true;
            particle.Teleport(position);
            setup?.Invoke(particle);

            particle.DispatchSpawn();
            EntityManager.RegisterEntity(particle.Index, ownerKey, "workshop_effect");
            return particle.Index;
        }

        public static uint? Volume(string effect, CCSPlayerPawn target, uint ownerIndex, string targetName, float fadeTime = .25f, float minExposure = .5f, float maxExposure = 2f, bool exposure = true)
        {
            if (!target.IsValid || target.AbsOrigin == null || EntityManager.OverBudget()) return null;

            var volume = Utilities.CreateEntityByName<CPostProcessingVolume>("post_processing_volume");
            if (volume == null || !volume.IsValid || volume.Entity == null) return null;

            var keys = new CEntityKeyValues();
            try
            {
                keys.SetString("targetname", targetName);
                keys.SetString("postprocessing", effect);
                keys.SetBool("master", true);
                keys.SetFloat("fadetime", fadeTime);
                keys.SetBool("enableexposure", exposure);
                if (exposure)
                {
                    keys.SetFloat("minexposure", minExposure);
                    keys.SetFloat("maxexposure", maxExposure);
                    keys.SetFloat("exposurespeedup", 1f);
                    keys.SetFloat("exposurespeeddown", 1f);
                }
                keys.SetBool("startdisabled", false);
                keys.SetInt("spawnflags", 4097);
                keys.SetVector("origin", target.AbsOrigin);

                volume.DispatchSpawn(keys);
            }
            finally
            {
                keys.Dispose();
            }

            if (!volume.IsValid) return null;

            volume.AcceptInput("SetParent", target, null, "!activator");
            EntityManager.RegisterExisting(volume, ownerIndex, "post_processing_volume");
            return volume.Index;
        }
    }
}
