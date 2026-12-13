using System.Collections.Generic;
using Hausinstallation.Simulation;
using UnityEngine;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Verlegt NYM-J-Mantelleitungen (3x1,5 / 5x1,5 mm²) als 3D-Tube-Meshes orthogonal gemäß DIN 18015
    /// entlang realer LiDAR-Wände oder virtueller Rohbau-Wände zwischen zwei Bauteilen.
    /// </summary>
    public sealed class ConduitCableDrawer : MonoBehaviour
    {
        public sealed class ConduitVisual
        {
            public ConduitRun Run;
            public GameObject Root;
            public List<Vector3> WorldPoints;
            public MeshRenderer SheathRenderer;
        }

        private readonly List<ConduitVisual> m_Visuals = new List<ConduitVisual>();
        private Material m_SheathOpaqueMat;
        private Material m_SheathXRayMat;
        private Material m_ClipMat;
        private Mesh m_UnitCubeMesh;
        private bool m_XRayActive;

        public IReadOnlyList<ConduitVisual> Visuals => m_Visuals;

        public void ApplyPbrTextures(Texture2D pvcNormal, Texture2D nymJacketAlbedo = null)
        {
            if (m_SheathOpaqueMat == null)
                return;

            if (nymJacketAlbedo != null && m_SheathOpaqueMat.HasProperty("_BaseMap"))
            {
                m_SheathOpaqueMat.SetTexture("_BaseMap", nymJacketAlbedo);
                m_SheathOpaqueMat.SetTextureScale("_BaseMap", new Vector2(1f, 3.5f));
                m_SheathOpaqueMat.SetColor("_BaseColor", Color.white);
            }

            if (pvcNormal != null && m_SheathOpaqueMat.HasProperty("_BumpMap"))
            {
                m_SheathOpaqueMat.EnableKeyword("_NORMALMAP");
                m_SheathOpaqueMat.SetTexture("_BumpMap", pvcNormal);
                m_SheathOpaqueMat.SetFloat("_BumpScale", 0.55f);
                if (m_SheathOpaqueMat.HasProperty("_Smoothness"))
                    m_SheathOpaqueMat.SetFloat("_Smoothness", 0.44f);
            }
        }

        private void Awake()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");

            m_SheathOpaqueMat = new Material(lit) { name = "NYM-J Mantel" };
            if (m_SheathOpaqueMat.HasProperty("_BaseColor"))
                m_SheathOpaqueMat.SetColor("_BaseColor", new Color(0.73f, 0.75f, 0.78f));

            m_ClipMat = new Material(lit) { name = "NYM-J Nagelschelle" };
            if (m_ClipMat.HasProperty("_BaseColor"))
                m_ClipMat.SetColor("_BaseColor", new Color(0.84f, 0.85f, 0.87f));
            if (m_ClipMat.HasProperty("_Smoothness"))
                m_ClipMat.SetFloat("_Smoothness", 0.42f);

            var tmpCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            m_UnitCubeMesh = tmpCube.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmpCube);

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            m_SheathXRayMat = new Material(shader) { name = "NYM-J XRay" };
            m_SheathXRayMat.SetFloat("_Surface", 1f);
            m_SheathXRayMat.SetFloat("_Blend", 0f);
            m_SheathXRayMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m_SheathXRayMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m_SheathXRayMat.SetFloat("_ZWrite", 0f);
            m_SheathXRayMat.SetOverrideTag("RenderType", "Transparent");
            m_SheathXRayMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m_SheathXRayMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            if (m_SheathXRayMat.HasProperty("_BaseColor"))
                m_SheathXRayMat.SetColor("_BaseColor", new Color(0.15f, 0.85f, 1f, 0.65f));
        }

        public ConduitVisual CreateConduitVisual(
            Transform parent,
            ConduitRun run,
            WallComponentView compA,
            WallComponentView compB,
            bool horizontalFirst = true)
        {
            var avgNormal = (compA.WallNormal + compB.WallNormal).normalized;
            if (avgNormal.sqrMagnitude < 0.25f)
                avgNormal = compA.WallNormal;

            var simRoute = CableRoutingMath.BuildOrthogonalWallRoute(
                CableMeshBuilder.ToSim(compA.transform.position),
                CableMeshBuilder.ToSim(compB.transform.position),
                CableMeshBuilder.ToSim(avgNormal),
                horizontalFirst: horizontalFirst,
                wallOffsetMeters: 0.012f);

            var worldPts = new List<Vector3>(simRoute.Count);
            for (var i = 0; i < simRoute.Count; i++)
                worldPts.Add(CableMeshBuilder.ToUnity(simRoute[i]));

            var go = new GameObject($"NYM-J {run.CableType} ({compA.Model.Id} -> {compB.Model.Id})");
            go.transform.SetParent(parent, true);

            // Punkte in lokalen Raum von go (Identität im Weltkoordinatensystem für einfache Updates)
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            var radius = run.CableType == CableType.NymJ_5x1_5 ? 0.0062f : 0.0048f;
            mf.sharedMesh = CableMeshBuilder.BuildTubeMesh(worldPts, radius, radialSegments: 10);
            mr.sharedMaterial = m_XRayActive ? m_SheathXRayMat : m_SheathOpaqueMat;

            // Realistische Kunststoff-Nagelschellen alle 32 cm als 1 kombiniertes Mesh (minimaler Draw-Call-Overhead!)
            BuildBatchedCableClips(go.transform, worldPts, avgNormal, radius);

            var vis = new ConduitVisual
            {
                Run = run,
                Root = go,
                WorldPoints = worldPts,
                SheathRenderer = mr
            };
            m_Visuals.Add(vis);
            return vis;
        }

        private void BuildBatchedCableClips(Transform parent, List<Vector3> worldPts, Vector3 wallNormal, float radius)
        {
            if (m_UnitCubeMesh == null || worldPts == null || worldPts.Count < 2)
                return;

            var combines = new List<CombineInstance>();
            var invParent = parent.worldToLocalMatrix;
            var clipScale = new Vector3(radius * 3.1f, 0.011f, radius * 2.5f);

            for (var i = 0; i < worldPts.Count - 1; i++)
            {
                var a = worldPts[i];
                var b = worldPts[i + 1];
                var segVec = b - a;
                var segLen = segVec.magnitude;
                if (segLen < 0.24f)
                    continue;

                var dir = segVec / segLen;
                var rot = Quaternion.LookRotation(wallNormal, dir);
                var steps = Mathf.Max(1, Mathf.FloorToInt(segLen / 0.34f));
                for (var s = 1; s <= steps; s++)
                {
                    var t = s / (float)(steps + 1);
                    var p = Vector3.Lerp(a, b, t) - wallNormal * (radius * 0.25f);
                    combines.Add(new CombineInstance
                    {
                        mesh = m_UnitCubeMesh,
                        transform = invParent * Matrix4x4.TRS(p, rot, clipScale)
                    });
                }
            }

            if (combines.Count == 0)
                return;

            var clipsGo = new GameObject("Nagelschellen");
            clipsGo.transform.SetParent(parent, false);
            var cmf = clipsGo.AddComponent<MeshFilter>();
            var cmr = clipsGo.AddComponent<MeshRenderer>();
            var combined = new Mesh { name = "BatchedCableClips" };
            combined.CombineMeshes(combines.ToArray(), mergeSubMeshes: true, useMatrices: true);
            cmf.sharedMesh = combined;
            cmr.sharedMaterial = m_ClipMat;
        }

        public void SetXRayMode(bool xray)
        {
            m_XRayActive = xray;
            var mat = xray ? m_SheathXRayMat : m_SheathOpaqueMat;
            for (var i = 0; i < m_Visuals.Count; i++)
            {
                if (m_Visuals[i].SheathRenderer != null)
                    m_Visuals[i].SheathRenderer.sharedMaterial = mat;
            }
        }

        public void ClearAll()
        {
            for (var i = 0; i < m_Visuals.Count; i++)
            {
                if (m_Visuals[i].Root != null)
                    Destroy(m_Visuals[i].Root);
            }
            m_Visuals.Clear();
        }
    }
}
