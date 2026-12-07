using K8sAR.Models;

namespace K8sAR.Tests
{
    /// <summary>Mock cluster payloads in the exact format of GET /api/cluster.</summary>
    public static class TestData
    {
        public const string SpecExample = @"{
  ""nodes"": [ { ""name"": ""worker1"", ""status"": ""Ready"", ""cpu"": ""2"", ""memory"": ""2048Mi"" } ],
  ""pods"":  [ { ""name"": ""nginx-abc123"", ""node"": ""worker1"", ""status"": ""Running"", ""ip"": ""10.42.0.15"" } ]
}";

        public static NodeInfo Node(string name, string status = "Ready", string uid = null) =>
            new NodeInfo { name = name, status = status, cpu = "2", memory = "2048Mi", uid = uid };

        public static PodInfo Pod(string name, string node, string status = "Running", string ip = "10.42.0.1", string uid = null) =>
            new PodInfo { name = name, node = node, status = status, ip = ip, uid = uid };

        public static ClusterSnapshot Snapshot(NodeInfo[] nodes, params PodInfo[] pods) =>
            new ClusterSnapshot { nodes = nodes, pods = pods };

        /// <summary>Three nodes, mixed pod states, one unscheduled pod.</summary>
        public static ClusterSnapshot Baseline() => Snapshot(
            new[] { Node("master"), Node("worker1"), Node("worker2") },
            Pod("coredns-1", "master"),
            Pod("nginx-a", "worker1"),
            Pod("nginx-b", "worker1", "Pending", ""),
            Pod("redis-0", "worker2"),
            Pod("job-x", "worker2", "Failed"),
            Pod("waiting-1", "", "Pending", ""));
    }
}
