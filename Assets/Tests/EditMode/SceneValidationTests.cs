using System.Linq;
using K8sAR.AR;
using K8sAR.Managers;
using K8sAR.Visualization;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace K8sAR.Tests
{
    /// <summary>Checks that the generated MainScene and assets are complete and correctly wired.</summary>
    public class SceneValidationTests
    {
        const string ScenePath = "Assets/Scenes/MainScene.unity";

        [OneTimeSetUp]
        public void Open() => EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        static T One<T>() where T : Object
        {
            var all = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.AreEqual(1, all.Length, $"expected exactly one {typeof(T).Name}");
            return all[0];
        }

        [Test]
        public void SceneIsInBuildSettings()
        {
            Assert.IsTrue(EditorBuildSettings.scenes.Any(s => s.path == ScenePath && s.enabled));
        }

        [Test]
        public void HttpToLocalhostIsAllowed()
        {
            Assert.AreEqual(InsecureHttpOption.AlwaysAllowed, PlayerSettings.insecureHttpOption);
        }

        [Test]
        public void ManagersAreWired()
        {
            var viz = One<VisualizationManager>();
            Assert.IsNotNull(viz.clusterManager);
            Assert.IsNotNull(viz.clusterRenderer);
            Assert.IsNotNull(viz.cameraRig);
            Assert.IsNotNull(viz.arMode);
            Assert.IsNotNull(viz.tracker);
            Assert.IsNotNull(viz.mainCamera);

            var hud = One<HudOverlay>();
            Assert.IsNotNull(hud.viz); Assert.IsNotNull(hud.cluster); Assert.IsNotNull(hud.tracker); Assert.IsNotNull(hud.arMode);

            var cm = One<ClusterManager>();
            Assert.AreEqual("http://localhost:3000/api/cluster", cm.apiUrl);
            Assert.AreEqual(5f, cm.pollIntervalSeconds);
        }

        [Test]
        public void RendererHasThemeAndPrefabs()
        {
            var r = One<ClusterRenderer>();
            Assert.IsNotNull(r.theme);
            Assert.IsNotNull(r.nodePrefab);
            Assert.IsNotNull(r.podPrefab);
            var t = r.theme;
            foreach (var m in new[] { t.nodeBody, t.nodeUnit, t.nodeTrim, t.statusLight, t.podBody, t.podLid, t.ground, t.connection })
            {
                Assert.IsNotNull(m, "theme material missing");
                Assert.IsNotNull(m.shader);
                Assert.AreNotEqual("Hidden/InternalErrorShader", m.shader.name, m.name);
            }
            Assert.IsNotNull(t.font, "TMP font assigned");
            Assert.IsTrue(t.statusLight.IsKeywordEnabled("_EMISSION"));
        }

        [Test]
        public void PrefabsAreComplete()
        {
            var r = One<ClusterRenderer>();
            Assert.IsNotNull(r.nodePrefab.label);
            Assert.IsNotNull(r.nodePrefab.podAnchor);
            Assert.Greater(r.nodePrefab.leds.Length, 0);
            Assert.IsTrue(r.nodePrefab.statusRenderers.All(x => x != null));
            Assert.IsNotNull(r.podPrefab.label);
            Assert.IsTrue(r.podPrefab.statusRenderers.All(x => x != null));
            Assert.IsNotNull(r.nodePrefab.GetComponent<Collider>());
            foreach (var mr in r.nodePrefab.GetComponentsInChildren<MeshRenderer>(true).Where(x => x.GetComponent<TMPro.TextMeshPro>() == null))
                Assert.IsNotNull(mr.sharedMaterial, mr.name);
        }

        [Test]
        public void ARModuleIsWired()
        {
            var ar = One<ARModeController>();
            Assert.IsNotNull(ar.arCamera); Assert.IsNotNull(ar.webcam); Assert.IsNotNull(ar.tracker);
            Assert.IsNotNull(ar.cluster); Assert.IsNotNull(ar.desktopRig); Assert.IsNotNull(ar.videoMaterial);
            var tracker = One<ImageTracker>();
            Assert.IsNotNull(tracker.webcam);
            Assert.AreEqual(3, tracker.cardImages.Length);
            foreach (var tex in tracker.cardImages)
            {
                Assert.IsNotNull(tex);
                Assert.IsTrue(tex.isReadable, tex.name + " must be readable");
            }
        }

        [Test]
        public void CameraIsTaggedMain()
        {
            var cam = One<Camera>();
            Assert.AreEqual("MainCamera", cam.tag);
            Assert.IsNotNull(cam.GetComponent<CameraRig>().target);
        }

        [Test]
        public void NoMissingScripts()
        {
            foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go), go.name);
        }
    }
}
