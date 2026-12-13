using System.Collections.Generic;
using Hausinstallation.Simulation;
using UnityEngine;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Visualisiert Echtzeit-Stromfluss (animierte Elektronen-Impulse entlang aktiver Mantelleitungen),
    /// Leuchten-Status, Sicherungs-Auslösung mit echtem Partikel-Lichtbogen (Blitz + 45 abprallende Funken + Rauch)
    /// und Klemmen-Potenziale gemäß Specs.md §3.2.
    /// </summary>
    public sealed class CurrentFlowVisualizer : MonoBehaviour
    {
        private readonly List<(Transform dot, List<Vector3> path, float phase)> m_Pulses = new List<(Transform, List<Vector3>, float)>();
        private Material m_PulseMat;
        private Material m_ArcCoreMat;
        private Material m_SparkParticleMat;
        private Material m_SmokeParticleMat;
        private Transform m_PulseRoot;
        private GameObject m_ActiveSpark;
        private float m_SparkEndTime;

        public bool HasActiveSpark => m_ActiveSpark != null;
        public int ActivePulseCount => m_Pulses.Count;

        private void Awake()
        {
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            m_PulseMat = new Material(unlit) { name = "CurrentPulse" };
            m_PulseMat.SetColor("_BaseColor", new Color(1f, 0.85f, 0.15f));

            m_ArcCoreMat = new Material(unlit) { name = "ArcCoreFlash" };
            m_ArcCoreMat.SetColor("_BaseColor", new Color(0.75f, 0.92f, 1f));

            var particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? unlit;
            m_SparkParticleMat = new Material(particleShader) { name = "ArcSparkParticle" };
            m_SparkParticleMat.SetFloat("_Surface", 1f);
            m_SparkParticleMat.SetFloat("_Blend", 2f); // Additive Glow für realistische Kupferfunken!
            m_SparkParticleMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m_SparkParticleMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m_SparkParticleMat.SetFloat("_ZWrite", 0f);
            m_SparkParticleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m_SparkParticleMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;
            if (m_SparkParticleMat.HasProperty("_BaseColor"))
                m_SparkParticleMat.SetColor("_BaseColor", new Color(2.4f, 1.45f, 0.45f, 1f));

            m_SmokeParticleMat = new Material(particleShader) { name = "ArcSmokeParticle" };
            m_SmokeParticleMat.SetFloat("_Surface", 1f);
            m_SmokeParticleMat.SetFloat("_Blend", 0f);
            m_SmokeParticleMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m_SmokeParticleMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m_SmokeParticleMat.SetFloat("_ZWrite", 0f);
            m_SmokeParticleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m_SmokeParticleMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            var softPuffTex = CreateSoftRadialTexture(64);
            if (m_SmokeParticleMat.HasProperty("_BaseMap"))
                m_SmokeParticleMat.SetTexture("_BaseMap", softPuffTex);
            if (m_SmokeParticleMat.HasProperty("_BaseColor"))
                m_SmokeParticleMat.SetColor("_BaseColor", new Color(0.22f, 0.23f, 0.26f, 0.42f));
            if (m_SparkParticleMat.HasProperty("_BaseMap"))
                m_SparkParticleMat.SetTexture("_BaseMap", softPuffTex);

            m_PulseRoot = new GameObject("Current Flow Pulses").transform;
            m_PulseRoot.SetParent(transform, false);
        }

        public void ApplySimulation(
            SimulationResult sim,
            IReadOnlyList<WallComponentView> componentViews,
            IReadOnlyList<ConduitCableDrawer.ConduitVisual> conduits,
            TerminalWorkbenchController workbench)
        {
            if (sim == null)
                return;

            for (var i = 0; i < componentViews.Count; i++)
            {
                var view = componentViews[i];
                if (view == null || view.Model == null)
                    continue;

                var powered = view.Model is CeilingLamp && sim.PoweredLampIds.Contains(view.Model.Id);
                var socketValid = view.Model is SchukoSocket && sim.ValidSocketIds.Contains(view.Model.Id);
                view.RefreshVisualState(powered || socketValid, sim.HasCriticalTrip);

                if (sim.HasCriticalTrip && view.Model is PowerSupplyUnit)
                    TriggerTripSpark(view.transform.position + view.WallNormal * 0.12f, view.WallNormal);
            }

            workbench?.ApplySimulationPotentials(sim);
            RebuildPulses(sim.ActiveCurrentWireIds.Count > 0 ? conduits : null);
        }

        public void ClearActiveEffects()
        {
            if (m_ActiveSpark != null)
            {
                Destroy(m_ActiveSpark);
                m_ActiveSpark = null;
            }
            RebuildPulses(null);
        }

        /// <summary>
        /// Erzeugt einen realistischen Kurzschluss-Lichtbogen: greller weiß-blauer Kernblitz,
        /// 45 glühende Funkenpartikel mit Schwerkraft & Wand-Kollision sowie eine Rauchwolke.
        /// </summary>
        public void TriggerTripSpark(Vector3 worldPos, Vector3? wallNormal = null)
        {
            if (m_ActiveSpark != null)
                Destroy(m_ActiveSpark);

            var root = new GameObject("ShortCircuit Arc VFX");
            root.transform.SetParent(transform, true);
            root.transform.position = worldPos;
            if (wallNormal.HasValue && wallNormal.Value.sqrMagnitude > 1e-4f)
                root.transform.rotation = Quaternion.LookRotation(wallNormal.Value, Vector3.up);

            // 1. Heller blau-weißer Lichtbogen-Kern + kurzes Blitzlicht auf der Wand
            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "Arc Flash Core";
            core.transform.SetParent(root.transform, false);
            core.transform.localScale = Vector3.one * 0.085f;
            Destroy(core.GetComponent<Collider>());
            core.GetComponent<Renderer>().sharedMaterial = m_ArcCoreMat;

            var flashLight = root.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.color = new Color(0.75f, 0.88f, 1f);
            flashLight.intensity = 4.2f;
            flashLight.range = 3.2f;

            // 2. Glühende Funken-Partikel mit Schwerkraft & echter Wand-/Boden-Kollision
            var sparksGo = new GameObject("Sparks Burst");
            sparksGo.transform.SetParent(root.transform, false);
            var ps = sparksGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.duration = 0.8f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.72f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.018f);
            main.gravityModifier = 0.95f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.96f, 0.72f), new Color(1f, 0.52f, 0.12f));

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 48) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 52f;
            shape.radius = 0.02f;

            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.bounce = 0.45f;
            collision.dampen = 0.2f;

            var psRend = sparksGo.GetComponent<ParticleSystemRenderer>();
            psRend.renderMode = ParticleSystemRenderMode.Stretch;
            psRend.velocityScale = 0.06f;
            psRend.lengthScale = 2.2f;
            psRend.sharedMaterial = m_SparkParticleMat;

            // 3. Aufsteigendes weiches Rauchwölkchen
            var smokeGo = new GameObject("Arc Smoke");
            smokeGo.transform.SetParent(root.transform, false);
            var smokePs = smokeGo.AddComponent<ParticleSystem>();
            smokePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var sm = smokePs.main;
            sm.playOnAwake = false;
            sm.duration = 1.1f;
            sm.loop = false;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.1f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.45f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.055f, 0.14f);
            sm.gravityModifier = -0.18f; // Rauch steigt auf
            var se = smokePs.emission;
            se.rateOverTime = 0f;
            se.SetBursts(new[] { new ParticleSystem.Burst(0f, 10) });
            var sr = smokeGo.GetComponent<ParticleSystemRenderer>();
            sr.sharedMaterial = m_SmokeParticleMat;

            ps.Play();
            smokePs.Play();
            // Sofort um 0.08 s vorsimulieren, damit auch direkte Screenshots Funken im Flug zeigen!
            ps.Simulate(0.08f, withChildren: true, restart: false);
            ps.Play();

            m_ActiveSpark = root;
            m_SparkEndTime = Time.unscaledTime + 1.25f;
        }

        private void RebuildPulses(IReadOnlyList<ConduitCableDrawer.ConduitVisual> conduits)
        {
            for (var i = m_PulseRoot.childCount - 1; i >= 0; i--)
                Destroy(m_PulseRoot.GetChild(i).gameObject);
            m_Pulses.Clear();

            if (conduits == null)
                return;

            for (var i = 0; i < conduits.Count; i++)
            {
                var vis = conduits[i];
                if (vis.WorldPoints == null || vis.WorldPoints.Count < 2)
                    continue;

                for (var p = 0; p < 3; p++)
                {
                    var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    sphere.name = $"FlowPulse_{i}_{p}";
                    sphere.transform.SetParent(m_PulseRoot, true);
                    sphere.transform.localScale = Vector3.one * 0.018f;
                    Destroy(sphere.GetComponent<Collider>());
                    sphere.GetComponent<Renderer>().sharedMaterial = m_PulseMat;
                    m_Pulses.Add((sphere.transform, vis.WorldPoints, p / 3f));
                }
            }
        }

        private void Update()
        {
            if (m_ActiveSpark != null)
            {
                var remaining = m_SparkEndTime - Time.unscaledTime;
                if (remaining <= 0f)
                {
                    Destroy(m_ActiveSpark);
                    m_ActiveSpark = null;
                }
                else if (m_ActiveSpark.TryGetComponent<Light>(out var l))
                {
                    l.intensity = Mathf.Clamp01((remaining - 0.7f) / 0.55f) * 4.2f;
                }
            }

            if (m_Pulses.Count == 0)
                return;

            var time = Time.unscaledTime * 0.45f;
            for (var i = 0; i < m_Pulses.Count; i++)
            {
                var (dot, path, phase) = m_Pulses[i];
                if (dot == null)
                    continue;
                var t = (time + phase) % 1f;
                dot.position = SamplePolyline(path, t);
            }
        }

        private static Texture2D CreateSoftRadialTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var half = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var dx = (x - half) / half;
                    var dy = (y - half) / half;
                    var r = Mathf.Sqrt(dx * dx + dy * dy);
                    var a = Mathf.Clamp01(1f - r);
                    a = a * a * (3f - 2f * a);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }

        private static Vector3 SamplePolyline(List<Vector3> pts, float normalizedT)
        {
            if (pts.Count == 0) return Vector3.zero;
            if (pts.Count == 1) return pts[0];

            var totalLen = 0f;
            for (var i = 1; i < pts.Count; i++)
                totalLen += Vector3.Distance(pts[i - 1], pts[i]);

            if (totalLen < 1e-5f)
                return pts[0];

            var target = normalizedT * totalLen;
            var walked = 0f;
            for (var i = 1; i < pts.Count; i++)
            {
                var seg = Vector3.Distance(pts[i - 1], pts[i]);
                if (walked + seg >= target)
                {
                    var localT = seg > 1e-5f ? (target - walked) / seg : 0f;
                    return Vector3.Lerp(pts[i - 1], pts[i], localT);
                }
                walked += seg;
            }
            return pts[pts.Count - 1];
        }
    }
}
