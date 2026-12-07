using System;
using System.Collections.Generic;
using UnityEngine;

namespace K8sAR.Models
{
    /// <summary>
    /// Raw JSON shape returned by GET /api/cluster on the Express backend.
    /// Field names must match the JSON keys exactly (JsonUtility is used).
    /// "uid" and "namespace" are optional: when the backend does not send them,
    /// identity falls back to the resource name.
    /// </summary>
    [Serializable]
    public class ClusterSnapshot
    {
        public NodeInfo[] nodes;
        public PodInfo[] pods;
    }

    [Serializable]
    public class NodeInfo
    {
        public string uid;
        public string name;
        public string status;
        public string cpu;
        public string memory;

        /// <summary>Stable identity: Kubernetes UID if provided, otherwise the (cluster-unique) node name.</summary>
        public string Key => string.IsNullOrEmpty(uid) ? "node:" + name : uid;

        public bool SameContentAs(NodeInfo other) =>
            other != null && name == other.name && status == other.status &&
            cpu == other.cpu && memory == other.memory;

        public NodeInfo Clone() => (NodeInfo)MemberwiseClone();
    }

    [Serializable]
    public class PodInfo
    {
        public string uid;
        public string name;
        public string @namespace;
        public string node;
        public string status;
        public string ip;

        /// <summary>Stable identity: Kubernetes UID if provided, otherwise namespace/name.</summary>
        public string Key => string.IsNullOrEmpty(uid)
            ? "pod:" + (string.IsNullOrEmpty(@namespace) ? "default" : @namespace) + "/" + name
            : uid;

        public bool IsScheduled => !string.IsNullOrEmpty(node);

        public PodInfo Clone() => (PodInfo)MemberwiseClone();
    }

    /// <summary>Parsing and validation of the backend payload.</summary>
    public static class ClusterJson
    {
        /// <summary>
        /// Parses and normalises a /api/cluster payload.
        /// Throws <see cref="FormatException"/> when the payload is not a valid cluster document,
        /// so callers can keep their last valid state.
        /// </summary>
        public static ClusterSnapshot Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new FormatException("Empty response body");

            ClusterSnapshot snapshot;
            try
            {
                snapshot = JsonUtility.FromJson<ClusterSnapshot>(json);
            }
            catch (Exception e)
            {
                throw new FormatException("Invalid JSON: " + e.Message, e);
            }

            if (snapshot == null || (snapshot.nodes == null && snapshot.pods == null))
                throw new FormatException("JSON does not contain 'nodes' or 'pods'");

            snapshot.nodes = Dedupe(snapshot.nodes, n => n?.name, n => n.Key);
            snapshot.pods = Dedupe(snapshot.pods, p => p?.name, p => p.Key);
            return snapshot;
        }

        // Drops entries without a name and keeps the last occurrence of duplicate keys.
        static T[] Dedupe<T>(T[] items, Func<T, string> name, Func<T, string> key)
        {
            if (items == null) return Array.Empty<T>();
            var byKey = new Dictionary<string, T>();
            var order = new List<string>();
            foreach (var item in items)
            {
                if (item == null || string.IsNullOrEmpty(name(item))) continue;
                var k = key(item);
                if (!byKey.ContainsKey(k)) order.Add(k);
                byKey[k] = item;
            }
            var result = new T[order.Count];
            for (int i = 0; i < order.Count; i++) result[i] = byKey[order[i]];
            return result;
        }
    }
}
