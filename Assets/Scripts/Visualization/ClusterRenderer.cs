using System.Collections.Generic;
using System.Linq;
using K8sAR.Managers;
using K8sAR.Models;
using UnityEngine;

namespace K8sAR.Visualization
{
    public enum ViewMode { Overview, Nodes, Pods }

    /// <summary>
    /// Owns the 3D objects of the cluster and applies differential updates to them.
    /// Objects are only created/destroyed for added/removed resources; everything else is updated in place.
    /// All content lives under this transform, so moving/scaling it (e.g. onto an AR card) moves the whole cluster.
    /// </summary>
    public class ClusterRenderer : MonoBehaviour
    {
        public VisualTheme theme;
        [Tooltip("Optional. If empty, the model is generated procedurally.")]
        public NodeRenderer nodePrefab;
        [Tooltip("Optional. If empty, the model is generated procedurally.")]
        public PodRenderer podPrefab;
        public float nodeSpacing = 4.4f;
        public bool showGround = true;

        public ViewMode View { get; private set; } = ViewMode.Overview;
        /// <summary>Bounds of the currently visible content, in this transform's local space.</summary>
        public Bounds LocalBounds { get; private set; } = new Bounds(Vector3.up, Vector3.one * 4f);

        public IReadOnlyDictionary<string, NodeRenderer> Nodes => _nodes;
        public IReadOnlyDictionary<string, PodRenderer> Pods => _pods;
        public IReadOnlyDictionary<string, ConnectionRenderer> Connections => _links;

        readonly Dictionary<string, NodeRenderer> _nodes = new Dictionary<string, NodeRenderer>();
        readonly Dictionary<string, PodRenderer> _pods = new Dictionary<string, PodRenderer>();
        readonly Dictionary<string, ConnectionRenderer> _links = new Dictionary<string, ConnectionRenderer>();

        Transform _nodesRoot, _podsRoot, _linksRoot, _ground;
        Material _lineMaterial;
        Vector3 _groundTargetScale, _groundTargetPos;

        VisualTheme Theme => theme != null ? theme : (theme = VisualTheme.RuntimeDefault());

        void EnsureInitialized()
        {
            if (_nodesRoot != null) return;
            _nodesRoot = Child("Nodes");
            _podsRoot = Child("Pods");
            _linksRoot = Child("Connections");
            _lineMaterial = Theme.connection != null ? new Material(Theme.connection) : null;

            if (showGround)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = "Ground";
                DestroyImmediate(g.GetComponent<Collider>());
                g.transform.SetParent(transform, false);
                g.GetComponent<Renderer>().sharedMaterial = Theme.ground;
                _ground = g.transform;
                _groundTargetScale = new Vector3(6f, 0.12f, 6f);
                _groundTargetPos = new Vector3(0f, -0.06f, 0f);
                _ground.localScale = _groundTargetScale;
                _ground.localPosition = _groundTargetPos;
            }
        }

        Transform Child(string n)
        {
            var t = new GameObject(n).transform;
            t.SetParent(transform, false);
            return t;
        }

        // ------------------------------------------------------------------ updates

        ClusterState _lastState;

        /// <summary>Applies a differential update. <paramref name="state"/> is the state after the diff.</summary>
        public void Apply(ClusterDiff diff, ClusterState state)
        {
            EnsureInitialized();
            _lastState = state;

            foreach (var key in diff.RemovedPods) RemovePod(key);
            foreach (var key in diff.RemovedNodes) RemoveNode(key);

            foreach (var n in diff.AddedNodes) GetOrCreateNode(n).SetData(n);
            foreach (var n in diff.ChangedNodes) GetOrCreateNode(n).SetData(n);

            foreach (var p in diff.AddedPods) GetOrCreatePod(p).SetData(p);
            foreach (var p in diff.ChangedPods) GetOrCreatePod(p).SetData(p);
            foreach (var p in diff.ReassignedPods) GetOrCreatePod(p).SetData(p);

            Relayout();
        }

        NodeRenderer GetOrCreateNode(NodeInfo info)
        {
            if (_nodes.TryGetValue(info.Key, out var existing)) return existing;
            var node = nodePrefab != null ? Instantiate(nodePrefab, _nodesRoot) : VisualFactory.CreateNode(Theme, _nodesRoot);
            node.Key = info.Key;
            node.PlaySpawn();
            _nodes[info.Key] = node;
            return node;
        }

