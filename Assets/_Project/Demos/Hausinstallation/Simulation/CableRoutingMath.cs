using System;
using System.Collections.Generic;

namespace Hausinstallation.Simulation
{
    public readonly struct Vec3
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;

        public Vec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator *(Vec3 a, float s) => new Vec3(a.X * s, a.Y * s, a.Z * s);

        public float Magnitude => (float)Math.Sqrt(X * X + Y * Y + Z * Z);

        public Vec3 Normalized()
        {
            var m = Magnitude;
            return m > 1e-6f ? new Vec3(X / m, Y / m, Z / m) : new Vec3(0f, 0f, 0f);
        }

        public static float Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static Vec3 Cross(Vec3 a, Vec3 b) => new Vec3(
            a.Y * b.Z - a.Z * b.Y,
            a.Z * b.X - a.X * b.Z,
            a.X * b.Y - a.Y * b.X);
    }

    public enum InstallationZoneKind
    {
        OutsideStandardZone,
        UpperHorizontalZone,  // DIN 18015-3: 15-45 cm unter fertiger Decke (Vorzugsmaß 30 cm)
        LowerHorizontalZone,  // DIN 18015-3: 15-45 cm über fertigem Fußboden (Vorzugsmaß 30 cm)
        MiddleSwitchZone      // DIN 18015-3: 90-120 cm über Fußboden (Schalter-Vorzugsmaß 105 cm)
    }

    /// <summary>
    /// Reine Mathematik für DIN-18015-3-Installationszonen und orthogonale NYM-J-Kabelverlegung
    /// mit normgerechtem Biegeradius (mind. 4x Außendurchmesser ≈ 4 cm für NYM-J).
    /// </summary>
    public static class CableRoutingMath
    {
        public const float StandardSocketHeightMeters = 0.30f;
        public const float StandardSwitchHeightMeters = 1.05f;
        public const float UpperZoneDropFromCeilingMeters = 0.30f;
        public const float MinNymBendRadiusMeters = 0.04f;

        /// <summary>
        /// Klassifiziert eine Einbauhöhe über dem Boden anhand von DIN 18015-3.
        /// </summary>
        public static InstallationZoneKind ClassifyHeightOnWall(float heightAboveFloorMeters, float roomHeightMeters = 2.50f)
        {
            if (heightAboveFloorMeters >= 0.15f && heightAboveFloorMeters <= 0.45f)
                return InstallationZoneKind.LowerHorizontalZone;

            if (heightAboveFloorMeters >= 0.90f && heightAboveFloorMeters <= 1.20f)
                return InstallationZoneKind.MiddleSwitchZone;

            var belowCeiling = roomHeightMeters - heightAboveFloorMeters;
            if (belowCeiling >= 0.15f && belowCeiling <= 0.45f)
                return InstallationZoneKind.UpperHorizontalZone;

            return InstallationZoneKind.OutsideStandardZone;
        }

        /// <summary>
        /// Erzeugt eine orthogonale (waagerecht/senkrechte) Leitungsführung auf einer Wandebene nach DIN 18015
        /// inklusive abgerundeter 90°-Bögen gemäß Biegeradius.
        /// </summary>
        public static List<Vec3> BuildOrthogonalWallRoute(
            Vec3 start,
            Vec3 end,
            Vec3 wallNormal,
            bool horizontalFirst = true,
            float wallOffsetMeters = 0.008f,
            float bendRadiusMeters = MinNymBendRadiusMeters,
            int arcSegments = 4)
        {
            var n = wallNormal.Normalized();
            if (n.Magnitude < 0.5f)
                n = new Vec3(0f, 0f, -1f);

            var up = new Vec3(0f, 1f, 0f);
            var right = Vec3.Cross(up, n).Normalized();
            if (right.Magnitude < 0.5f)
                right = new Vec3(1f, 0f, 0f);

            var offset = n * wallOffsetMeters;
            var p0 = start + offset;
            var p2 = end + offset;

            var delta = p2 - p0;
            var dx = Vec3.Dot(delta, right);
            var dy = delta.Y;

            // Praktisch schon rein waagerecht oder rein senkrecht -> gerade Linie
            if (Math.Abs(dx) < 0.015f || Math.Abs(dy) < 0.015f)
                return new List<Vec3> { p0, p2 };

            var corner = horizontalFirst
                ? p0 + right * dx
                : new Vec3(p0.X, p2.Y, p0.Z);

            var r = Math.Min(bendRadiusMeters, Math.Min(Math.Abs(dx), Math.Abs(dy)) * 0.45f);
            if (r < 0.005f || arcSegments <= 0)
                return new List<Vec3> { p0, corner, p2 };

            var dirIn = (corner - p0).Normalized();
            var dirOut = (p2 - corner).Normalized();
            var arcStart = corner - dirIn * r;
            var arcEnd = corner + dirOut * r;

            var route = new List<Vec3>(arcSegments + 3) { p0 };
            for (var i = 0; i <= arcSegments; i++)
            {
                var t = (float)i / arcSegments;
                var omt = 1f - t;
                // Quadratische Bezier-Rundung in der Ecke (glatter Biegeradius)
                var pt = arcStart * (omt * omt) + corner * (2f * omt * t) + arcEnd * (t * t);
                route.Add(pt);
            }
            route.Add(p2);
            return route;
        }

        /// <summary>
        /// Prüft, ob ein frei gezogenes Wandkabel-Segment annähernd waagerecht oder senkrecht (DIN 18015) verläuft.
        /// </summary>
        public static bool IsSegmentDin18015Orthogonal(Vec3 a, Vec3 b, Vec3 wallNormal, float maxAngleDeviationDegrees = 12f)
        {
            var delta = b - a;
            var n = wallNormal.Normalized();
            var projected = delta - n * Vec3.Dot(delta, n);
            var len = projected.Magnitude;
            if (len < 0.02f)
                return true;

            var cosVertical = Math.Abs(projected.Y) / len;
            var angleFromVerticalDeg = (float)(Math.Acos(Math.Min(1f, cosVertical)) * (180.0 / Math.PI));
            var angleFromHorizontalDeg = Math.Abs(90f - angleFromVerticalDeg);

            return angleFromVerticalDeg <= maxAngleDeviationDegrees ||
                   angleFromHorizontalDeg <= maxAngleDeviationDegrees;
        }
    }
}
