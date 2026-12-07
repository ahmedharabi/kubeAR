using System.Collections.Generic;
using System.Linq;
using K8sAR.Managers;
using K8sAR.Models;
using K8sAR.Visualization;
using NUnit.Framework;
using UnityEngine;
using static K8sAR.Tests.TestData;

namespace K8sAR.Tests
{
    public class ClusterLayoutTests
    {
        [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(5)] [TestCase(9)] [TestCase(10)]
        public void NodePositionsAreDistinctAndSpaced(int count)
        {
            var pos = Enumerable.Range(0, count).Select(i => ClusterLayout.NodePosition(i, count, 4f)).ToList();
            for (int i = 0; i < count; i++)
                for (int j = i + 1; j < count; j++)
                    Assert.GreaterOrEqual(Vector3.Distance(pos[i], pos[j]), 3.99f);
            var center = pos.Aggregate(Vector3.zero, (a, b) => a + b) / count;
            Assert.Less(Mathf.Abs(center.z), 2.01f, "roughly centred");
        }

        [TestCase(1)] [TestCase(4)] [TestCase(8)] [TestCase(9)] [TestCase(20)]
        public void PodSlotsDoNotOverlapAndSitAboveRack(int count)
        {
            var pos = Enumerable.Range(0, count).Select(i => ClusterLayout.PodLocalPosition(i, count)).ToList();
            foreach (var p in pos) Assert.Greater(p.y, 2.3f, "above the rack");
            for (int i = 0; i < count; i++)
                for (int j = i + 1; j < count; j++)
                    Assert.Greater(Vector3.Distance(pos[i], pos[j]), 0.6f, $"pods {i},{j} overlap");
        }
    }

    public class ClusterRendererTests
    {
        GameObject _go;
        ClusterRenderer _r;
        ClusterState _state;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("cluster");
            _r = _go.AddComponent<ClusterRenderer>();
            _state = new ClusterState();
        }

        [TearDown] public void TearDown() => Object.DestroyImmediate(_go);

        void Apply(ClusterSnapshot s) => _r.Apply(ClusterDiff.Apply(_state, s), _state);

        [Test]
        public void CreatesNodesPodsAndConnections()
        {
            Apply(Baseline());
            Assert.AreEqual(3, _r.Nodes.Count);
            Assert.AreEqual(6, _r.Pods.Count);
            Assert.AreEqual(5, _r.Connections.Count, "unscheduled pod has no connection");
            Assert.AreEqual(3, _go.GetComponentsInChildren<NodeRenderer>().Length);
            Assert.AreEqual(6, _go.GetComponentsInChildren<PodRenderer>().Length);
            Assert.AreEqual(5, _go.GetComponentsInChildren<LineRenderer>().Length);
        }

        [Test]
        public void ConnectionLinksPodToItsNode()
        {
            Apply(Baseline());
            var link = _r.Connections["pod:default/redis-0"];
            Assert.AreEqual("worker2", link.Node.Data.name);
            Assert.AreEqual("redis-0", link.Pod.Data.name);
            var line = link.GetComponent<LineRenderer>();
            Assert.AreEqual(link.Pod.BottomLocalPosition, line.GetPosition(0));
            Assert.AreEqual(link.Node.AnchorLocalPosition, line.GetPosition(line.positionCount - 1));
        }

        [Test]
        public void PodsArePositionedAboveTheirNode()
        {
            Apply(Baseline());
            foreach (var pod in _r.Pods.Values.Where(p => p.Data.IsScheduled))
            {
                var node = _r.Nodes.Values.First(n => n.Data.name == pod.Data.node);
                var offset = pod.TargetLocalPosition - node.TargetLocalPosition;
                Assert.Greater(offset.y, 2.3f);
                Assert.Less(new Vector2(offset.x, offset.z).magnitude, 1.6f, $"{pod.Data.name} near its node");
            }
        }

        [Test]
        public void LabelsShowResourceDetails()
        {
            Apply(Baseline());
            var node = _r.Nodes["node:worker1"];
            StringAssert.Contains("worker1", node.label.text);
            StringAssert.Contains("Ready", node.label.text);
            StringAssert.Contains("2 CPU", node.label.text);
            StringAssert.Contains("2 GiB", node.label.text);
            var pod = _r.Pods["pod:default/nginx-a"];
            StringAssert.Contains("nginx-a", pod.label.text);
            StringAssert.Contains("Running", pod.label.text);
            StringAssert.Contains("10.42.0.1", pod.label.text);
            StringAssert.Contains("worker1", pod.label.text);
        }

