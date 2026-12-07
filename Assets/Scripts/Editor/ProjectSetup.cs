using System.IO;
using K8sAR.AR;
using K8sAR.Managers;
using K8sAR.Visualization;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace K8sAR.EditorTools
{
    /// <summary>
    /// One-click project setup: imports TMP essentials, generates materials, card images, prefabs
    /// and the fully wired MainScene, and applies the required player settings.
    /// Menu: K8s AR > Setup Project.  CLI: -executeMethod K8sAR.EditorTools.ProjectSetup.RunBatch
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/MainScene.unity";
        const string MaterialsDir = "Assets/Materials";
        const string PrefabsDir = "Assets/Prefabs";
        const string CardsDir = "Assets/Cards";
        const string TexturesDir = "Assets/Textures";
        const string ThemePath = "Assets/Settings/VisualTheme.asset";

        static ProjectSetup()
        {
            // Runs whenever scripts reload: keep the settings this app depends on.
            EditorApplication.delayCall += ApplyPlayerSettings;
        }

        [MenuItem("K8s AR/Setup Project (generate scene, materials, cards)")]
        public static void SetupFromMenu()
        {
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("K8s AR Setup", "Regenerate MainScene, materials, prefabs and cards? Manual changes to these generated assets will be overwritten.", "Regenerate", "Cancel"))
                return;
            Run();
            EditorSceneManager.OpenScene(ScenePath);
        }

        public static void RunBatch()
        {
            Run();
            Debug.Log("[K8sAR] Batch setup finished.");
        }

        public static void Run()
        {
            if (!EnsureTmpEssentials()) return; // continues automatically after the package import
            foreach (var d in new[] { MaterialsDir, PrefabsDir, CardsDir, TexturesDir, "Assets/Settings", "Assets/Scenes" })
                Directory.CreateDirectory(d);
            ApplyPlayerSettings();
            var lineTex = CreateLineTexture();
            var theme = CreateTheme(lineTex);
            var cards = CreateCards();
            var (nodePrefab, podPrefab) = CreatePrefabs(theme);
            var videoMat = SaveMaterial(new Material(Shader.Find("Unlit/Texture")), "WebcamVideo");
            BuildScene(theme, nodePrefab, podPrefab, cards, videoMat);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ settings

        public static void ApplyPlayerSettings()
        {
            // The Express backend is plain http://localhost; Unity blocks insecure HTTP by default.
            if (PlayerSettings.insecureHttpOption != InsecureHttpOption.AlwaysAllowed)
            {
                PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
                Debug.Log("[K8sAR] Player Settings: allowed HTTP downloads (needed for http://localhost:3000).");
            }
            if (PlayerSettings.productName == "k8s-ar") PlayerSettings.productName = "K8s AR Explorer";
            PlayerSettings.runInBackground = true;

            if (File.Exists(ScenePath))
            {
                var scenes = EditorBuildSettings.scenes;
                if (scenes.Length == 0 || scenes[0].path != ScenePath)
                    EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            }
        }

        /// <summary>Returns true if TMP essentials are present. Otherwise starts the (asynchronous) import and re-runs setup afterwards.</summary>
        static bool EnsureTmpEssentials()
        {
            if (AssetDatabase.LoadAssetAtPath<TMP_Settings>("Assets/TextMesh Pro/Resources/TMP Settings.asset") != null) return true;
            var pkg = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.ugui/package.json");
            string path = pkg != null ? Path.Combine(pkg.resolvedPath, "Package Resources", "TMP Essential Resources.unitypackage") : null;
            if (path == null || !File.Exists(path))
            {
                Debug.LogError("[K8sAR] TMP Essential Resources package not found. Use Window > TextMeshPro > Import TMP Essential Resources, then run setup again.");
                return true; // continue without fonts rather than not at all
            }
            if (Application.isBatchMode)
            {
                Debug.LogError("[K8sAR] TMP Essential Resources are missing. Open the project in the Editor and run K8s AR > Setup Project (the import needs the Editor loop).");
                return true;
            }
            AssetDatabase.importPackageCompleted += OnTmpImported;
            AssetDatabase.ImportPackage(path, false);
            Debug.Log("[K8sAR] Importing TMP Essential Resources; setup continues when it finishes.");
            return false;
        }

        static void OnTmpImported(string packageName)
        {
            if (!packageName.Contains("TMP Essential")) return;
            AssetDatabase.importPackageCompleted -= OnTmpImported;
            Run();
            EditorSceneManager.OpenScene(ScenePath);
        }

        // ------------------------------------------------------------------ assets

        static Texture2D CreateLineTexture()
        {
            const int w = 128, h = 16;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float edge = 1f - Mathf.Abs(y - (h - 1) * 0.5f) / (h * 0.5f);
                    float pulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(x / (float)w * Mathf.PI * 2f)), 6f);
                    float v = Mathf.Clamp01((0.6f + 0.8f * pulse) * Mathf.SmoothStep(0f, 1f, edge * 1.4f));
                    tex.SetPixel(x, y, new Color(v, v, v, v));
                }
            var path = TexturesDir + "/ConnectionPulse.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.mipmapEnabled = false;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static VisualTheme CreateTheme(Texture2D lineTex)
        {
            var theme = AssetDatabase.LoadAssetAtPath<VisualTheme>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<VisualTheme>();
                AssetDatabase.CreateAsset(theme, ThemePath);
            }
            theme.nodeBody = SaveMaterial(VisualTheme.Lit(new Color(0.16f, 0.18f, 0.22f), 0.6f, 0.55f), "NodeBody");
            theme.nodeUnit = SaveMaterial(VisualTheme.Lit(new Color(0.30f, 0.33f, 0.39f), 0.5f, 0.6f), "NodeUnit");
            theme.nodeTrim = SaveMaterial(VisualTheme.Lit(new Color(0.10f, 0.12f, 0.16f), 0.2f, 0.4f), "NodeTrim");
            theme.statusLight = SaveMaterial(VisualTheme.Emissive(Color.white), "StatusLight");
            theme.podBody = SaveMaterial(VisualTheme.Lit(new Color(0.85f, 0.89f, 0.95f), 0.1f, 0.5f), "PodBody");
            theme.podLid = SaveMaterial(VisualTheme.Lit(new Color(0.20f, 0.42f, 0.90f), 0.2f, 0.6f), "PodLid");
            theme.ground = SaveMaterial(VisualTheme.Lit(new Color(0.08f, 0.10f, 0.15f), 0.3f, 0.55f), "Ground");
            var line = new Material(Shader.Find("Legacy Shaders/Particles/Additive")) { mainTexture = lineTex };
            line.SetColor("_TintColor", new Color(0.9f, 0.9f, 0.9f, 1f));
            theme.connection = SaveMaterial(line, "Connection");
            theme.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            var overlayShader = Shader.Find("TextMeshPro/Distance Field Overlay");
            if (theme.font != null && overlayShader != null)
            {
                var overlay = new Material(theme.font.material) { shader = overlayShader };
                overlay.SetFloat("_OutlineWidth", 0.2f);
                overlay.SetColor("_OutlineColor", new Color(0.02f, 0.03f, 0.06f, 1f));
                theme.overlayLabelMaterial = SaveMaterial(overlay, "LabelOverlay");
            }
            EditorUtility.SetDirty(theme);
            return theme;
        }

        static Material SaveMaterial(Material m, string name)
        {
            var path = $"{MaterialsDir}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            m.name = name;
            if (existing == null) { AssetDatabase.CreateAsset(m, path); return m; }
            existing.shader = m.shader;
            existing.CopyPropertiesFromMaterial(m);
            existing.shaderKeywords = m.shaderKeywords;
            existing.globalIlluminationFlags = m.globalIlluminationFlags;
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static Texture2D[] CreateCards()
        {
            var result = new Texture2D[3];
            foreach (CardType t in System.Enum.GetValues(typeof(CardType)))
            {
                var path = $"{CardsDir}/Card_{t}.png";
                var tex = CardArt.CreateTexture(t, 1024);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.isReadable = true;                  // ImageTracker builds its templates from these
                imp.mipmapEnabled = false;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.npotScale = TextureImporterNPOTScale.None;
                imp.SaveAndReimport();
                result[(int)t] = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            CreatePrintSheet();
            return result;
        }

        /// <summary>A4 page at 300 dpi with the three cards; the black frame of each card is exactly 8 cm when printed at 100%.</summary>
        static void CreatePrintSheet()
        {
            const int dpi = 300;
            int pageW = Mathf.RoundToInt(21.0f / 2.54f * dpi), pageH = Mathf.RoundToInt(29.7f / 2.54f * dpi);
            int markerPx = Mathf.RoundToInt(8.0f / 2.54f * dpi);
            int cardPx = Mathf.RoundToInt(markerPx / (1f - 2f * CardArt.ImageMargin));
            var page = new Color32[pageW * pageH];
            for (int i = 0; i < page.Length; i++) page[i] = new Color32(255, 255, 255, 255);

            // Two cards on top, one below; thin grey cut lines around each card.
            var positions = new[]
            {
                new Vector2Int(pageW / 4 - cardPx / 2, pageH / 4 - cardPx / 2),
                new Vector2Int(3 * pageW / 4 - cardPx / 2, pageH / 4 - cardPx / 2),
                new Vector2Int(pageW / 2 - cardPx / 2, 3 * pageH / 4 - cardPx / 2 - pageH / 16),
            };
            foreach (CardType t in System.Enum.GetValues(typeof(CardType)))
            {
                var img = CardArt.RenderCard(t, cardPx); // row 0 = top
                var o = positions[(int)t];
                for (int y = 0; y < cardPx; y++)
                    for (int x = 0; x < cardPx; x++)
                    {
                        int px = o.x + x, py = o.y + y;
                        if (px < 0 || py < 0 || px >= pageW || py >= pageH) continue;
                        bool cut = x == 0 || y == 0 || x == cardPx - 1 || y == cardPx - 1;
                        page[(pageH - 1 - py) * pageW + px] = cut ? new Color32(190, 190, 190, 255) : img[y * cardPx + x];
                    }
            }
            var tex = new Texture2D(pageW, pageH, TextureFormat.RGB24, false);
            tex.SetPixels32(page);
            tex.Apply();
            var path = $"{CardsDir}/PrintSheet_A4_300dpi.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        }

        static (NodeRenderer, PodRenderer) CreatePrefabs(VisualTheme theme)
        {
            var nodeGo = VisualFactory.CreateNode(theme, null).gameObject;
            var nodePrefab = PrefabUtility.SaveAsPrefabAsset(nodeGo, PrefabsDir + "/Node.prefab").GetComponent<NodeRenderer>();
            Object.DestroyImmediate(nodeGo);
            var podGo = VisualFactory.CreatePod(theme, null).gameObject;
            var podPrefab = PrefabUtility.SaveAsPrefabAsset(podGo, PrefabsDir + "/Pod.prefab").GetComponent<PodRenderer>();
            Object.DestroyImmediate(podGo);
            return (nodePrefab, podPrefab);
        }

        // ------------------------------------------------------------------ scene

        static void BuildScene(VisualTheme theme, NodeRenderer nodePrefab, PodRenderer podPrefab, Texture2D[] cards, Material videoMat)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var bg = new Color(0.035f, 0.05f, 0.085f);

            // Environment
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.24f, 0.30f, 0.42f);
            RenderSettings.ambientEquatorColor = new Color(0.12f, 0.14f, 0.20f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.06f, 0.08f);
            RenderSettings.skybox = null;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = bg;
            RenderSettings.fogStartDistance = 30f;
            RenderSettings.fogEndDistance = 90f;

            var sun = new GameObject("Key Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.9f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.6f;
            sun.transform.rotation = Quaternion.Euler(52f, -35f, 0f);

            var rim = new GameObject("Rim Light").AddComponent<Light>();
            rim.type = LightType.Directional;
            rim.color = new Color(0.45f, 0.6f, 1f);
            rim.intensity = 0.45f;
            rim.shadows = LightShadows.None;
            rim.transform.rotation = Quaternion.Euler(25f, 150f, 0f);

            // Cluster
            var clusterGo = new GameObject("Cluster");
            var renderer = clusterGo.AddComponent<ClusterRenderer>();
            renderer.theme = theme;
            renderer.nodePrefab = nodePrefab;
            renderer.podPrefab = podPrefab;

            // Camera
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bg;
            cam.fieldOfView = 45f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.allowMSAA = true;
            camGo.transform.SetPositionAndRotation(new Vector3(8f, 9f, -12f), Quaternion.Euler(32f, -35f, 0f));
            var rig = camGo.AddComponent<CameraRig>();
            rig.target = renderer;

            // Data + app logic
            var app = new GameObject("App");
            var clusterManager = app.AddComponent<ClusterManager>();
            var viz = app.AddComponent<VisualizationManager>();
            var hud = app.AddComponent<HudOverlay>();

            // AR module
            var arGo = new GameObject("AR");
            var webcam = arGo.AddComponent<WebcamManager>();
            var tracker = arGo.AddComponent<ImageTracker>();
            tracker.webcam = webcam;
            tracker.cardImages = cards;
            var ar = arGo.AddComponent<ARModeController>();
            ar.arCamera = cam;
            ar.webcam = webcam;
            ar.tracker = tracker;
            ar.cluster = renderer;
            ar.desktopRig = rig;
            ar.videoMaterial = videoMat;

            viz.clusterManager = clusterManager;
            viz.clusterRenderer = renderer;
            viz.cameraRig = rig;
            viz.arMode = ar;
            viz.tracker = tracker;
            viz.mainCamera = cam;

            hud.viz = viz;
            hud.cluster = clusterManager;
            hud.tracker = tracker;
            hud.arMode = ar;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            Debug.Log("[K8sAR] MainScene generated at " + ScenePath);
        }
    }
}