        PodRenderer GetOrCreatePod(PodInfo info)
        {
            if (_pods.TryGetValue(info.Key, out var existing)) return existing;
            var pod = podPrefab != null ? Instantiate(podPrefab, _podsRoot) : VisualFactory.CreatePod(Theme, _podsRoot);
            pod.Key = info.Key;
            pod.PlaySpawn();
            _pods[info.Key] = pod;
            return pod;
        }

        void RemovePod(string key)
        {
            RemoveLink(key);
            if (_pods.TryGetValue(key, out var pod))
            {
                _pods.Remove(key);
                if (pod != null) pod.Despawn();
            }
        }

        void RemoveNode(string key)
        {
            if (_nodes.TryGetValue(key, out var node))
            {
                _nodes.Remove(key);
                if (node != null) node.Despawn();
            }
        }

        void RemoveLink(string podKey)
        {
            if (_links.TryGetValue(podKey, out var link))
            {
                _links.Remove(podKey);
                if (link != null)
                {
                    if (Application.isPlaying) Destroy(link.gameObject);
                    else DestroyImmediate(link.gameObject);
                }
            }
        }

        // ------------------------------------------------------------------ view modes

        public void SetView(ViewMode mode)
        {
            View = mode;
            Relayout();
        }

        public string ViewDescription
        {
            get
            {
                switch (View)
                {
                    case ViewMode.Nodes: return $"Nodes view: {_nodes.Count} nodes";
                    case ViewMode.Pods: return $"Pods view: {_pods.Count} pods";
                    default: return "Cluster overview";
                }
            }
        }

        List<NodeRenderer> SortedNodes() =>
            _nodes.Values.Where(n => n != null && n.Data != null).OrderBy(n => n.Data.name).ToList();

        List<PodRenderer> SortedPods() =>
            _pods.Values.Where(p => p != null && p.Data != null)
                .OrderBy(p => p.Data.node ?? "").ThenBy(p => p.Data.name).ToList();

        // ------------------------------------------------------------------ layout

        /// <summary>
        /// Recomputes target positions, visibility and connections for the current view. Never recreates objects.
        ///   Overview: racks + pods above them + connections.
        ///   Nodes:    only the racks, side by side.
        ///   Pods:     only the pods (enlarged), one row per node.
        /// </summary>
        public void Relayout()
        {
            EnsureInitialized();
            var nodes = SortedNodes();
            var pods = SortedPods();
            var nodeByName = new Dictionary<string, NodeRenderer>();
            foreach (var n in nodes) nodeByName[n.Data.name] = n;

            // Pod count per node, shown on the rack labels.
            var podCount = new Dictionary<string, int>();
            foreach (var p in pods)
                if (p.Data.IsScheduled) podCount[p.Data.node] = podCount.TryGetValue(p.Data.node, out var c) ? c + 1 : 1;
            foreach (var n in nodes) n.SetPodCount(podCount.TryGetValue(n.Data.name, out var c) ? c : 0);

            bool showNodes = View != ViewMode.Pods;
            bool showPods = View != ViewMode.Nodes;
            var bounds = new Bounds(Vector3.up, Vector3.zero);
            bool any = false;
            void Add(Vector3 center, Vector3 size)
            {
                var b = new Bounds(center, size);
                if (any) bounds.Encapsulate(b); else { bounds = b; any = true; }
            }

            // ---- nodes
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                n.gameObject.SetActive(showNodes);
                if (!showNodes) continue;
                var pos = View == ViewMode.Nodes
                    ? ClusterLayout.RowPosition(i, nodes.Count, ClusterLayout.NodesViewSpacing, ClusterLayout.NodesPerRow)
                    : ClusterLayout.NodePosition(i, nodes.Count, nodeSpacing);
                n.SetTarget(pos, false);
                Add(pos + Vector3.up * 1.6f, new Vector3(2.4f, 3.2f, 2.0f));
            }

            // ---- pods
            foreach (var p in pods)
            {
                p.gameObject.SetActive(showPods);
                NodeRenderer parent = null;
                if (p.Data.IsScheduled) nodeByName.TryGetValue(p.Data.node, out parent);
                p.ParentNodeKey = parent != null ? parent.Key : null;
                p.TargetScale = View == ViewMode.Pods ? ClusterLayout.PodsViewScale : 1f;
                if (parent == null) RemoveLink(p.Key);
            }

