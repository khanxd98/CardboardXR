using System.Collections.Generic;
using Hausinstallation.Simulation;
using UnityEngine;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Erzeugt leichte, mobile-optimierte 3D-Rohrmeshes (NYM-J-Mantelleitungen und Einzeladern)
    /// ohne externe Spline-Paket-Abhängigkeit.
    /// </summary>
    public static class CableMeshBuilder
    {
        public static Color GetUnityColor(WireColor color)
        {
            switch (color)
            {
                case WireColor.Brown: return new Color(0.45f, 0.22f, 0.08f);
                case WireColor.Black: return new Color(0.10f, 0.10f, 0.12f);
                case WireColor.Grey: return new Color(0.58f, 0.60f, 0.63f);
                case WireColor.Blue: return new Color(0.10f, 0.42f, 0.90f);
                case WireColor.GreenYellow: return new Color(0.55f, 0.85f, 0.12f);
                default: return Color.white;
            }
        }

        public static Vector3 ToUnity(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
        public static Vec3 ToSim(Vector3 v) => new Vec3(v.x, v.y, v.z);

        /// <summary>
        /// Erzeugt eine glatte 3D-Bogenkurve (kubische Bezier-Kurve) für Einzeladern in der Klemmen-Lupe.
        /// </summary>
        public static List<Vector3> SampleWireCurve(Vector3 start, Vector3 end, Vector3 liftDirection, float archHeight = 0.045f, int segments = 12)
        {
            var pts = new List<Vector3>(segments + 1);
            var lift = liftDirection.sqrMagnitude > 1e-4f ? liftDirection.normalized * archHeight : Vector3.up * archHeight;
            var p1 = Vector3.Lerp(start, end, 0.3f) + lift;
            var p2 = Vector3.Lerp(start, end, 0.7f) + lift;

            for (var i = 0; i <= segments; i++)
            {
                var t = (float)i / segments;
                var omt = 1f - t;
                var pt = omt * omt * omt * start +
                         3f * omt * omt * t * p1 +
                         3f * omt * t * t * p2 +
                         t * t * t * end;
                pts.Add(pt);
            }
            return pts;
        }

        /// <summary>
        /// Generiert ein geschlossenes 3D-Tube-Mesh entlang einer Punktliste.
        /// </summary>
        public static Mesh BuildTubeMesh(IReadOnlyList<Vector3> points, float radius, int radialSegments = 6, Mesh targetMesh = null)
        {
            var mesh = targetMesh != null ? targetMesh : new Mesh { name = "CableTube" };
            mesh.Clear();

            if (points == null || points.Count < 2)
                return mesh;

            var ringCount = points.Count;
            var vertCount = ringCount * radialSegments;
            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var triangles = new int[(ringCount - 1) * radialSegments * 6];

            var accumulatedLen = 0f;
            var prevUp = Vector3.up;

            for (var i = 0; i < ringCount; i++)
            {
                if (i > 0)
                    accumulatedLen += Vector3.Distance(points[i - 1], points[i]);

                Vector3 forward;
                if (i == 0)
                    forward = (points[1] - points[0]).normalized;
                else if (i == ringCount - 1)
                    forward = (points[i] - points[i - 1]).normalized;
                else
                    forward = (points[i + 1] - points[i - 1]).normalized;

                if (forward.sqrMagnitude < 1e-6f)
                    forward = Vector3.forward;

                var right = Vector3.Cross(prevUp, forward);
                if (right.sqrMagnitude < 1e-5f)
                    right = Vector3.Cross(Vector3.right, forward);
                right.Normalize();
                var up = Vector3.Cross(forward, right).normalized;
                prevUp = up;

                for (var s = 0; s < radialSegments; s++)
                {
                    var angle = (s / (float)radialSegments) * Mathf.PI * 2f;
                    var dir = Mathf.Cos(angle) * right + Mathf.Sin(angle) * up;
                    var idx = i * radialSegments + s;
                    vertices[idx] = points[i] + dir * radius;
                    normals[idx] = dir;
                    uvs[idx] = new Vector2(s / (float)radialSegments, accumulatedLen * 12f);
                }
            }

            var tri = 0;
            for (var i = 0; i < ringCount - 1; i++)
            {
                var baseA = i * radialSegments;
                var baseB = (i + 1) * radialSegments;
                for (var s = 0; s < radialSegments; s++)
                {
                    var nextS = (s + 1) % radialSegments;
                    triangles[tri++] = baseA + s;
                    triangles[tri++] = baseB + s;
                    triangles[tri++] = baseB + nextS;

                    triangles[tri++] = baseA + s;
                    triangles[tri++] = baseB + nextS;
                    triangles[tri++] = baseA + nextS;
                }
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
