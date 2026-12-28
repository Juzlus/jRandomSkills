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

        private static readonly string[] particles =
        [
            "airstrike_aim", "airstrike", "magnetic", "gravity", "frozen", "breach", "storm", "firerain", "heal", "heal_chicken", "toxic",
            "blink", "blink_in", "dash", "phoenix", "second_life", "emp", "shield_break", "soul", "knife_smoke", "rope",
            "aura_shield", "aura_godmode", "aura_zombie", "aura_jester", "aura_adrenaline", "aura_berserker",
        ];

        private static readonly string[] models =
        [
            "barricade", "holy_grenade", "baseball", "grapple_hook", "barrel", "bunny_ears", "jester_hat", "turtle_shell", "animset_ct"
        ];

        private static readonly string[] postProcessings =
        [
            "black-white", "blur", "negative", "spectate-eye"
        ];

        private static bool precached;

        private static bool Enabled => PanoramaHud.Enabled && Config.LoadedConfig.PanoramaHud!.SkillEffects;

        public static bool Ready => precached && Enabled;

        public static string Particle(string name) => $"particles/custom_game/jrandomskills/{name}.vpcf";

        public static string Model(string name) => $"models/custom_game/jrandomskills/{name}.vmdl";

        public static string ModelOr(string name, string stock) => Ready ? Model(name) : stock;

        public static string PostProcessing(string name) => $"lighting/postprocessing/effects/jrandomskills/{name}.vpost";

        public static void Precache(ResourceManifest manifest)
        {
            precached = Enabled;
            if (!precached) return;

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

        public static void Burst(string name, Vector? position)
        {
            if (!Ready || position == null) return;
            if (Spawn(name, position, EntityManager.SystemOwnerIndex) is { } index)
                EntityManager.ScheduleAutoDestroy(index, burstSeconds);
        }

        public static void Blink(Vector? from, Vector? to)
        {
            Burst("blink", from);
            Burst("blink_in", to);
        }

        public static uint? Attach(string name, CBaseEntity target, uint ownerKey, float radius = 0f, float strength = 1f)
        {
            if (!Ready || target.AbsOrigin == null) return null;

            return Follow(target, Spawn(name, target.AbsOrigin, ownerKey, particle =>
            {
                if (radius > 0) SetControlPoint(particle, 1, radius, 0f);
                else SetControlPoint(particle, strengthControlPoint, strength, 0f);
            }));
        }

        public static void Trail(string name, CBaseEntity target, uint ownerKey)
        {
            if (Attach(name, target, ownerKey) is { } index)
                EntityManager.ScheduleAutoDestroy(index, burstSeconds);
        }

        public static uint? Rope(CBaseEntity holder, Vector anchor, uint ownerKey)
        {
            return holder.AbsOrigin == null ? null
                : Follow(holder, Spawn("rope", holder.AbsOrigin, ownerKey, particle => SetControlPoint(particle, 1, anchor.X, anchor.Y, anchor.Z)));
        }

        private static uint? Follow(CBaseEntity target, uint? index)
        {
            if (index != null)
                Find(index.Value)?.AcceptInput("SetParent", target, null, "!activator");
            return index;
        }

        public static void SetStrength(uint index, float strength)
        {
            var particle = Find(index);
            if (particle == null) return;

            SetControlPoint(particle, strengthControlPoint, strength, 0f);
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

        public static uint? Volume(string effect, CCSPlayerPawn target, uint ownerIndex, string targetName, float fadeTime = .25f, float minExposure = .5f, float maxExposure = 2f)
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
                keys.SetBool("enableexposure", true);
                keys.SetFloat("fadetime", fadeTime);
                keys.SetFloat("minexposure", minExposure);
                keys.SetFloat("maxexposure", maxExposure);
                keys.SetFloat("exposurespeedup", 1f);
                keys.SetFloat("exposurespeeddown", 1f);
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
