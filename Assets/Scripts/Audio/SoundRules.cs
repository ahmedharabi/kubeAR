using System.Collections.Generic;
using K8sAR.Managers;
using K8sAR.Models;

namespace K8sAR.Audio
{
    /// <summary>
    /// Decides which sound (if any) a cluster update or connection change deserves.
    /// Remembers the last health of every node/pod so it can tell "went down" from "came back".
    /// One update plays at most one sound, by priority: Warning &gt; Recovered &gt; PodAdded &gt; PodRemoved.
    /// </summary>
    public class SoundRules
    {
        readonly Dictionary<string, HealthState> _health = new Dictionary<string, HealthState>();
        bool _loaded;
        bool? _online;

        /// <summary>Sound for a cluster update; null for the initial load or nothing audible.</summary>
        public Sfx? OnClusterChanged(ClusterDiff diff, ClusterState state)
        {
            bool first = !_loaded;
            bool warning = false, recovered = false;

            foreach (var n in state.Nodes.Values)
            {
                var h = StatusMapper.ForNode(n.status);
                if (_health.TryGetValue(n.Key, out var old))
                {
                    if (old == HealthState.Healthy && h != HealthState.Healthy) warning = true;
                    else if (old != HealthState.Healthy && h == HealthState.Healthy) recovered = true;
                }
            }
            foreach (var p in state.Pods.Values)
            {
                var h = StatusMapper.ForPod(p.status);
                if (_health.TryGetValue(p.Key, out var old))
                {
                    if (old != HealthState.Failed && h == HealthState.Failed) warning = true;
                    else if (old == HealthState.Failed && h == HealthState.Healthy) recovered = true;
                }
                else if (!first && h == HealthState.Failed) warning = true; // new pod that is already failing
            }

            _health.Clear();
            foreach (var n in state.Nodes.Values) _health[n.Key] = StatusMapper.ForNode(n.status);
            foreach (var p in state.Pods.Values) _health[p.Key] = StatusMapper.ForPod(p.status);
            _loaded = true;

            if (first) return null;
            if (warning) return Sfx.Warning;
            if (recovered) return Sfx.Recovered;
            if (diff.AddedPods.Count > 0 || diff.AddedNodes.Count > 0) return Sfx.PodAdded;
            if (diff.RemovedPods.Count > 0 || diff.RemovedNodes.Count > 0) return Sfx.PodRemoved;
            return null;
        }

        /// <summary>Sound when the backend connection changes (also once at startup).</summary>
        public Sfx? OnConnection(bool online)
        {
            if (_online == online) return null;
            _online = online;
            return online ? Sfx.Online : Sfx.Offline;
        }
    }
}