            if (View == ViewMode.Overview)
                LayoutOverviewPods(pods, nodeByName, Add, ref bounds, ref any);
            else
                foreach (var link in _links.Values) link.gameObject.SetActive(false);

            if (View == ViewMode.Pods)
            {
                // One group per node (by name), unscheduled pods last; each group starts a new row.
                var groups = pods.GroupBy(p => p.ParentNodeKey != null ? p.Data.node : null)
                                 .OrderBy(g => g.Key == null ? 1 : 0).ThenBy(g => g.Key).ToList();
                var rows = new List<List<PodRenderer>>();
                foreach (var g in groups)
                {
                    var list = g.ToList();
                    for (int i = 0; i < list.Count; i += ClusterLayout.PodsPerRow)
                        rows.Add(list.GetRange(i, Mathf.Min(ClusterLayout.PodsPerRow, list.Count - i)));
                }
                for (int r = 0; r < rows.Count; r++)
                    for (int i = 0; i < rows[r].Count; i++)
                    {
                        var pos = ClusterLayout.PodsViewPosition(r, rows.Count, i, rows[r].Count);
                        rows[r][i].SetTarget(pos, false);
                        Add(pos, Vector3.one * 0.9f * ClusterLayout.PodsViewScale);
                    }
            }

            if (!any) bounds = new Bounds(Vector3.up, Vector3.one * 4f);
            LocalBounds = bounds;

            if (_ground != null)
            {
                _groundTargetScale = new Vector3(bounds.size.x + 1.6f, 0.12f, bounds.size.z + 1.6f);
                _groundTargetPos = new Vector3(bounds.center.x, -0.06f, bounds.center.z);
                if (!Application.isPlaying) { _ground.localScale = _groundTargetScale; _ground.localPosition = _groundTargetPos; }
            }
        }

        /// <summary>Overview: pods hover in rings above their rack, connected by lines; unknown-node pods wait in front.</summary>
        void LayoutOverviewPods(List<PodRenderer> pods, Dictionary<string, NodeRenderer> nodeByName,
                                System.Action<Vector3, Vector3> add, ref Bounds bounds, ref bool any)
        {
            var groups = new Dictionary<NodeRenderer, List<PodRenderer>>();
            var unscheduled = new List<PodRenderer>();
            foreach (var pod in pods)
            {
                NodeRenderer parent = null;
                if (pod.Data.IsScheduled) nodeByName.TryGetValue(pod.Data.node, out parent);
                if (parent == null) { unscheduled.Add(pod); continue; }
                if (!groups.TryGetValue(parent, out var list)) groups[parent] = list = new List<PodRenderer>();
                list.Add(pod);
            }

            foreach (var kv in groups)
            {
                var nodePos = kv.Key.TargetLocalPosition;
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    var pod = kv.Value[i];
                    var pos = nodePos + ClusterLayout.PodLocalPosition(i, kv.Value.Count);
                    pod.SetTarget(pos, false);
                    add(pos, Vector3.one * 0.8f);

                    if (!_links.TryGetValue(pod.Key, out var link))
                        _links[pod.Key] = link = ConnectionRenderer.Create(_linksRoot, _lineMaterial);
                    link.gameObject.SetActive(true);
                    link.Bind(pod, kv.Key);
                }
            }

            float frontZ = any ? bounds.min.z - 1.2f : 0f;
            for (int i = 0; i < unscheduled.Count; i++)
            {
                var pos = ClusterLayout.UnscheduledPosition(i, unscheduled.Count, frontZ);
                unscheduled[i].SetTarget(pos, false);
                add(pos, Vector3.one * 0.8f);
            }
        }

        void Update()
        {
            if (_lineMaterial != null) _lineMaterial.mainTextureOffset = new Vector2(-Time.time * 1.5f, 0f);
            if (_ground != null)
            {
                float k = 1f - Mathf.Exp(-Time.deltaTime * 4f);
                _ground.localScale = Vector3.Lerp(_ground.localScale, _groundTargetScale, k);
                _ground.localPosition = Vector3.Lerp(_ground.localPosition, _groundTargetPos, k);
            }
        }
    }
}
