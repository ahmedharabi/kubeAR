using System;
using K8sAR.AR;
using K8sAR.Models;
using UnityEngine;

namespace K8sAR.Managers
{
    /// <summary>Lightweight IMGUI overlay: connection status, counts, event log, hover details, help.</summary>
    public class HudOverlay : MonoBehaviour
    {
        public VisualizationManager viz;
        public ClusterManager cluster;
        public ImageTracker tracker;
        public ARModeController arMode;

        GUIStyle _panel, _title, _text, _small, _center;
        Texture2D _bg, _dot;

        void EnsureStyles()
        {
            if (_panel != null) return;
            _bg = new Texture2D(1, 1); _bg.SetPixel(0, 0, new Color(0.04f, 0.06f, 0.10f, 0.82f)); _bg.Apply();
            _dot = new Texture2D(1, 1); _dot.SetPixel(0, 0, Color.white); _dot.Apply();
            _panel = new GUIStyle { normal = { background = _bg }, padding = new RectOffset(14, 14, 10, 10) };
            _title = new GUIStyle { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.55f, 0.75f, 1f) }, richText = true };
            _text = new GUIStyle { fontSize = 17, normal = { textColor = new Color(0.9f, 0.93f, 0.97f) }, richText = true, wordWrap = false };
            _small = new GUIStyle(_text) { fontSize = 14, normal = { textColor = new Color(0.7f, 0.75f, 0.82f) } };
            _center = new GUIStyle(_text) { fontSize = 16, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        }

        void OnGUI()
        {
            if (viz == null || cluster == null) return;
            EnsureStyles();
            float scale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 2f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float sw = Screen.width / scale, sh = Screen.height / scale;

            DrawStatusPanel();
            DrawEventLog(sw);
            DrawHover();
            if (viz.ShowHelp) DrawHelp(sh);
            if (!string.IsNullOrEmpty(viz.Notice))
            {
                var r = new Rect(sw * 0.5f - 300, sh - 120, 600, 40);
                GUI.Box(r, GUIContent.none, _panel);
                GUI.Label(r, viz.Notice, _center);
            }
            GUI.matrix = Matrix4x4.identity;
            if (arMode != null && arMode.Active) DrawCardOutline();
        }

        void DrawStatusPanel()
        {
            var sync = cluster.Sync;
            var state = sync.State;
            int ready = 0, healthy = 0, pending = 0, failed = 0, unknown = 0;
            foreach (var n in state.Nodes.Values) if (StatusMapper.ForNode(n.status) == HealthState.Healthy) ready++;
            foreach (var p in state.Pods.Values)
                switch (StatusMapper.ForPod(p.status))
                {
                    case HealthState.Healthy: healthy++; break;
                    case HealthState.Pending: pending++; break;
                    case HealthState.Failed: failed++; break;
                    default: unknown++; break;
                }

            string conn;
            Color connColor;
            if (sync.IsOnline) { conn = "Live"; connColor = StatusMapper.ToColor(HealthState.Healthy); }
            else if (sync.HasData) { conn = $"Backend offline - showing last data (retry #{sync.ConsecutiveFailures})"; connColor = StatusMapper.ToColor(HealthState.Pending); }
            else if (sync.ConsecutiveFailures > 0) { conn = "Cannot reach backend"; connColor = StatusMapper.ToColor(HealthState.Failed); }
            else { conn = "Connecting..."; connColor = StatusMapper.ToColor(HealthState.Unknown); }

            GUILayout.BeginArea(new Rect(16, 16, 540, 300), _panel);
            GUILayout.Label("K8s AR Explorer", _title);
            GUILayout.Space(4);
            GUILayout.Label($"<color=#{ColorUtility.ToHtmlStringRGB(connColor)}>●</color> {conn}", _text);
            GUILayout.Label(cluster.apiUrl, _small);
            if (sync.LastSuccessUtc.HasValue)
                GUILayout.Label($"Last update: {sync.LastSuccessUtc.Value.ToLocalTime():HH:mm:ss}  ·  every {cluster.pollIntervalSeconds:0}s", _small);
            if (sync.LastError != null) GUILayout.Label("<color=#ffb347>" + Trim(sync.LastError, 60) + "</color>", _small);
            GUILayout.Space(6);
            GUILayout.Label($"Nodes  <b>{ready}/{state.Nodes.Count}</b> ready", _text);
            GUILayout.Label($"Pods   <b>{state.Pods.Count}</b>   " +
                            $"<color=#{Hex(HealthState.Healthy)}>{healthy} running</color>  " +
                            $"<color=#{Hex(HealthState.Pending)}>{pending} pending</color>  " +
                            $"<color=#{Hex(HealthState.Failed)}>{failed} failed</color>" +
                            (unknown > 0 ? $"  <color=#{Hex(HealthState.Unknown)}>{unknown} unknown</color>" : ""), _text);
            GUILayout.Space(6);
            string mode = arMode != null && arMode.Active ? "AR" : "3D";
            GUILayout.Label($"<b>{mode}</b>  ·  {viz.clusterRenderer.ViewDescription}", _text);
            if (arMode != null && arMode.Active && tracker != null)
            {
                var card = tracker.Current;
                GUILayout.Label(card.HasValue
                    ? $"Card: <b>{CardArt.DisplayName(card.Value.Type)}</b>  (match {card.Value.Score:0.00}, {tracker.LastProcessMs:0} ms)"
                    : $"No card visible  ({tracker.LastProcessMs:0} ms/frame)", _small);
            }
            GUILayout.EndArea();
        }

