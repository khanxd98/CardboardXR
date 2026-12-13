using System.Collections;
using System.IO;
using CardboardXR.Demos.Hausinstallation;
using Hausinstallation.Simulation;
using Hausinstallation.XR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace CardboardXR.Demos.Hausinstallation.PlayModeTests
{
    /// <summary>
    /// Automatisierter PlayMode-Runner für das Specs.md §6.3 Revisions-Gate.
    /// Kann vollautomatisch per Unity-Batchmode-CLI (ohne -nographics!) oder im Unity Test Runner
    /// gestartet werden und erzeugt alle 6 Pflicht-Screenshots inkl. realer FBX-Modelle & Stats.
    /// </summary>
    public class HandsOnCaptureTests
    {
        private const string k_ScenePath = "Assets/_Project/Demos/Hausinstallation/Hausinstallation_OpenXR.unity";

        [UnityTest]
        public IEnumerator CaptureAllSixSpecsScreenshots_CurrentRevision()
        {
#if UNITY_EDITOR
            var op = EditorSceneManager.LoadSceneAsyncInPlayMode(k_ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            while (!op.isDone)
                yield return null;
#else
            SceneManager.LoadScene("Hausinstallation_OpenXR");
            yield return null;
#endif
            // Warten bis StandaloneHausinstallationLauncher.Start() gelaufen ist
            yield return null;
            yield return null;

            var launcher = Object.FindAnyObjectByType<StandaloneHausinstallationLauncher>();
            Assert.IsNotNull(launcher, "StandaloneHausinstallationLauncher muss in Hausinstallation_OpenXR.unity vorhanden sein.");
            Assert.IsNotNull(launcher.Controller, "HausinstallationController muss initialisiert sein.");
            Assert.IsNotNull(launcher.HeadCamera, "HeadCamera muss aktiv sein.");

            var runner = launcher.gameObject.AddComponent<HandsOnCaptureRunner>();
            CaptureMetrics result = default;
            var finished = false;

            yield return runner.CaptureAllSixShots(
                launcher.Controller,
                launcher.HeadCamera,
                HandsOnCaptureRunner.DefaultRevisionFolder,
                m =>
                {
                    result = m;
                    finished = true;
                });

            Assert.IsTrue(finished, "HandsOnCaptureRunner wurde nicht vollständig abgeschlossen.");
            Assert.AreEqual(6, result.CapturedCount, "Alle 6 Pflicht-Screenshots gemäß Specs.md §6.3 müssen erzeugt werden.");

            for (var i = 0; i < PerformanceThermalHud.RequiredShots.Length; i++)
            {
                var path = Path.Combine(result.OutputDirectory, PerformanceThermalHud.RequiredShots[i]);
                Assert.IsTrue(File.Exists(path), $"Screenshot fehlt: {path}");
                Assert.Greater(new FileInfo(path).Length, 4096, $"Screenshot zu klein/leer: {path}");
            }

            Assert.IsTrue(File.Exists(Path.Combine(result.OutputDirectory, "report.md")), "report.md muss aktualisiert sein.");
        }

        [UnityTest]
        public IEnumerator Phase5_BakedRohbauAndOpenXRLocomotion_VerifyLightmapsProbesAndRoomToggle()
        {
#if UNITY_EDITOR
            var op = EditorSceneManager.LoadSceneAsyncInPlayMode(k_ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            while (!op.isDone)
                yield return null;
#else
            SceneManager.LoadScene("Hausinstallation_OpenXR");
            yield return null;
#endif
            yield return null;
            yield return null;

            var launcher = Object.FindAnyObjectByType<StandaloneHausinstallationLauncher>();
            Assert.IsNotNull(launcher);
            Assert.IsTrue(launcher.UsesBakedRohbau, "Hausinstallation_OpenXR.unity muss den vorab gebackenen VR-Rohbau nutzen.");

            // 1. Gebackene Directional Lightmaps, Light Probes & Reflection Probe prüfen (Specs.md §3.2)
            Assert.GreaterOrEqual(LightmapSettings.lightmaps.Length, 1, "Mindestens 1 gebackene Directional Lightmap muss vorhanden sein.");
            Assert.IsNotNull(LightmapSettings.lightProbes, "Gebackene Light Probes müssen vorhanden sein.");
            Assert.GreaterOrEqual(LightmapSettings.lightProbes.count, 20, "LightProbeGroup muss mindestens 20 Raumpunkte liefern.");
            Assert.IsNotNull(Object.FindAnyObjectByType<ReflectionProbe>(), "Box-Projected Reflection Probe muss im Rohbau vorhanden sein.");

            // 2. Komfort-Lokomotion (Snap-Turn ±30° + begrenzter Boden-Teleport) prüfen (Specs.md §2.1 Nr. 2)
            Assert.IsNotNull(launcher.Locomotion);
            var yawBefore = launcher.XrOrigin.eulerAngles.y;
            Assert.IsTrue(launcher.Locomotion.TrySnapTurn(+1));
            var yawDelta = Mathf.DeltaAngle(yawBefore, launcher.XrOrigin.eulerAngles.y);
            Assert.AreEqual(30f, yawDelta, 0.5f, "Snap-Turn muss das XR Origin exakt um +30° drehen.");

            Assert.IsTrue(launcher.Locomotion.TryTeleportTo(new Vector3(12f, 0f, 12f)));
            Assert.LessOrEqual(launcher.HeadCamera.transform.position.x, RoomWalkBounds.DefaultRohbau.MaxX + 0.05f,
                "Teleport außerhalb der Wand muss sicher in den Rohbau geklemmt werden.");
            Assert.LessOrEqual(launcher.HeadCamera.transform.position.z, RoomWalkBounds.DefaultRohbau.MaxZ + 0.05f);

            // 3. Umschaltbarer OpenXR MR-Passthrough <-> Gebackener VR-Rohbau Modus prüfen
            launcher.WallService.SetRoomMode(SpatialRoomMode.PassthroughAR);
            yield return null;
            Assert.AreEqual(SpatialRoomMode.PassthroughAR, launcher.WallService.RoomMode);
            Assert.AreEqual(0f, launcher.HeadCamera.backgroundColor.a, 0.01f, "Passthrough-Modus muss Kamera-Alpha auf 0 setzen.");

            launcher.WallService.SetRoomMode(SpatialRoomMode.VirtualRohbauVR);
            yield return null;
            Assert.AreEqual(SpatialRoomMode.VirtualRohbauVR, launcher.WallService.RoomMode);
            Assert.AreEqual(1f, launcher.HeadCamera.backgroundColor.a, 0.01f);
        }
    }
}
