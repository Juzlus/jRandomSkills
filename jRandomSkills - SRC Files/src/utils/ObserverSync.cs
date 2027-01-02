using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

namespace src.utils
{
    public static class ObserverSync
    {
        private const uint NoEntity = 0xFFFFFFFF;

        private static readonly Dictionary<uint, uint> sharedViews = [];
        private static readonly List<uint> ended = [];

        public static void Clear()
        {
            sharedViews.Clear();
        }

        public static void Forget(uint playerKey)
        {
            sharedViews.Remove(playerKey);
        }

        public static void OnTick()
        {
            if (PlayerCamera.Any) HideRemoteViewersFromRadar();
            if (SkillUtils.Tick % 8 != 0) return;

            if (PlayerCamera.Any || sharedViews.Count > 0) ShareViews(SkillUtils.GetFirstPersonObservers());
        }

        private static void HideRemoteViewersFromRadar()
        {
            foreach (uint key in PlayerCamera.RemoteViewers)
            {
                var pawn = PlayerManager.GetController(key)?.PlayerPawn?.Value;
                if (pawn == null || !pawn.IsValid) continue;

                pawn.EntitySpottedState.Spotted = false;
                pawn.EntitySpottedState.SpottedByMask[0] = 0;
                pawn.EntitySpottedState.SpottedByMask[1] = 0;
            }
        }

        private static void ShareViews(Dictionary<uint, (CCSPlayerController Viewer, uint TargetKey)> observers)
        {
            ended.Clear();
            foreach (uint key in sharedViews.Keys)
                if (!observers.TryGetValue(key, out var entry) || !PlayerCamera.Views.ContainsKey(entry.TargetKey)) ended.Add(key);

            foreach (uint key in ended)
            {
                sharedViews.Remove(key);
                SetView(PlayerManager.GetController(key)?.Pawn.Value, NoEntity);
            }

            foreach (var (key, (viewer, targetKey)) in observers)
            {
                if (!PlayerCamera.Views.TryGetValue(targetKey, out uint view)) continue;
                if (sharedViews.TryGetValue(key, out uint shown) && shown == view) continue;

                sharedViews[key] = view;
                SetView(viewer.Pawn.Value, view);
            }
        }

        private static void SetView(CBasePlayerPawn? pawn, uint view)
        {
            if (pawn == null || !pawn.IsValid || pawn.CameraServices == null) return;

            pawn.CameraServices.ViewEntity.Raw = view;
            SkillUtils.ForceStateChanged(pawn, "CBasePlayerPawn", "m_pCameraServices");
        }
    }
}