        [Test]
        public void UpdatesInPlaceWithoutRecreating()
        {
            Apply(Baseline());
            var nodeBefore = _r.Nodes["node:worker1"];
            var podBefore = _r.Pods["pod:default/nginx-b"];
            Assert.AreEqual(HealthState.Pending, podBefore.Health);

            var next = Baseline();
            next.pods[2].status = "Running"; next.pods[2].ip = "10.42.0.77";
            next.nodes[1].status = "NotReady";
            Apply(next);

            Assert.AreSame(nodeBefore, _r.Nodes["node:worker1"]);
            Assert.AreSame(podBefore, _r.Pods["pod:default/nginx-b"]);
            Assert.AreEqual(HealthState.Healthy, podBefore.Health);
            Assert.AreEqual(HealthState.Failed, nodeBefore.Health);
            StringAssert.Contains("10.42.0.77", podBefore.label.text);
        }

        [Test]
        public void StatusColourAppliedToRenderers()
        {
            Apply(Baseline());
            var pod = _r.Pods["pod:default/job-x"];
            var block = new MaterialPropertyBlock();
            pod.statusRenderers[0].GetPropertyBlock(block);
            var expected = StatusMapper.ToColor(HealthState.Failed);
            var actual = block.GetColor("_Color");
            Assert.Less(Mathf.Abs(expected.r - actual.r) + Mathf.Abs(expected.g - actual.g) + Mathf.Abs(expected.b - actual.b), 0.01f);
        }

        [Test]
        public void RemovesDeletedPodsAndConnections()
        {
            Apply(Baseline());
            var next = Baseline();
            next.pods = next.pods.Where(p => p.name != "nginx-a").ToArray();
            Apply(next);
            Assert.IsFalse(_r.Pods.ContainsKey("pod:default/nginx-a"));
            Assert.IsFalse(_r.Connections.ContainsKey("pod:default/nginx-a"));
            Assert.AreEqual(5, _go.GetComponentsInChildren<PodRenderer>().Length);
            Assert.AreEqual(4, _go.GetComponentsInChildren<LineRenderer>().Length);
        }

        [Test]
        public void ReassignedPodMovesAndRewires()
        {
            Apply(Baseline());
            var pod = _r.Pods["pod:default/nginx-a"];
            var next = Baseline();
            next.pods[1].node = "worker2";
            Apply(next);
            Assert.AreSame(pod, _r.Pods["pod:default/nginx-a"]);
            Assert.AreEqual("worker2", _r.Connections["pod:default/nginx-a"].Node.Data.name);
            var w2 = _r.Nodes["node:worker2"].TargetLocalPosition;
            var offset = pod.TargetLocalPosition - w2;
            Assert.Less(new Vector2(offset.x, offset.z).magnitude, 1.6f);
        }

        [Test]
        public void NodeRemovalOrphansPodsGracefully()
        {
            Apply(Baseline());
            var next = Baseline();
            next.nodes = next.nodes.Where(n => n.name != "worker2").ToArray();
            Apply(next); // pods still claim worker2 (e.g. before eviction)
            Assert.AreEqual(2, _r.Nodes.Count);
            Assert.AreEqual(6, _r.Pods.Count);
            Assert.IsFalse(_r.Connections.ContainsKey("pod:default/redis-0"));
            Assert.AreEqual(3, _r.Connections.Count);
        }

        [Test]
        public void NewNodeAdoptsWaitingPods()
        {
            Apply(Snapshot(new NodeInfo[0], Pod("a", "w9")));
            Assert.AreEqual(0, _r.Connections.Count);
            Apply(Snapshot(new[] { Node("w9") }, Pod("a", "w9")));
            Assert.AreEqual(1, _r.Connections.Count);
        }

        [Test]
        public void EmptyClusterAfterDataClearsScene()
        {
            Apply(Baseline());
            Apply(Snapshot(new NodeInfo[0]));
            Assert.AreEqual(0, _go.GetComponentsInChildren<NodeRenderer>().Length);
            Assert.AreEqual(0, _go.GetComponentsInChildren<PodRenderer>().Length);
            Assert.AreEqual(0, _go.GetComponentsInChildren<LineRenderer>().Length);
        }

        [Test]
        public void NodesViewShowsOnlyRacksSideBySide()
        {
            Apply(Baseline());
            _r.SetView(ViewMode.Nodes);
            Assert.AreEqual(3, _r.Nodes.Values.Count(n => n.gameObject.activeSelf), "all nodes");
            Assert.AreEqual(0, _r.Pods.Values.Count(p => p.gameObject.activeSelf), "no pods");
            Assert.AreEqual(0, _r.Connections.Values.Count(c => c.gameObject.activeSelf), "no lines");
            var zs = _r.Nodes.Values.Select(n => n.TargetLocalPosition.z).Distinct().ToList();
            Assert.AreEqual(1, zs.Count, "one row");
            var xs = _r.Nodes.Values.OrderBy(n => n.Data.name).Select(n => n.TargetLocalPosition.x).ToList();
            CollectionAssert.IsOrdered(xs, "left to right by name");
        }

