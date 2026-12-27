using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Utils;

namespace src.utils
{
    public static class PlayerAura
    {
        private const string hatAttachment = "clip_limit";
        private const string backAttachment = "c4";
        private const string backModel = "turtle_shell";
        private const float strengthStep = .1f;

        private sealed class Worn
        {
            public required uint Index { get; init; }
            public required uint PawnIndex { get; init; }
            public required uint PawnRaw { get; init; }
            public required bool IsHat { get; init; }
            public float Strength { get; set; }
        }

        private static readonly Dictionary<(uint Key, string Name), Worn> worn = [];
        private static readonly List<(uint Key, string Name)> finished = [];

        public static bool Any => worn.Count > 0;

        public static void Set(CCSPlayerController? player, string name, bool shown, float strength = 1f)
        {
            if (player == null || !player.IsValid) return;

            uint key = player.Key();
            var pawn = player.PlayerPawn?.Value;
            bool alive = pawn != null && pawn.IsValid && pawn.LifeState == (byte)LifeState_t.LIFE_ALIVE;
            bool known = worn.TryGetValue((key, name), out var current);

            if (known && (!shown || !alive || current!.PawnRaw != pawn!.EntityHandle.Raw))
            {
                Remove((key, name));
                known = false;
            }

            if (!shown || !alive || !WorkshopEffects.Ready) return;

            if (known)
            {
                if (!current!.IsHat && MathF.Abs(current.Strength - strength) >= strengthStep)
                {
                    current.Strength = strength;
                    WorkshopEffects.SetStrength(current.Index, strength);
                }
                return;
            }

            bool isHat = !name.StartsWith("aura_");
            uint? index = isHat ? SpawnHat(name, pawn!, key) : WorkshopEffects.Attach(name, pawn!, key, strength: strength);
            if (index == null) return;

            worn[(key, name)] = new Worn { Index = index.Value, PawnIndex = pawn!.Index, PawnRaw = pawn.EntityHandle.Raw, IsHat = isHat, Strength = strength };
            src.player.Event.EnableTransmit();
        }

        private static uint? SpawnHat(string name, CCSPlayerPawn pawn, uint ownerKey)
        {
            var hat = EntityManager.CreateTrackedDynamicProp(ownerKey, "prop_dynamic_override", "hat");
            if (hat == null || !hat.IsValid) return null;

            using (var keys = new CEntityKeyValues())
            {
                keys.SetString("model", WorkshopEffects.Model(name));
                keys.SetInt("spawnflags", 256);
                if (pawn.AbsOrigin != null) keys.SetVector("origin", pawn.AbsOrigin);
                hat.DispatchSpawn(keys);
            }

            if (!hat.IsValid) return null;
            hat.AcceptInput("SetParent", pawn, null, "!activator");
            hat.AcceptInput("SetParentAttachment", pawn, null, name == backModel ? backAttachment : hatAttachment);
            return hat.Index;
        }

        public static void OnTick()
        {
            if (worn.Count == 0) return;

            finished.Clear();
            foreach (var (id, aura) in worn)
            {
                var pawn = Utilities.GetEntityFromIndex<CCSPlayerPawn>((int)aura.PawnIndex);
                if (pawn == null || !pawn.IsValid || pawn.EntityHandle.Raw != aura.PawnRaw || pawn.LifeState != (byte)LifeState_t.LIFE_ALIVE)
                    finished.Add(id);
            }

            foreach (var id in finished)
                Remove(id);
        }

        public static void Clear()
        {
            worn.Clear();
        }

        private static void Remove((uint Key, string Name) id)
        {
            if (!worn.Remove(id, out var aura)) return;

            if (aura.IsHat) EntityManager.DestroyEntity(aura.Index);
            else WorkshopEffects.Hide(aura.Index);
        }

        public static void CheckTransmit(TransmitList infoList)
        {
            foreach (var (info, player) in infoList)
            {
                if (player == null || !player.IsValid) continue;

                uint ownView = 0;
                var viewer = player.Pawn.Value;
                if (viewer != null && viewer.IsValid)
                {
                    if (viewer.CameraServices?.ViewEntity.IsValid == true)
                        ownView = 0;
                    else if (player.PawnIsAlive)
                        ownView = viewer.Index;
                    else if (viewer.ObserverServices is { } services && (ObserverMode_t)services.ObserverMode == ObserverMode_t.OBS_MODE_IN_EYE)
                        ownView = services.ObserverTarget.Value?.Index ?? 0;
                }

                foreach (var aura in worn.Values)
                    if ((aura.PawnIndex == ownView && !aura.IsHat) || !info.TransmitEntities.Contains(aura.PawnIndex))
                        SkillUtils.HideTransmit(info, aura.Index);
            }
        }
    }
}
