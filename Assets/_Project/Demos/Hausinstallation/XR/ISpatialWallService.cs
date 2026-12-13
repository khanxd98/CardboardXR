using System;
using Hausinstallation.Simulation;
using UnityEngine;

namespace Hausinstallation.XR
{
    public enum SurfaceCategory
    {
        Unknown,
        Wall,
        Ceiling,
        Floor
    }

    public enum SpatialRoomMode
    {
        PassthroughAR,
        VirtualRohbauVR
    }

    public readonly struct WallHitInfo
    {
        public readonly Vector3 Position;
        public readonly Vector3 Normal;
        public readonly SurfaceCategory Category;
        public readonly bool IsRealWorldSurface;
        public readonly float HeightAboveFloor;
        public readonly Collider HitCollider;

        public WallHitInfo(
            Vector3 position,
            Vector3 normal,
            SurfaceCategory category,
            bool isRealWorldSurface,
            float heightAboveFloor,
            Collider hitCollider = null)
        {
            Position = position;
            Normal = normal;
            Category = category;
            IsRealWorldSurface = isRealWorldSurface;
            HeightAboveFloor = heightAboveFloor;
            HitCollider = hitCollider;
        }
    }

    /// <summary>
    /// Plattformunabhängige Raum- und Wandoberflächen-Schnittstelle für iOS LiDAR,
    /// Android ARCore, Standalone OpenXR (Quest 3 Scene Mesh / Rohbau-VR) und den Editor.
    /// </summary>
    public interface ISpatialWallService
    {
        bool SupportsLiDARMesh { get; }
        bool IsOcclusionActive { get; }
        bool IsPassthroughActive { get; }
        SpatialRoomMode RoomMode { get; }
        LiDarMeshPolicy ActiveMeshPolicy { get; }
        float EstimatedFloorY { get; }
        float EstimatedRoomHeight { get; }
        Transform RoomSpaceRoot { get; }

        event Action<SpatialRoomMode> RoomModeChanged;

        /// <summary>Raycastet gegen erkannte reale Wände/Decken (LiDAR/AR-Planes) oder virtuelle Rohbauwände.</summary>
        bool TryRaycastSurface(Ray ray, float maxDistance, out WallHitInfo hit);

        /// <summary>Erzeugt einen räumlich stabilen Anker für ein installiertes Elektrobauteil.</summary>
        Transform CreateSpatialAnchor(Vector3 position, Quaternion rotation, string debugName);

        /// <summary>Schaltet zwischen realer Passthrough-Wand und virtuellem VR-Rohbau-Raum um.</summary>
        void SetRoomMode(SpatialRoomMode mode);

        /// <summary>
        /// Pausiert rechenintensives LiDAR-/Plane-Refinement (z. B. während der 3,5x Klemmen-Lupe),
        /// um Hitze und Akkuverbrauch im Smartphone-Headset gering zu halten.
        /// </summary>
        void SetMeshScanningPaused(bool paused);

        /// <summary>
        /// Wendet die vom 4-stufigen Thermal Governor vorgegebene LiDAR-Mesh-Strategie an
        /// (Aktiv, alle 2 s gedrosselt, oder komplett pausiert bei Erhalt des vorhandenen Wandmesh).
        /// </summary>
        void ApplyThermalMeshPolicy(LiDarMeshPolicy policy);
    }
}
