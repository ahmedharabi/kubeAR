using System;
using K8sAR.Audio;
using K8sAR.Managers;
using NUnit.Framework;

namespace K8sAR.Tests
{
    public class SfxSynthTests
    {
        static Sfx[] All => (Sfx[])Enum.GetValues(typeof(Sfx));

        [TestCaseSource(nameof(All))]
        public void EffectIsAudibleShortAndClean(Sfx s)
        {
            var b = SfxSynth.Render(s);
            Assert.AreEqual((int)(SfxSynth.Length(s) * SfxSynth.DefaultSampleRate), b.Length);
            Assert.LessOrEqual(SfxSynth.Length(s), 1f, "effects must stay short");
            float peak = 0f;
            foreach (var x in b)
            {
                Assert.IsFalse(float.IsNaN(x) || float.IsInfinity(x));
                peak = Math.Max(peak, Math.Abs(x));
            }
            Assert.AreEqual(SfxSynth.TargetPeak, peak, 1e-4f, "normalised, never clipping");
            Assert.Less(Math.Abs(b[b.Length - 1]), 0.02f, "ends silent (no click)");
            Assert.Less(Math.Abs(b[0]), 0.02f, "starts silent (no click)");
        }

        [Test]
        public void EffectsSoundDifferent()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (var s in All)
            {
                var b = SfxSynth.Render(s);
                Assert.IsTrue(seen.Add(b.Length + ":" + b[b.Length / 3].ToString("F5")), s + " duplicates another effect");
            }
        }

        [Test]
        public void WavHasValidHeader()
        {
            var samples = SfxSynth.Render(Sfx.Click);
            var wav = SfxSynth.ToWav(samples);
            Assert.AreEqual(44 + samples.Length * 2, wav.Length);
            Assert.AreEqual("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
            Assert.AreEqual("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
            Assert.AreEqual(SfxSynth.DefaultSampleRate, BitConverter.ToInt32(wav, 24));
            Assert.AreEqual(samples.Length * 2, BitConverter.ToInt32(wav, 40));
        }
    }

    public class SoundRulesTests
    {
        ClusterSync _sync;
        SoundRules _rules;

        [SetUp]
        public void SetUp()
        {
            _sync = new ClusterSync();
            _rules = new SoundRules();
        }

        Sfx? Update(Models.ClusterSnapshot snapshot) =>
            _rules.OnClusterChanged(_sync.ApplySuccess(snapshot, DateTime.UtcNow), _sync.State);

        static Models.ClusterSnapshot Cluster(string worker1Status = "Ready", params Models.PodInfo[] pods) =>
            TestData.Snapshot(new[] { TestData.Node("cp1"), TestData.Node("worker1", worker1Status) }, pods);

        [Test]
        public void InitialLoadIsSilent()
        {
            Assert.IsNull(Update(TestData.Baseline()), "even with a failed pod in the first snapshot");
        }

        [Test]
        public void NoChangeIsSilent()
        {
            Update(Cluster());
            Assert.IsNull(Update(Cluster()));
        }

        [Test]
        public void PodAddedAndRemoved()
        {
            Update(Cluster());
            Assert.AreEqual(Sfx.PodAdded, Update(Cluster("Ready", TestData.Pod("nginx", "worker1"))));
            Assert.AreEqual(Sfx.PodRemoved, Update(Cluster()));
        }

        [Test]
        public void NodeDownWarnsAndRecoveryChimes()
        {
            Update(Cluster());
            Assert.AreEqual(Sfx.Warning, Update(Cluster("NotReady")));
            Assert.IsNull(Update(Cluster("NotReady")), "stays quiet while still down");
            Assert.AreEqual(Sfx.Recovered, Update(Cluster("Ready")));
        }

        [Test]
        public void PodFailingWarnsAndPendingToRunningIsQuiet()
        {
            Update(Cluster("Ready", TestData.Pod("api", "worker1", "Pending")));
            Assert.IsNull(Update(Cluster("Ready", TestData.Pod("api", "worker1", "Running"))), "normal startup");
            Assert.AreEqual(Sfx.Warning, Update(Cluster("Ready", TestData.Pod("api", "worker1", "Failed"))));
            Assert.AreEqual(Sfx.Recovered, Update(Cluster("Ready", TestData.Pod("api", "worker1", "Running"))));
        }

        [Test]
        public void NewFailedPodWarns()
        {
            Update(Cluster());
            Assert.AreEqual(Sfx.Warning, Update(Cluster("Ready", TestData.Pod("crash", "worker1", "Failed"))));
        }

        [Test]
        public void WarningWinsOverAddedPods()
        {
            Update(Cluster());
            Assert.AreEqual(Sfx.Warning, Update(Cluster("NotReady", TestData.Pod("nginx", "cp1"))));
        }

        [Test]
        public void ConnectionChangesPlayOnce()
        {
            Assert.AreEqual(Sfx.Online, _rules.OnConnection(true));
            Assert.IsNull(_rules.OnConnection(true));
            Assert.AreEqual(Sfx.Offline, _rules.OnConnection(false));
            Assert.IsNull(_rules.OnConnection(false));
            Assert.AreEqual(Sfx.Online, _rules.OnConnection(true));
        }
    }
}
