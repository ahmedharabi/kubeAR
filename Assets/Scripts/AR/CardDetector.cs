using System;
using System.Collections.Generic;
using UnityEngine;

namespace K8sAR.AR
{
    /// <summary>
    /// Dependency-free detector for the printed cards (pure C#, no OpenCV, works in Windows standalone builds).
    ///
    /// Pipeline per frame (grayscale, row 0 = top):
    ///  1. adaptive threshold (local mean via integral image)
    ///  2. connected components of dark pixels
    ///  3. convex hull of each candidate -> best-fit quadrilateral (the black frame)
    ///  4. checks: convex, quad fills its hull, dark frame band vs light inner band
    ///  5. homography -> rectified 24x24 sample of the inner area, for all 4 rotations
    ///  6. normalised cross-correlation against each card template; best match above threshold wins
    /// </summary>
    public class CardDetector
    {
        public struct Detection
        {
            public CardType Type;
            public float Score;
            /// <summary>Frame corners in pixels (x right, y down): card top-left, top-right, bottom-right, bottom-left.</summary>
            public Vector2[] Corners;
            /// <summary>Maps marker coords (unit square) to pixels.</summary>
            public Homography H;
        }

        public float MinScore = 0.55f;
        public float MinMargin = 0.05f;
        public int MinSidePixels = 22;
        public int ThresholdOffset = 12;

        readonly List<(CardType type, float[] template)> _templates = new List<(CardType, float[])>();

        int _w, _h;
        long[] _integral;
        int[] _labels;
        bool[] _dark;
        readonly Stack<int> _stack = new Stack<int>(4096);
        readonly float[] _sample = new float[CardArt.TemplateSize * CardArt.TemplateSize];

        public CardDetector() { }

        /// <summary>Adds a template from a card image function (e.g. <see cref="CardArt.SampleMarker"/> or a texture).</summary>
        public void AddTemplate(CardType type, Func<float, float, float> grayAtMarkerUV)
        {
            int n = CardArt.TemplateSize;
            var t = new float[n * n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    // average 3x3 sub-samples per cell to mimic camera blur
                    float acc = 0f;
                    for (int sj = 0; sj < 3; sj++)
                        for (int si = 0; si < 3; si++)
                        {
                            float u = Mathf.Lerp(CardArt.TemplateMin, CardArt.TemplateMax, (i + (si + 0.5f) / 3f) / n);
                            float v = Mathf.Lerp(CardArt.TemplateMin, CardArt.TemplateMax, (j + (sj + 0.5f) / 3f) / n);
                            acc += grayAtMarkerUV(u, v);
                        }
                    t[j * n + i] = acc / 9f;
                }
            if (Normalize(t)) _templates.Add((type, t));
            else Debug.LogWarning($"[K8sAR] Card template for {type} has no contrast; ignored.");
        }

        /// <summary>Templates generated from the built-in card artwork.</summary>
        public static CardDetector WithDefaultTemplates()
        {
            var d = new CardDetector();
            foreach (CardType t in Enum.GetValues(typeof(CardType)))
            {
                var type = t;
                d.AddTemplate(type, (u, v) => CardArt.Gray(CardArt.SampleMarker(type, u, v)));
            }
            return d;
        }

        public int TemplateCount => _templates.Count;

        public List<Detection> Detect(byte[] gray, int w, int h)
        {
            var results = new List<Detection>();
            if (gray == null || gray.Length < w * h || _templates.Count == 0) return results;
            Prepare(w, h);
            Threshold(gray);
            var comps = Label();

            foreach (var comp in comps)
            {
                if (!TryFitQuad(comp, out var quad, out float quadArea)) continue;
                float fill = comp.Count / quadArea;
                if (fill < 0.08f || fill > 0.8f) continue; // a frame is a ring, not a solid blob

                if (TryIdentify(gray, quad, out var det)) results.Add(det);
            }

            // Drop detections whose centre lies inside a larger detection (e.g. artwork inside a card).
            results.Sort((x, y) => Area(y.Corners).CompareTo(Area(x.Corners)));
            for (int i = results.Count - 1; i >= 0; i--)
            {
                var ci = Centroid(results[i].Corners);
                for (int j = 0; j < i; j++)
                    if (PointInQuad(ci, results[j].Corners)) { results.RemoveAt(i); break; }
            }
            results.Sort((x, y) => y.Score.CompareTo(x.Score));
            return results;
        }

