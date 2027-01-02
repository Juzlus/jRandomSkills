using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace src.utils
{
    public static class PlayerCamera
    {
        private static readonly Dictionary<uint, uint> views = [];
        private static readonly HashSet<uint> remoteViewers = [];

        public static IReadOnlyDictionary<uint, uint> Views => views;

        public static HashSet<uint> RemoteViewers => remoteViewers;

        public static bool Any => views.Count > 0;

        public static void Clear()
        {
            views.Clear();
            remoteViewers.Clear();
        }

        public static void Forget(uint playerKey)
        {
            views.Remove(playerKey);
            remoteViewers.Remove(playerKey);
        }

        public static void SetView(uint playerKey, CCSPlayerPawn pawn, uint view, bool custom, bool remote = true)
        {
            if (pawn.CameraServices == null) return;

            pawn.CameraServices.ViewEntity.Raw = view;
            NetStateFast.Changed(pawn, "CBasePlayerPawn", "m_pCameraServices");

            if (!custom)
            {
                Forget(playerKey);
                return;
            }

            views[playerKey] = view;
            if (remote) remoteViewers.Add(playerKey);
        }

        public static CCSCustomPlayerCamera? Create(uint ownerKey, CCSPlayerPawn viewer, CustomCameraMode_t mode, Vector? position = null, QAngle? angles = null)
        {
            var camera = EntityManager.CreateTrackedPlayerCamera(ownerKey);
            if (camera == null) return null;

            camera.Pawn.Raw = viewer.EntityHandle.Raw;
            camera.DispatchSpawn();
            if (position != null || angles != null)
                camera.Teleport(position, angles, null);

            camera.Pawn.Raw = viewer.EntityHandle.Raw;
            camera.CameraMode = mode;
            NetStateFast.Changed(camera, "CCSCustomPlayerCamera", "m_hPawn");
            NetStateFast.Changed(camera, "CCSCustomPlayerCamera", "m_nCameraMode");
            return camera;
        }

        public static void Follow(CCSCustomPlayerCamera camera, CBaseEntity target, float distance, float height = 0f, bool followEyes = true)
        {
            camera.FollowEntity.Raw = target.EntityHandle.Raw;
            camera.CameraOffset.X = -distance;
            camera.CameraOffset.Y = 0f;
            camera.CameraOffset.Z = height;
            camera.FollowEyes = followEyes;
            camera.ClipCameraOffset = true;

            NetStateFast.Changed(camera, "CCSCustomPlayerCamera", "m_hFollowEntity");
            NetStateFast.Changed(camera, "CCSCustomPlayerCamera", "m_vecCameraOffset");
            NetStateFast.Changed(camera, "CCSCustomPlayerCamera", "m_bFollowEyes");
            NetStateFast.Changed(camera, "CCSCustomPlayerCamera", "m_bClipCameraOffset");
        }
    }
}
