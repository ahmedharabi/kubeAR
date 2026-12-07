using System;
using System.Linq;
using K8sAR.API;
using K8sAR.Managers;
using K8sAR.Models;
using NUnit.Framework;
using UnityEngine;
using static K8sAR.Tests.TestData;

namespace K8sAR.Tests
{
    public class ClusterJsonTests
    {
        [Test]
        public void ParsesBackendPayload()
        {
            var s = ClusterJson.Parse(SpecExample);
            Assert.AreEqual(1, s.nodes.Length);
            Assert.AreEqual("worker1", s.nodes[0].name);
            Assert.AreEqual("Ready", s.nodes[0].status);
            Assert.AreEqual("2", s.nodes[0].cpu);
            Assert.AreEqual("2048Mi", s.nodes[0].memory);
            Assert.AreEqual(1, s.pods.Length);
            Assert.AreEqual("nginx-abc123", s.pods[0].name);
            Assert.AreEqual("worker1", s.pods[0].node);
            Assert.AreEqual("Running", s.pods[0].status);
            Assert.AreEqual("10.42.0.15", s.pods[0].ip);
        }

        [Test]
        public void KeyFallsBackToNameWithoutUid()
        {
            var s = ClusterJson.Parse(SpecExample);
            Assert.AreEqual("node:worker1", s.nodes[0].Key);
            Assert.AreEqual("pod:default/nginx-abc123", s.pods[0].Key);
        }

        [Test]
        public void KeyUsesUidWhenPresent()
        {
            var s = ClusterJson.Parse(@"{""nodes"":[{""uid"":""n-1"",""name"":""w""}],""pods"":[{""uid"":""p-1"",""name"":""x"",""namespace"":""kube-system""}]}");
            Assert.AreEqual("n-1", s.nodes[0].Key);
            Assert.AreEqual("p-1", s.pods[0].Key);
            Assert.AreEqual("kube-system", s.pods[0].@namespace);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("not json")]
        [TestCase("<html><body>502 Bad Gateway</body></html>")]
        [TestCase("{}")]
        [TestCase(@"{""error"":""forbidden""}")]
        public void RejectsInvalidPayloads(string body)
        {
            Assert.Throws<FormatException>(() => ClusterJson.Parse(body));
        }

        [Test]
        public void EmptyClusterIsValid()
        {
            var s = ClusterJson.Parse(@"{""nodes"":[],""pods"":[]}");
            Assert.AreEqual(0, s.nodes.Length);
            Assert.AreEqual(0, s.pods.Length);
        }

        [Test]
        public void MissingArrayBecomesEmpty()
        {
            var s = ClusterJson.Parse(@"{""nodes"":[{""name"":""a""}]}");
            Assert.AreEqual(0, s.pods.Length);
        }