        // ------------------------------------------------------------------ steps

        void Prepare(int w, int h)
        {
            if (w == _w && h == _h && _labels != null) return;
            _w = w; _h = h;
            _integral = new long[(w + 1) * (h + 1)];
            _labels = new int[w * h];
            _dark = new bool[w * h];
        }

        void Threshold(byte[] gray)
        {
            int w = _w, h = _h, W = w + 1;
            for (int y = 0; y < h; y++)
            {
                long row = 0;
                for (int x = 0; x < w; x++)
                {
                    row += gray[y * w + x];
                    _integral[(y + 1) * W + x + 1] = _integral[y * W + x + 1] + row;
                }
            }
            int r = Mathf.Max(6, w / 20);
            for (int y = 0; y < h; y++)
            {
                int y0 = Mathf.Max(0, y - r), y1 = Mathf.Min(h, y + r + 1);
                for (int x = 0; x < w; x++)
                {
                    int x0 = Mathf.Max(0, x - r), x1 = Mathf.Min(w, x + r + 1);
                    long sum = _integral[y1 * W + x1] - _integral[y0 * W + x1] - _integral[y1 * W + x0] + _integral[y0 * W + x0];
                    int area = (x1 - x0) * (y1 - y0);
                    _dark[y * w + x] = gray[y * w + x] * area < sum - (long)ThresholdOffset * area;
                }
            }
        }

        class Component
        {
            public int Label, Count, MinX, MinY, MaxX, MaxY;
        }

        List<Component> Label()
        {
            int w = _w, h = _h;
            Array.Clear(_labels, 0, _labels.Length);
            var comps = new List<Component>();
            int next = 0;
            int minPixels = MinSidePixels * 2;
            for (int start = 0; start < w * h; start++)
            {
                if (!_dark[start] || _labels[start] != 0) continue;
                next++;
                var c = new Component { Label = next, MinX = int.MaxValue, MinY = int.MaxValue, MaxX = -1, MaxY = -1 };
                _labels[start] = next;
                _stack.Push(start);
                while (_stack.Count > 0)
                {
                    int p = _stack.Pop();
                    int x = p % w, y = p / w;
                    c.Count++;
                    if (x < c.MinX) c.MinX = x; if (x > c.MaxX) c.MaxX = x;
                    if (y < c.MinY) c.MinY = y; if (y > c.MaxY) c.MaxY = y;
                    if (x > 0) Visit(p - 1, next);
                    if (x < w - 1) Visit(p + 1, next);
                    if (y > 0) Visit(p - w, next);
                    if (y < h - 1) Visit(p + w, next);
                }
                int bw = c.MaxX - c.MinX + 1, bh = c.MaxY - c.MinY + 1;
                bool touchesEdge = c.MinX == 0 || c.MinY == 0 || c.MaxX == w - 1 || c.MaxY == h - 1;
                if (c.Count >= minPixels && bw >= MinSidePixels && bh >= MinSidePixels && !touchesEdge &&
                    bw < 6 * bh && bh < 6 * bw)
                    comps.Add(c);
            }
            return comps;
        }

        void Visit(int p, int label)
        {
            if (_dark[p] && _labels[p] == 0) { _labels[p] = label; _stack.Push(p); }
        }

