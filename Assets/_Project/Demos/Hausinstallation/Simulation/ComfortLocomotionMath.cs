using System;

namespace Hausinstallation.Simulation
{
    public readonly struct RoomWalkBounds
    {
        public readonly float MinX;
        public readonly float MaxX;
        public readonly float MinZ;
        public readonly float MaxZ;

        public static readonly RoomWalkBounds DefaultRohbau = new RoomWalkBounds(-1.60f, 1.45f, -1.50f, 1.15f);

        public RoomWalkBounds(float minX, float maxX, float minZ, float maxZ)
        {
            MinX = minX;
            MaxX = maxX;
            MinZ = minZ;
            MaxZ = maxZ;
        }
    }

    public readonly struct SnapTurnEvaluation
    {
        public readonly float DeltaYawDegrees;
        public readonly bool NextArmed;

        public SnapTurnEvaluation(float deltaYawDegrees, bool nextArmed)
        {
            DeltaYawDegrees = deltaYawDegrees;
            NextArmed = nextArmed;
        }
    }

    public readonly struct TeleportEvaluation
    {
        public readonly bool IsValid;
        public readonly float TargetX;
        public readonly float TargetY;
        public readonly float TargetZ;

        public TeleportEvaluation(bool isValid, float targetX, float targetY, float targetZ)
        {
            IsValid = isValid;
            TargetX = targetX;
            TargetY = targetY;
            TargetZ = targetZ;
        }
    }

    /// <summary>
    /// Reine C#-Mathematik für Zero-Motion-Sickness Komfort-Lokomotion auf Standalone-VR-Headsets (Specs.md §2.1 Nr. 2):
    /// - Diskreter Snap-Turn (30°/45°) mit Deadzone-Hysterese (keine künstliche glatte Drehung)
    /// - Parabolischer Boden-Teleport mit Begrenzung auf begehbare Rohbau-Innenmaße
    /// </summary>
    public static class ComfortLocomotionMath
    {
        public const float DefaultSnapStepDegrees = 30f;
        public const float SnapTriggerThreshold = 0.65f;
        public const float SnapResetThreshold = 0.25f;

        public static SnapTurnEvaluation EvaluateSnapTurn(
            float stickAxisX,
            bool isArmed,
            float stepDegrees = DefaultSnapStepDegrees)
        {
            var absX = Math.Abs(stickAxisX);
            if (!isArmed)
            {
                return new SnapTurnEvaluation(0f, absX <= SnapResetThreshold);
            }

            if (absX >= SnapTriggerThreshold)
            {
                var sign = stickAxisX > 0f ? 1f : -1f;
                return new SnapTurnEvaluation(sign * Math.Abs(stepDegrees), nextArmed: false);
            }

            return new SnapTurnEvaluation(0f, nextArmed: true);
        }

        public static (float x, float z) ClampToRoom(float x, float z, RoomWalkBounds bounds)
        {
            var cx = Math.Max(bounds.MinX, Math.Min(bounds.MaxX, x));
            var cz = Math.Max(bounds.MinZ, Math.Min(bounds.MaxZ, z));
            return (cx, cz);
        }

        /// <summary>
        /// Berechnet den Schnittpunkt eines parabolischen VR-Teleport-Bogens (Startgeschwindigkeit v0, Gravitation g)
        /// mit der Rohbau-Estrich-Ebene y = floorY und klemmt ihn sicher in die Raumgrenzen.
        /// </summary>
        public static TeleportEvaluation EvaluateParabolicTeleport(
            float originX,
            float originY,
            float originZ,
            float dirX,
            float dirY,
            float dirZ,
            float floorY,
            RoomWalkBounds bounds,
            float launchSpeed = 5.2f,
            float gravity = 9.81f,
            float maxHorizontalRange = 4.2f)
        {
            var len = (float)Math.Sqrt(dirX * dirX + dirY * dirY + dirZ * dirZ);
            if (len < 1e-4f || gravity <= 0.1f)
                return new TeleportEvaluation(false, originX, floorY, originZ);

            var nx = dirX / len;
            var ny = dirY / len;
            var nz = dirZ / len;

            // Stark nach oben gerichtete Strahlen (Richtung Decke) ablehnen
            if (ny > 0.65f)
                return new TeleportEvaluation(false, originX, floorY, originZ);

            var vy = ny * launchSpeed;
            var dy0 = originY - floorY;
            if (dy0 < -0.1f)
                return new TeleportEvaluation(false, originX, floorY, originZ);

            // y(t) = originY + vy*t - 0.5*g*t^2 = floorY -> 0.5*g*t^2 - vy*t - dy0 = 0
            var disc = vy * vy + 2f * gravity * Math.Max(0f, dy0);
            if (disc < 0f)
                return new TeleportEvaluation(false, originX, floorY, originZ);

            var t = (vy + (float)Math.Sqrt(disc)) / gravity;
            if (t <= 0.02f || t > 2.5f)
                return new TeleportEvaluation(false, originX, floorY, originZ);

            var hitX = originX + nx * launchSpeed * t;
            var hitZ = originZ + nz * launchSpeed * t;

            var horizDist = (float)Math.Sqrt((hitX - originX) * (hitX - originX) + (hitZ - originZ) * (hitZ - originZ));
            if (horizDist > maxHorizontalRange)
                return new TeleportEvaluation(false, originX, floorY, originZ);

            var (clampedX, clampedZ) = ClampToRoom(hitX, hitZ, bounds);
            return new TeleportEvaluation(true, clampedX, floorY, clampedZ);
        }
    }
}