        [Test]
        public void DropsNamelessAndDuplicateEntries()
        {
            var s = ClusterJson.Parse(@"{""nodes"":[{""name"":""a"",""status"":""NotReady""},{""name"":""""},{""name"":""a"",""status"":""Ready""}],""pods"":[]}");
            Assert.AreEqual(1, s.nodes.Length);
            Assert.AreEqual("Ready", s.nodes[0].status, "last duplicate wins");
        }
    }

    public class StatusMapperTests
    {
        [TestCase("Ready", HealthState.Healthy)]
        [TestCase("NotReady", HealthState.Failed)]
        [TestCase("Unknown", HealthState.Unknown)]
        [TestCase(null, HealthState.Unknown)]
        public void Nodes(string status, HealthState expected) => Assert.AreEqual(expected, StatusMapper.ForNode(status));

        [TestCase("Running", HealthState.Healthy)]
        [TestCase("Succeeded", HealthState.Healthy)]
        [TestCase("Pending", HealthState.Pending)]
        [TestCase("ContainerCreating", HealthState.Pending)]
        [TestCase("Failed", HealthState.Failed)]
        [TestCase("CrashLoopBackOff", HealthState.Failed)]
        [TestCase("Unknown", HealthState.Unknown)]
        [TestCase("", HealthState.Unknown)]
        public void Pods(string status, HealthState expected) => Assert.AreEqual(expected, StatusMapper.ForPod(status));

        [Test]
        public void ColorsMatchSpec()
        {
            var g = StatusMapper.ToColor(HealthState.Healthy);
            var y = StatusMapper.ToColor(HealthState.Pending);
            var r = StatusMapper.ToColor(HealthState.Failed);
            Assert.That(g.g > g.r && g.g > g.b, "healthy is green");
            Assert.That(y.r > 0.8f && y.g > 0.6f && y.b < 0.3f, "pending is yellow");
            Assert.That(r.r > r.g && r.r > r.b, "failed is red");
        }
    }

    public class ClusterDiffTests
    {
        [Test]
        public void FirstSnapshotAddsEverything()
        {
            var state = new ClusterState();
            var d = ClusterDiff.Apply(state, Baseline());
            Assert.AreEqual(3, d.AddedNodes.Count);
            Assert.AreEqual(6, d.AddedPods.Count);
            Assert.AreEqual(3, state.Nodes.Count);
            Assert.AreEqual(6, state.Pods.Count);
        }

        [Test]
        public void IdenticalSnapshotIsEmptyDiff()
        {
            var state = new ClusterState();
            ClusterDiff.Apply(state, Baseline());
            Assert.IsTrue(ClusterDiff.Apply(state, Baseline()).IsEmpty);
        }

        [Test]
        public void DetectsPodCreationAndDeletion()
        {
            var state = new ClusterState();
            ClusterDiff.Apply(state, Snapshot(new[] { Node("w1") }, Pod("a", "w1"), Pod("b", "w1")));
            var d = ClusterDiff.Apply(state, Snapshot(new[] { Node("w1") }, Pod("a", "w1"), Pod("c", "w1")));
            CollectionAssert.AreEqual(new[] { "c" }, d.AddedPods.Select(p => p.name));
            CollectionAssert.AreEqual(new[] { "pod:default/b" }, d.RemovedPods);
            Assert.AreEqual(0, d.ChangedPods.Count);
            Assert.IsFalse(state.Pods.ContainsKey("pod:default/b"));
        }

        [Test]
        public void DetectsStatusAndIpChanges()
        {
            var state = new ClusterState();
            ClusterDiff.Apply(state, Snapshot(new[] { Node("w1") }, Pod("a", "w1", "Pending", "")));
            var d = ClusterDiff.Apply(state, Snapshot(new[] { Node("w1", "NotReady") }, Pod("a", "w1", "Running", "10.0.0.9")));
            Assert.AreEqual(1, d.ChangedPods.Count);
            Assert.AreEqual(1, d.ChangedNodes.Count);
            Assert.AreEqual("Running", state.Pods["pod:default/a"].status);
            Assert.AreEqual("NotReady", state.Nodes["node:w1"].status);
        }

        [Test]
        public void DetectsReassignment()
        {
            var state = new ClusterState();
            ClusterDiff.Apply(state, Snapshot(new[] { Node("w1"), Node("w2") }, Pod("a", "w1")));
            var d = ClusterDiff.Apply(state, Snapshot(new[] { Node("w1"), Node("w2") }, Pod("a", "w2")));
            Assert.AreEqual(1, d.ReassignedPods.Count);
            Assert.AreEqual(0, d.ChangedPods.Count);
            Assert.AreEqual(0, d.AddedPods.Count);
        }

        [Test]
        public void DetectsNodeRemoval()
        {
            var state = new ClusterState();
            ClusterDiff.Apply(state, Snapshot(new[] { Node("w1"), Node("w2") }));
            var d = ClusterDiff.Apply(state, Snapshot(new[] { Node("w1") }));
            CollectionAssert.AreEqual(new[] { "node:w2" }, d.RemovedNodes);
        }

        [Test]
        public void SameNameNewUidIsReplacement()
        {
            var state = new ClusterState();
            ClusterDiff.Apply(state, Snapshot(new[] { Node("w1") }, Pod("web-0", "w1", uid: "uid-1")));
            var d = ClusterDiff.Apply(state, Snapshot(new[] { Node("w1") }, Pod("web-0", "w1", uid: "uid-2")));
            Assert.AreEqual(1, d.AddedPods.Count);
            CollectionAssert.AreEqual(new[] { "uid-1" }, d.RemovedPods);
        }

        [Test]
        public void StateHoldsCopiesNotReferences()
        {
            var state = new ClusterState();
            var snap = Snapshot(new[] { Node("w1") }, Pod("a", "w1"));
            ClusterDiff.Apply(state, snap);
            snap.pods[0].status = "Failed";
            Assert.AreEqual("Running", state.Pods["pod:default/a"].status);
        }
    }

    public class ClusterManagerTests
    {
        GameObject _go;
        ClusterManager _mgr;

        [SetUp] public void SetUp() { _go = new GameObject("mgr"); _mgr = _go.AddComponent<ClusterManager>(); }
        [TearDown] public void TearDown() => UnityEngine.Object.DestroyImmediate(_go);

        [Test]
        public void FailureKeepsLastValidState()
        {
            _mgr.HandleResult(FetchResult.Ok(Baseline()));
            Assert.IsTrue(_mgr.Sync.IsOnline);

            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Backend unavailable"));
            _mgr.HandleResult(FetchResult.Fail("Cannot connect to destination host"));
            _mgr.HandleResult(FetchResult.Fail("Cannot connect to destination host"));

            Assert.AreEqual(3, _mgr.Sync.State.Nodes.Count, "nodes preserved");
            Assert.AreEqual(6, _mgr.Sync.State.Pods.Count, "pods preserved");
            Assert.AreEqual(2, _mgr.Sync.ConsecutiveFailures);
            Assert.IsFalse(_mgr.Sync.IsOnline);
            Assert.IsTrue(_mgr.Sync.HasData);
            Assert.AreEqual("Cannot connect to destination host", _mgr.Sync.LastError);
        }

        [Test]
        public void RecoversAfterOutage()
        {
            _mgr.HandleResult(FetchResult.Ok(Baseline()));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Backend unavailable"));
            _mgr.HandleResult(FetchResult.Fail("timeout"));
            int changes = 0;
            _mgr.ClusterChanged += (d, s) => changes++;
            _mgr.HandleResult(FetchResult.Ok(Snapshot(new[] { Node("master") }, Pod("coredns-1", "master"))));
            Assert.IsTrue(_mgr.Sync.IsOnline);
            Assert.AreEqual(0, _mgr.Sync.ConsecutiveFailures);
            Assert.AreEqual(1, changes);
            Assert.AreEqual(1, _mgr.Sync.State.Nodes.Count);
        }

        [Test]
        public void RaisesChangeOnlyWhenSomethingChanged()
        {
            int changes = 0;
            _mgr.ClusterChanged += (d, s) => changes++;
            _mgr.HandleResult(FetchResult.Ok(Baseline()));
            _mgr.HandleResult(FetchResult.Ok(Baseline()));
            _mgr.HandleResult(FetchResult.Ok(Baseline()));
            Assert.AreEqual(1, changes);
        }

        [Test]
        public void FirstLoadOfEmptyClusterStillNotifies()
        {
            int changes = 0;
            _mgr.ClusterChanged += (d, s) => changes++;
            _mgr.HandleResult(FetchResult.Ok(Snapshot(new NodeInfo[0])));
            Assert.AreEqual(1, changes);
        }
    }
}

namespace K8sAR.Tests
{
    public class QuantityFormatTests
    {
        [NUnit.Framework.TestCase("4009852Ki", "3.8 GiB")]   // real value from the cluster (cp1)
        [NUnit.Framework.TestCase("2014848Ki", "1.9 GiB")]   // real value from the cluster (workers)
        [NUnit.Framework.TestCase("2048Mi", "2 GiB")]
        [NUnit.Framework.TestCase("512Mi", "512 MiB")]
        [NUnit.Framework.TestCase("16Gi", "16 GiB")]
        [NUnit.Framework.TestCase("weird", "weird")]
        [NUnit.Framework.TestCase(null, "?")]
        public void FormatsMemory(string input, string expected) =>
            NUnit.Framework.Assert.AreEqual(expected, K8sAR.Models.QuantityFormat.Memory(input));
    }
}