        bool TryFitQuad(Component c, out Vector2[] quad, out float quadArea)
        {
            quad = null; quadArea = 0f;
            // Leftmost and rightmost pixel of each row are enough to get the convex hull.
            var pts = new List<Vector2>((c.MaxY - c.MinY + 1) * 2);
            for (int y = c.MinY; y <= c.MaxY; y++)
            {
                int row = y * _w, left = -1, right = -1;
                for (int x = c.MinX; x <= c.MaxX; x++) if (_labels[row + x] == c.Label) { left = x; break; }
                if (left < 0) continue;
                for (int x = c.MaxX; x >= left; x--) if (_labels[row + x] == c.Label) { right = x; break; }
                // pixel corners, so the hull hugs the outer edge
                pts.Add(new Vector2(left, y + 0.5f));
                pts.Add(new Vector2(right + 1, y + 0.5f));
            }
            var hull = ConvexHull(pts);
            if (hull.Count < 4) return false;

            // Diagonal = farthest pair, then the farthest hull points on each side of it.
            int ia = 0, ib = 0; float best = -1f;
            for (int i = 0; i < hull.Count; i++)
                for (int j = i + 1; j < hull.Count; j++)
                {
                    float d = (hull[i] - hull[j]).sqrMagnitude;
                    if (d > best) { best = d; ia = i; ib = j; }
                }
            Vector2 A = hull[ia], C = hull[ib];
            int iB = -1, iD = -1; float maxPos = 0f, maxNeg = 0f;
            for (int i = 0; i < hull.Count; i++)
            {
                float cr = Cross(C - A, hull[i] - A);
                if (cr > maxPos) { maxPos = cr; iB = i; }
                if (cr < maxNeg) { maxNeg = cr; iD = i; }
            }
            if (iB < 0 || iD < 0) return false;
            Vector2 B = hull[iB], D = hull[iD];

            // Refine: the 4th corner can be off when one corner is truncated; good enough for a frame.
            var q = OrderClockwise(new[] { A, B, C, D });
            quadArea = Area(q);
            float hullArea = Area(hull.ToArray());
            if (quadArea < MinSidePixels * MinSidePixels || hullArea <= 0f) return false;
            if (quadArea / hullArea < 0.90f) return false; // hull is not quadrilateral
            for (int i = 0; i < 4; i++)
            {
                float side = (q[(i + 1) % 4] - q[i]).magnitude;
                if (side < MinSidePixels) return false;
                // convexity: consistent turn direction
                if (Cross(q[(i + 1) % 4] - q[i], q[(i + 2) % 4] - q[(i + 1) % 4]) <= 0f) return false;
            }
            // Reject extremely skewed quads (opposite sides must be comparable).
            float s0 = (q[1] - q[0]).magnitude, s1 = (q[2] - q[1]).magnitude, s2 = (q[3] - q[2]).magnitude, s3 = (q[0] - q[3]).magnitude;
            if (Mathf.Max(s0, s2) > 3f * Mathf.Min(s0, s2) || Mathf.Max(s1, s3) > 3f * Mathf.Min(s1, s3)) return false;
            quad = q;
            return true;
        }

        bool TryIdentify(byte[] gray, Vector2[] quad, out Detection det)
        {
            det = default;
            var H0 = Homography.FromUnitSquare(quad[0], quad[1], quad[2], quad[3]);

            // Frame check: dark band inside the outer edge, light band just inside the frame.
            float border = 0f, inner = 0f; int n = 0;
            for (int k = 0; k < 16; k++)
            {
                float t = 0.2f + 0.6f * k / 15f;
                float bo = CardArt.Border * 0.5f, inn = CardArt.Border + 0.025f;
                border += Bilinear(gray, H0.Map(t, bo)) + Bilinear(gray, H0.Map(t, 1 - bo)) + Bilinear(gray, H0.Map(bo, t)) + Bilinear(gray, H0.Map(1 - bo, t));
                inner += Bilinear(gray, H0.Map(t, inn)) + Bilinear(gray, H0.Map(t, 1 - inn)) + Bilinear(gray, H0.Map(1 - inn, t));
                n++;
            }
            border /= 4 * n; inner /= 3 * n;
            if (inner - border < 30f) return false;

            int size = CardArt.TemplateSize;
            float bestScore = -1f; int bestTemplate = -1, bestShift = 0;
            var bestPerType = new Dictionary<CardType, float>();
            for (int shift = 0; shift < 4; shift++)
            {
                var H = Homography.FromUnitSquare(quad[shift], quad[(shift + 1) % 4], quad[(shift + 2) % 4], quad[(shift + 3) % 4]);
                for (int j = 0; j < size; j++)
                    for (int i = 0; i < size; i++)
                    {
                        float u = Mathf.Lerp(CardArt.TemplateMin, CardArt.TemplateMax, (i + 0.5f) / size);
                        float v = Mathf.Lerp(CardArt.TemplateMin, CardArt.TemplateMax, (j + 0.5f) / size);
                        _sample[j * size + i] = Bilinear(gray, H.Map(u, v)) / 255f;
                    }
                if (!Normalize(_sample)) return false;
                for (int t = 0; t < _templates.Count; t++)
                {
                    float s = Dot(_sample, _templates[t].template);
                    var type = _templates[t].type;
                    if (!bestPerType.TryGetValue(type, out var prev) || s > prev) bestPerType[type] = s;
                    if (s > bestScore) { bestScore = s; bestTemplate = t; bestShift = shift; }
                }
            }
            if (bestTemplate < 0 || bestScore < MinScore) return false;
            var bestType = _templates[bestTemplate].type;
            float second = -1f;
            foreach (var kv in bestPerType) if (kv.Key != bestType && kv.Value > second) second = kv.Value;
            if (bestScore - second < MinMargin) return false;

            var corners = new Vector2[4];
            for (int i = 0; i < 4; i++) corners[i] = quad[(bestShift + i) % 4];
            det = new Detection
            {
                Type = bestType,
                Score = bestScore,
                Corners = corners,
                H = Homography.FromUnitSquare(corners[0], corners[1], corners[2], corners[3]),
            };
            return true;
        }

