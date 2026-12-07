using System;
using System.Collections.Generic;
using K8sAR.Models;

namespace K8sAR.Managers
{
    /// <summary>Last known cluster state, keyed by resource identity.</summary>
    public class ClusterState
    {
        public readonly Dictionary<string, NodeInfo> Nodes = new Dictionary<string, NodeInfo>();
        public readonly Dictionary<string, PodInfo> Pods = new Dictionary<string, PodInfo>();

        /// <summary>Finds the node a pod is assigned to (pods reference nodes by name).</summary>
        public NodeInfo FindNodeByName(string nodeName)
        {
            if (string.IsNullOrEmpty(nodeName)) return null;
            foreach (var n in Nodes.Values)
                if (n.name == nodeName) return n;
            return null;
        }
    }

    /// <summary>Differences between the previous state and a new snapshot.</summary>
    public class ClusterDiff
    {
        public readonly List<NodeInfo> AddedNodes = new List<NodeInfo>();
        public readonly List<string> RemovedNodes = new List<string>();
        public readonly List<NodeInfo> ChangedNodes = new List<NodeInfo>();

        public readonly List<PodInfo> AddedPods = new List<PodInfo>();
        public readonly List<string> RemovedPods = new List<string>();
        /// <summary>Pods whose status or IP changed (same node).</summary>
        public readonly List<PodInfo> ChangedPods = new List<PodInfo>();
        /// <summary>Pods whose node assignment changed (may also have other changes).</summary>
        public readonly List<PodInfo> ReassignedPods = new List<PodInfo>();

        public bool IsEmpty =>
            AddedNodes.Count == 0 && RemovedNodes.Count == 0 && ChangedNodes.Count == 0 &&
            AddedPods.Count == 0 && RemovedPods.Count == 0 && ChangedPods.Count == 0 &&
            ReassignedPods.Count == 0;

        public override string ToString() =>
            $"nodes +{AddedNodes.Count} -{RemovedNodes.Count} ~{ChangedNodes.Count} | " +
            $"pods +{AddedPods.Count} -{RemovedPods.Count} ~{ChangedPods.Count} moved {ReassignedPods.Count}";

        /// <summary>
        /// Computes the diff and updates <paramref name="state"/> in place to match the snapshot.
        /// </summary>
        public static ClusterDiff Apply(ClusterState state, ClusterSnapshot snapshot)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));

            var diff = new ClusterDiff();

            var seenNodes = new HashSet<string>();
            foreach (var node in snapshot.nodes ?? Array.Empty<NodeInfo>())
            {
                var key = node.Key;
                seenNodes.Add(key);
                if (!state.Nodes.TryGetValue(key, out var old)) diff.AddedNodes.Add(node);
                else if (!old.SameContentAs(node)) diff.ChangedNodes.Add(node);
                state.Nodes[key] = node.Clone();
            }
            foreach (var key in new List<string>(state.Nodes.Keys))
            {
                if (seenNodes.Contains(key)) continue;
                diff.RemovedNodes.Add(key);
                state.Nodes.Remove(key);
            }

            var seenPods = new HashSet<string>();
            foreach (var pod in snapshot.pods ?? Array.Empty<PodInfo>())
            {
                var key = pod.Key;
                seenPods.Add(key);
                if (!state.Pods.TryGetValue(key, out var old)) diff.AddedPods.Add(pod);
                else if (old.node != pod.node) diff.ReassignedPods.Add(pod);
                else if (old.status != pod.status || old.ip != pod.ip) diff.ChangedPods.Add(pod);
                state.Pods[key] = pod.Clone();
            }
            foreach (var key in new List<string>(state.Pods.Keys))
            {
                if (seenPods.Contains(key)) continue;
                diff.RemovedPods.Add(key);
                state.Pods.Remove(key);
            }

            return diff;
        }
    }

    /// <summary>
    /// Connection bookkeeping for the polling loop. Kept free of MonoBehaviour so it can be unit-tested.
    /// On failure the last valid state is preserved untouched.
    /// </summary>
    public class ClusterSync
    {
        public ClusterState State { get; } = new ClusterState();
        public int ConsecutiveFailures { get; private set; }
        public string LastError { get; private set; }
        public DateTime? LastSuccessUtc { get; private set; }
        public bool HasData => LastSuccessUtc.HasValue;
        public bool IsOnline => HasData && ConsecutiveFailures == 0;

        public ClusterDiff ApplySuccess(ClusterSnapshot snapshot, DateTime nowUtc)
        {
            var diff = ClusterDiff.Apply(State, snapshot);
            ConsecutiveFailures = 0;
            LastError = null;
            LastSuccessUtc = nowUtc;
            return diff;
        }

        public void ApplyFailure(string error)
        {
            ConsecutiveFailures++;
            LastError = error;
        }
    }
}
