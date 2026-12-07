using System;
using K8sAR.AR;
using NUnit.Framework;
using UnityEngine;

namespace K8sAR.Tests
{
    /// <summary>
    /// Renders synthetic webcam frames (card under perspective, reduced contrast, noise, cluttered background)
    /// and checks recognition, orientation and pose recovery.
    /// </summary>
    public class CardDetectorTests
    {
        const int W = 480, H = 270;
        const float Hfov = 60f;
        static float Fx => (W * 0.5f) / Mathf.Tan(Hfov * 0.5f * Mathf.Deg2Rad);

        /// <summary>Renders a frame; cardCorners are the corners of the full card image (incl. white margin): TL, TR, BR, BL.</summary>
        static byte[] Render(CardType type, Vector2[] cardCorners, int seed, float noise = 6f, bool clutter = true)
        {
            var rng = new System.Random(seed);
            var Hinv = Homography.FromUnitSquare(cardCorners[0], cardCorners[1], cardCorners[2], cardCorners[3]).Inverse();
            var img = new byte[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float acc = 0f;
                    for (int s = 0; s < 4; s++)
                    {
                        float px = x + 0.25f + 0.5f * (s % 2), py = y + 0.25f + 0.5f * (s / 2);
                        var uv = Hinv.Map(px, py);
                        float g;
                        if (uv.x >= 0 && uv.x <= 1 && uv.y >= 0 && uv.y <= 1)
                            g = 25f + 200f * CardArt.Gray(CardArt.SampleCard(type, uv.x, uv.y)); // camera-like contrast
                        else
                        {
                            // desk: gradient + dark stripes (clutter) to provoke false candidates
                            g = 90f + 50f * x / W;
                            if (clutter && ((x / 37 + y / 23) % 5 == 0)) g -= 60f;
                        }
                        acc += g;
                    }
                    float v = acc / 4f + (float)(rng.NextDouble() * 2 - 1) * noise;
                    img[y * W + x] = (byte)Mathf.Clamp(v, 0, 255);
                }
            return img;
        }

        static Vector2[] Square(Vector2 center, float size, float angleDeg)
        {
            var r = Quaternion.Euler(0, 0, angleDeg);
            var c = new Vector2[4];
            var offs = new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
            for (int i = 0; i < 4; i++) c[i] = center + (Vector2)(r * (offs[i] * size * 0.5f));
            return c;
        }

        /// <summary>Projects the card (metric marker side S) with pose R,t (OpenCV camera frame).</summary>
        static Vector2[] Project(Matrix4x4 R, Vector3 t, float markerSide)
        {
            float cardSide = markerSide / (1f - 2f * CardArt.ImageMargin);
            var corners = new[] { new Vector3(-1, -1), new Vector3(1, -1), new Vector3(1, 1), new Vector3(-1, 1) };
            var result = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                var p = R.MultiplyVector(corners[i] * cardSide * 0.5f) + t;
                result[i] = new Vector2(Fx * p.x / p.z + W * 0.5f, Fx * p.y / p.z + H * 0.5f);
            }
            return result;
        }

        static Vector2 MarkerCorner(Vector2[] card, float u, float v)
        {
            var Hc = Homography.FromUnitSquare(card[0], card[1], card[2], card[3]);
            float m = CardArt.ImageMargin, s = 1f - 2f * m;
            return Hc.Map(m + u * s, m + v * s);
        }

        CardDetector _detector;
        [SetUp] public void SetUp() => _detector = CardDetector.WithDefaultTemplates();

        [Test]
        public void TemplatesAreDistinct()
        {
            Assert.AreEqual(3, _detector.TemplateCount);
        }

        [TestCase(CardType.Cluster, 0f)]
        [TestCase(CardType.Node, 0f)]
        [TestCase(CardType.Pod, 0f)]
        [TestCase(CardType.Cluster, 90f)]
        [TestCase(CardType.Node, 180f)]
        [TestCase(CardType.Pod, -90f)]
        [TestCase(CardType.Cluster, 23f)]
        [TestCase(CardType.Node, -37f)]
        [TestCase(CardType.Pod, 145f)]
        public void RecognisesCardAtRotation(CardType type, float angle)
        {
            var card = Square(new Vector2(250, 140), 150, angle);
            var dets = _detector.Detect(Render(type, card, 1), W, H);
            Assert.AreEqual(1, dets.Count, "exactly one detection");
            Assert.AreEqual(type, dets[0].Type);
            Assert.Greater(dets[0].Score, 0.7f);
            // Corner 0 must be the card's top-left frame corner -> orientation is recovered.
            var expectedTL = MarkerCorner(card, 0, 0);
            Assert.Less(Vector2.Distance(expectedTL, dets[0].Corners[0]), 4f, $"TL corner {dets[0].Corners[0]} vs {expectedTL}");
        }

        [TestCase(CardType.Cluster, 35f, 10f)]
        [TestCase(CardType.Node, 45f, -20f)]
        [TestCase(CardType.Pod, 50f, 30f)]
        public void RecognisesCardUnderPerspective(CardType type, float tiltX, float yaw)
        {
            var R = Matrix4x4.Rotate(Quaternion.Euler(0, 0, yaw) * Quaternion.Euler(tiltX, 0, 0));
            var card = Project(R, new Vector3(0.02f, 0.01f, 0.35f), 0.08f);
            var dets = _detector.Detect(Render(type, card, 2), W, H);
            Assert.AreEqual(1, dets.Count);
            Assert.AreEqual(type, dets[0].Type);
        }

        [Test]
        public void RecognisesSmallDistantCard()
        {
            var card = Square(new Vector2(100, 200), 52, 10f); // marker ~44 px
            var dets = _detector.Detect(Render(CardType.Pod, card, 3), W, H);
            Assert.AreEqual(1, dets.Count);
            Assert.AreEqual(CardType.Pod, dets[0].Type);
        }