        // ------------------------------------------------------------------ helpers

        float Bilinear(byte[] g, Vector2 p)
        {
            float x = Mathf.Clamp(p.x - 0.5f, 0f, _w - 1.001f), y = Mathf.Clamp(p.y - 0.5f, 0f, _h - 1.001f);
            int x0 = (int)x, y0 = (int)y;
            float fx = x - x0, fy = y - y0;
            int i = y0 * _w + x0;
            float top = g[i] + (g[i + 1] - g[i]) * fx;
            float bot = g[i + _w] + (g[i + _w + 1] - g[i + _w]) * fx;
            return top + (bot - top) * fy;
        }

        /// <summary>Zero mean, unit length. Returns false for flat input.</summary>
        static bool Normalize(float[] v)
        {
            double mean = 0; foreach (var x in v) mean += x; mean /= v.Length;
            double ss = 0;
            for (int i = 0; i < v.Length; i++) { v[i] -= (float)mean; ss += v[i] * v[i]; }
            if (ss < 1e-6) return false;
            float inv = (float)(1.0 / Math.Sqrt(ss));
            for (int i = 0; i < v.Length; i++) v[i] *= inv;
            return true;
        }

        static float Dot(float[] a, float[] b)
        {
            float s = 0f;
            for (int i = 0; i < a.Length; i++) s += a[i] * b[i];
            return s;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static List<Vector2> ConvexHull(List<Vector2> pts)
        {
            pts.Sort((p, q) => p.x != q.x ? p.x.CompareTo(q.x) : p.y.CompareTo(q.y));
            var hull = new List<Vector2>(pts.Count);
            for (int pass = 0; pass < 2; pass++)
            {
                int start = hull.Count;
                for (int k = 0; k < pts.Count; k++)
                {
                    var p = pass == 0 ? pts[k] : pts[pts.Count - 1 - k];
                    while (hull.Count >= start + 2 && Cross(hull[hull.Count - 1] - hull[hull.Count - 2], p - hull[hull.Count - 2]) <= 0)
                        hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
            }
            return hull;
        }

        /// <summary>Clockwise on screen (y down): TL-ish, TR, BR, BL order up to rotation.</summary>
        static Vector2[] OrderClockwise(Vector2[] q)
        {
            var c = Centroid(q);
            var sorted = (Vector2[])q.Clone();
            Array.Sort(sorted, (p1, p2) => Mathf.Atan2(p1.y - c.y, p1.x - c.x).CompareTo(Mathf.Atan2(p2.y - c.y, p2.x - c.x)));
            return sorted;
        }

        static Vector2 Centroid(Vector2[] q)
        {
            Vector2 s = Vector2.zero;
            foreach (var p in q) s += p;
            return s / q.Length;
        }

        static float Area(Vector2[] poly)
        {
            float a = 0f;
            for (int i = 0; i < poly.Length; i++) a += Cross(poly[i], poly[(i + 1) % poly.Length]);
            return Mathf.Abs(a) * 0.5f;
        }

        static bool PointInQuad(Vector2 p, Vector2[] q)
        {
            for (int i = 0; i < 4; i++)
                if (Cross(q[(i + 1) % 4] - q[i], p - q[i]) < 0) return false;
            return true;
        }
    }
}