        [Test]
        public void NodeLabelShowsPodCount()
        {
            Apply(Baseline());
            StringAssert.Contains("2 pods", _r.Nodes["node:worker1"].label.text);
            StringAssert.Contains("1 pod", _r.Nodes["node:master"].label.text);
            StringAssert.DoesNotContain("1 pods", _r.Nodes["node:master"].label.text);
            var next = Baseline();
            next.pods = next.pods.Where(p => p.name != "nginx-a").ToArray();
            Apply(next);
            StringAssert.Contains("1 pod", _r.Nodes["node:worker1"].label.text);
        }

        [Test]
        public void PodsViewShowsOnlyPodsGroupedByNode()
        {
            Apply(Baseline());
            _r.SetView(ViewMode.Pods);
            Assert.AreEqual(0, _r.Nodes.Values.Count(n => n.gameObject.activeSelf), "no racks");
            Assert.AreEqual(6, _r.Pods.Values.Count(p => p.gameObject.activeSelf), "all pods");
            Assert.AreEqual(0, _r.Connections.Values.Count(c => c.gameObject.activeSelf), "no lines");
            Assert.IsTrue(_r.Pods.Values.All(p => p.TargetScale > 1.5f), "enlarged");

            // Pods of the same node share a row (same z); different nodes use different rows.
            float Z(string name) => _r.Pods["pod:default/" + name].TargetLocalPosition.z;
            Assert.AreEqual(Z("nginx-a"), Z("nginx-b"));
            Assert.AreEqual(Z("redis-0"), Z("job-x"));
            Assert.AreNotEqual(Z("nginx-a"), Z("redis-0"));
            Assert.AreNotEqual(Z("coredns-1"), Z("waiting-1"), "unscheduled pods get their own row");
            var all = _r.Pods.Values.Select(p => p.TargetLocalPosition).ToList();
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                    Assert.Greater(Vector3.Distance(all[i], all[j]), 1.5f, "no overlap");
        }

        [Test]
        public void SwitchingViewsKeepsObjectsAndRestoresOverview()
        {
            Apply(Baseline());
            var pod = _r.Pods["pod:default/nginx-a"];
            _r.SetView(ViewMode.Pods);
            _r.SetView(ViewMode.Nodes);
            _r.SetView(ViewMode.Overview);
            Assert.AreSame(pod, _r.Pods["pod:default/nginx-a"]);
            Assert.AreEqual(1f, pod.TargetScale);
            Assert.AreEqual(6, _r.Pods.Values.Count(p => p.gameObject.activeSelf));
            Assert.AreEqual(3, _r.Nodes.Values.Count(n => n.gameObject.activeSelf));
            Assert.AreEqual(5, _r.Connections.Values.Count(c => c.gameObject.activeSelf));
        }

        [Test]
        public void UpdatesWhileInPodsViewStayInPodsView()
        {
            Apply(Baseline());
            _r.SetView(ViewMode.Pods);
            var next = Baseline();
            next.pods = next.pods.Concat(new[] { Pod("new-1", "worker2") }).ToArray();
            Apply(next);
            Assert.IsTrue(_r.Pods["pod:default/new-1"].gameObject.activeSelf);
            Assert.AreEqual(0, _r.Nodes.Values.Count(n => n.gameObject.activeSelf));
            Assert.AreEqual(0, _r.Connections.Values.Count(c => c.gameObject.activeSelf));
        }

        [Test]
        public void BoundsCoverAllContent()
        {
            Apply(Baseline());
            var b = _r.LocalBounds;
            foreach (var n in _r.Nodes.Values) Assert.IsTrue(b.Contains(n.TargetLocalPosition + Vector3.up));
            foreach (var p in _r.Pods.Values) Assert.IsTrue(b.Contains(p.TargetLocalPosition), p.Data.name);
        }

        [Test]
        public void HandlesLargeCluster()
        {
            var nodes = Enumerable.Range(0, 12).Select(i => Node("n" + i)).ToArray();
            var pods = Enumerable.Range(0, 150).Select(i => Pod("p" + i, "n" + (i % 12))).ToArray();
            Apply(Snapshot(nodes, pods));
            Assert.AreEqual(12, _r.Nodes.Count);
            Assert.AreEqual(150, _r.Pods.Count);
            Assert.AreEqual(150, _r.Connections.Count);
        }
    }
}