        void DrawEventLog(float sw)
        {
            if (viz.EventLog.Count == 0) return;
            float h = 40 + viz.EventLog.Count * 24;
            GUILayout.BeginArea(new Rect(sw - 436, 16, 420, h + 8), _panel);
            GUILayout.Label("Recent changes", _small);
            foreach (var e in viz.EventLog)
            {
                float age = Time.time - e.Time;
                var col = e.Color; col.a = Mathf.Clamp01(1.2f - age / 60f) * 0.7f + 0.3f;
                GUILayout.Label($"<color=#{ColorUtility.ToHtmlStringRGBA(col)}>{Trim(e.Text, 42)}</color>", _text);
            }
            GUILayout.EndArea();
        }

        void DrawHover()
        {
            var h = viz.Hovered;
            if (h == null) return;
            var text = h.Describe();
            if (string.IsNullOrEmpty(text)) return;
            Vector2 m = Event.current.mousePosition;
            var size = _text.CalcSize(new GUIContent(text));
            var r = new Rect(m.x + 18, m.y + 18, size.x + 28, size.y + 20);
            GUI.Box(r, GUIContent.none, _panel);
            GUI.Label(new Rect(r.x + 14, r.y + 10, size.x, size.y), text, _text);
        }

        void DrawHelp(float sh)
        {
            const string help =
                "<b>Controls</b>\n" +
                "Drag mouse: orbit  ·  Scroll: zoom  ·  R: reset camera\n" +
                "1 / 2 / 3: cluster / nodes / pods view\n" +
                "Tab: toggle AR webcam mode  ·  C: next webcam  ·  M: mute sound  ·  H: hide help  ·  Esc: quit";
            var r = new Rect(16, sh - 118, 660, 102);
            GUI.Box(r, GUIContent.none, _panel);
            GUI.Label(new Rect(r.x + 14, r.y + 8, r.width - 28, r.height - 16), help, _small);
        }

        void DrawCardOutline()
        {
            var card = tracker.Current;
            if (!card.HasValue || card.Value.NormalizedCorners == null) return;
            var vr = arMode.VideoScreenRect;
            var col = StatusMapper.ToColor(HealthState.Healthy);
            for (int i = 0; i < 4; i++)
            {
                var p = card.Value.NormalizedCorners[i];
                var s = new Vector2(vr.x + p.x * vr.width, vr.y + p.y * vr.height);
                var c = GUI.color; GUI.color = i == 0 ? Color.cyan : col;
                GUI.DrawTexture(new Rect(s.x - 5, s.y - 5, 10, 10), _dot);
                GUI.color = c;
            }
        }

        static string Hex(HealthState h) => ColorUtility.ToHtmlStringRGB(StatusMapper.ToColor(h));
        static string Trim(string s, int n) => s.Length <= n ? s : s.Substring(0, n - 1) + "…";

        void OnDestroy()
        {
            if (_bg != null) Destroy(_bg);
            if (_dot != null) Destroy(_dot);
        }
    }
}
