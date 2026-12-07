using System.Collections.Generic;
using K8sAR.AR;
using K8sAR.Models;
using K8sAR.Visualization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace K8sAR.Managers
{
    /// <summary>
    /// Glue between data, 3D view and AR: forwards cluster updates to the renderer,
    /// handles keyboard/mouse input, view modes and AR card switching.
    /// </summary>
    public class VisualizationManager : MonoBehaviour
    {
        public ClusterManager clusterManager;
        public ClusterRenderer clusterRenderer;
        public CameraRig cameraRig;
        public ARModeController arMode;
        public ImageTracker tracker;
        public Camera mainCamera;

        public struct LogEntry { public float Time; public string Text; public Color Color; }

        public readonly List<LogEntry> EventLog = new List<LogEntry>();
        public ResourceView Hovered { get; private set; }
        public bool ShowHelp { get; set; } = true;
        public string Notice { get; private set; }
        float _noticeUntil;

        void Start()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (clusterManager != null) clusterManager.ClusterChanged += OnClusterChanged;
            if (tracker != null) tracker.CardChanged += OnCardChanged;
            ParseAutomationArgs();
        }

        // Automation for verification/demos: -k8sView cluster|node|pod  -k8sScreenshot out.png  -k8sScreenshotAfter 10
        string _screenshotPath;
        float _screenshotAt;

        void ParseAutomationArgs()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                switch (args[i])
                {
                    case "-k8sView":
                        clusterRenderer.SetView(args[i + 1] == "node" ? ViewMode.Nodes : args[i + 1] == "pod" ? ViewMode.Pods : ViewMode.Overview);
                        break;
                    case "-k8sScreenshot": _screenshotPath = args[i + 1]; break;
                    case "-k8sScreenshotAfter": float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _screenshotAt); break;
                }
            }
            if (_screenshotPath != null && _screenshotAt <= 0f) _screenshotAt = 10f;
        }

        void CheckAutomation()
        {
            if (_screenshotPath == null || Time.realtimeSinceStartup < _screenshotAt) return;
            ScreenCapture.CaptureScreenshot(_screenshotPath);
            Debug.Log("[K8sAR] Screenshot saved to " + _screenshotPath);
            _screenshotPath = null;
            Invoke(nameof(QuitAfterScreenshot), 1.5f);
        }

        void QuitAfterScreenshot() => Application.Quit();

        void OnDestroy()
        {
            if (clusterManager != null) clusterManager.ClusterChanged -= OnClusterChanged;
            if (tracker != null) tracker.CardChanged -= OnCardChanged;
        }

        void OnClusterChanged(ClusterDiff diff, ClusterState state)
        {
            bool first = clusterRenderer.Nodes.Count == 0 && clusterRenderer.Pods.Count == 0;
            clusterRenderer.Apply(diff, state);
            if (first)
            {
                Log($"Loaded cluster: {state.Nodes.Count} nodes, {state.Pods.Count} pods", new Color(0.6f, 0.8f, 1f));
                return;
            }
            foreach (var n in diff.AddedNodes) Log($"+ node {n.name}", StatusMapper.ToColor(HealthState.Healthy));
            foreach (var k in diff.RemovedNodes) Log($"- node {Short(k)}", StatusMapper.ToColor(HealthState.Failed));
            foreach (var n in diff.ChangedNodes) Log($"~ node {n.name}: {n.status}", StatusMapper.ToColor(StatusMapper.ForNode(n.status)));
            foreach (var p in diff.AddedPods) Log($"+ pod {p.name}", StatusMapper.ToColor(HealthState.Healthy));
            foreach (var k in diff.RemovedPods) Log($"- pod {Short(k)}", StatusMapper.ToColor(HealthState.Failed));
            foreach (var p in diff.ChangedPods) Log($"~ pod {p.name}: {p.status}", StatusMapper.ToColor(StatusMapper.ForPod(p.status)));
            foreach (var p in diff.ReassignedPods) Log($"> pod {p.name} -> {(string.IsNullOrEmpty(p.node) ? "unscheduled" : p.node)}", new Color(0.6f, 0.8f, 1f));
        }

        static string Short(string key)
        {
            int i = key.LastIndexOfAny(new[] { ':', '/' });
            return i >= 0 ? key.Substring(i + 1) : key;
        }

        void OnCardChanged(CardType? card)
        {
            if (!card.HasValue) { ShowNotice("Card lost - show a card to the webcam"); return; }
            switch (card.Value)
            {
                case CardType.Cluster: clusterRenderer.SetView(ViewMode.Overview); break;
                case CardType.Node: clusterRenderer.SetView(ViewMode.Nodes); break;
                case CardType.Pod: clusterRenderer.SetView(ViewMode.Pods); break;
            }
            ShowNotice("Card detected: " + CardArt.DisplayName(card.Value));
        }

        public void Log(string text, Color color)
        {
            EventLog.Insert(0, new LogEntry { Time = Time.time, Text = text, Color = color });
            if (EventLog.Count > 8) EventLog.RemoveAt(EventLog.Count - 1);
        }

        public void ShowNotice(string text, float seconds = 3f)
        {
            Notice = text;
            _noticeUntil = Time.time + seconds;
        }

        void Update()
        {
            if (Notice != null && Time.time > _noticeUntil) Notice = null;
            CheckAutomation();
            HandleKeyboard();
            UpdateHover();
        }

        void HandleKeyboard()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) clusterRenderer.SetView(ViewMode.Overview);
            if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) clusterRenderer.SetView(ViewMode.Nodes);
            if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) clusterRenderer.SetView(ViewMode.Pods);
            if (kb.hKey.wasPressedThisFrame) ShowHelp = !ShowHelp;
            if (kb.rKey.wasPressedThisFrame && cameraRig != null) cameraRig.ResetView();
            if (kb.tabKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) ToggleAR();
            if (kb.cKey.wasPressedThisFrame && arMode != null && arMode.Active) arMode.webcam.NextCamera();
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (arMode != null && arMode.Active) ToggleAR();
                else Application.Quit();
            }
        }

        public void ToggleAR()
        {
            if (arMode == null) return;
            if (arMode.Active)
            {
                arMode.Exit();
                clusterRenderer.SetView(ViewMode.Overview);
                ShowNotice("3D desktop view");
                return;
            }
            if (arMode.Enter()) ShowNotice("AR mode: show the Kubernetes, Node or Pod card to the webcam", 5f);
            else ShowNotice("AR unavailable: " + (arMode.webcam.LastError ?? "webcam error"), 5f);
        }

        void UpdateHover()
        {
            Hovered = null;
            var mouse = Mouse.current;
            if (mouse == null || mainCamera == null) return;
            var ray = mainCamera.ScreenPointToRay(mouse.position.ReadValue());
            if (Physics.Raycast(ray, out var hit, 500f))
                Hovered = hit.collider.GetComponentInParent<ResourceView>();
        }
    }
}