        [Test]
        public void NoFalsePositivesOnClutterAndNoise()
        {
            var offscreen = Square(new Vector2(-1000, -1000), 10, 0);
            for (int seed = 0; seed < 5; seed++)
                Assert.AreEqual(0, _detector.Detect(Render(CardType.Cluster, offscreen, seed, 25f), W, H).Count);
        }

        [Test]
        public void IgnoresPlainBlackFrameWithoutArt()
        {
            // Draw a frame-only card by rendering, then wiping the inner area to white.
            var card = Square(new Vector2(240, 135), 160, 0);
            var img = Render(CardType.Node, card, 4, clutter: false);
            var inner0 = MarkerCorner(card, CardArt.Border + 0.02f, CardArt.Border + 0.02f);
            var inner1 = MarkerCorner(card, 1 - CardArt.Border - 0.02f, 1 - CardArt.Border - 0.02f);
            for (int y = (int)inner0.y; y < inner1.y; y++)
                for (int x = (int)inner0.x; x < inner1.x; x++)
                    img[y * W + x] = 225;
            Assert.AreEqual(0, _detector.Detect(img, W, H).Count);
        }

        [Test]
        public void RecognisesTwoCardsAtOnce()
        {
            var a = Render(CardType.Cluster, Square(new Vector2(120, 135), 130, 5), 5, clutter: false);
            var b = Render(CardType.Pod, Square(new Vector2(360, 135), 130, -8), 6, clutter: false);
            var img = new byte[W * H];
            for (int i = 0; i < img.Length; i++) img[i] = (i % W) < W / 2 ? a[i] : b[i];
            var dets = _detector.Detect(img, W, H);
            Assert.AreEqual(2, dets.Count);
            CollectionAssert.AreEquivalent(new[] { CardType.Cluster, CardType.Pod }, new[] { dets[0].Type, dets[1].Type });
        }

        [Test]
        public void RecoversPose()
        {
            const float side = 0.08f;
            var t = new Vector3(0.03f, -0.02f, 0.40f);                 // OpenCV frame (y down)
            var R = Matrix4x4.Rotate(Quaternion.Euler(0, 0, 15f) * Quaternion.Euler(-40f, 0, 0));
            var card = Project(R, t, side);
            var dets = _detector.Detect(Render(CardType.Cluster, card, 7, noise: 3f), W, H);
            Assert.AreEqual(1, dets.Count);

            Assert.IsTrue(dets[0].H.TryGetPose(side, Fx, Fx, W * 0.5f, H * 0.5f, H, out var pos, out var rot));
            var expectedPos = new Vector3(t.x, -t.y, t.z);             // Unity frame (y up)
            Assert.Less(Vector3.Distance(pos, expectedPos), 0.012f, $"position {pos} vs {expectedPos}");

            Vector3 n = -(Vector3)R.GetColumn(2);                        // card normal towards camera, OpenCV
            var expectedUp = new Vector3(n.x, -n.y, n.z);
            Assert.Less(Vector3.Angle(rot * Vector3.up, expectedUp), 4f, "card normal");
            Vector3 f = -(Vector3)R.GetColumn(1);                        // towards card top edge
            var expectedFwd = new Vector3(f.x, -f.y, f.z);
            Assert.Less(Vector3.Angle(rot * Vector3.forward, expectedFwd), 4f, "card forward");
        }

        [Test]
        public void HomographyRoundTrip()
        {
            var Hm = Homography.FromUnitSquare(new Vector2(10, 20), new Vector2(200, 30), new Vector2(180, 220), new Vector2(15, 190));
            var inv = Hm.Inverse();
            foreach (var uv in new[] { new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.3f, 0.7f) })
            {
                var p = Hm.Map(uv.x, uv.y);
                var back = inv.Map(p.x, p.y);
                Assert.Less(Vector2.Distance(uv, back), 1e-4f);
            }
            Assert.Less(Vector2.Distance(Hm.Map(1, 0), new Vector2(200, 30)), 1e-3f);
            Assert.Less(Vector2.Distance(Hm.Map(0, 1), new Vector2(15, 190)), 1e-3f);
        }

        [Test]
        public void TemplatesFromTextureMatchBuiltInArt()
        {
            // Mirrors how ImageTracker builds templates from the generated card PNGs.
            var tex = CardArt.CreateTexture(CardType.Node, 512);
            try
            {
                var d = new CardDetector();
                float s = 1f - 2f * CardArt.ImageMargin;
                d.AddTemplate(CardType.Node, (u, v) => CardArt.Gray(tex.GetPixelBilinear(CardArt.ImageMargin + u * s, 1f - (CardArt.ImageMargin + v * s))));
                d.AddTemplate(CardType.Pod, (u, v) => CardArt.Gray(CardArt.SampleMarker(CardType.Pod, u, v)));
                var dets = d.Detect(Render(CardType.Node, Square(new Vector2(240, 135), 150, 30), 8), W, H);
                Assert.AreEqual(1, dets.Count);
                Assert.AreEqual(CardType.Node, dets[0].Type);
            }
            finally { UnityEngine.Object.DestroyImmediate(tex); }
        }

        [Test]
        public void DetectionIsFastEnough()
        {
            var img = Render(CardType.Cluster, Square(new Vector2(240, 135), 140, 12), 9);
            _detector.Detect(img, W, H); // warm-up
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 10; i++) _detector.Detect(img, W, H);
            double ms = sw.Elapsed.TotalMilliseconds / 10;
            TestContext.WriteLine($"Detect: {ms:0.0} ms per 480x270 frame");
            Assert.Less(ms, 40, "should comfortably run at webcam frame rate");
        }
    }
}
