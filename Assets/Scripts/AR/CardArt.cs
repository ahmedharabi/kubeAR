using UnityEngine;

namespace K8sAR.AR
{
    public enum CardType { Cluster = 0, Node = 1, Pod = 2 }

    /// <summary>
    /// Geometry and artwork of the printable cards.
    ///
    /// Card layout (fractions of the card image):
    ///   white margin (8%) | thick black square frame | white area with an orientation mark (top-left) and the artwork.
    /// "Marker coordinates" (u, v) run 0..1 across the black frame's outer square, u to the right, v downwards.
    /// The detector finds the frame, rectifies it, and compares the inner area with the card templates.
    /// </summary>
    public static class CardArt
    {
        public const float ImageMargin = 0.08f;       // white margin around the frame, fraction of card image
        public const float Border = 0.14f;            // frame thickness, fraction of marker side
        public const float TemplateMin = 0.17f;       // template region in marker coords
        public const float TemplateMax = 0.83f;
        public const int TemplateSize = 24;
        public const float MarkMin = 0.19f, MarkMax = 0.27f; // orientation square (top-left)

        static readonly Color White = Color.white;
        static readonly Color Black = new Color(0.04f, 0.04f, 0.05f);
        static readonly Color K8sBlue = new Color(0.196f, 0.424f, 0.898f);

        public static string DisplayName(CardType t)
        {
            switch (t)
            {
                case CardType.Cluster: return "Kubernetes (cluster)";
                case CardType.Node: return "Node";
                default: return "Pod";
            }
        }

        /// <summary>Colour of the card at marker coordinates (u, v).</summary>
        public static Color SampleMarker(CardType type, float u, float v)
        {
            if (u < 0f || u > 1f || v < 0f || v > 1f) return White;
            if (u < Border || u > 1f - Border || v < Border || v > 1f - Border) return Black;
            if (u >= MarkMin && u <= MarkMax && v >= MarkMin && v <= MarkMax) return Black;
            switch (type)
            {
                case CardType.Cluster: return ClusterArt(u, v);
                case CardType.Node: return NodeArt(u, v);
                default: return PodArt(u, v);
            }
        }

        /// <summary>Colour at card-image coordinates (x right, y down, 0..1 including the white margin).</summary>
        public static Color SampleCard(CardType type, float x, float y)
        {
            float s = 1f - 2f * ImageMargin;
            return SampleMarker(type, (x - ImageMargin) / s, (y - ImageMargin) / s);
        }

        public static float Gray(Color c) => 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;

        /// <summary>Renders a square card image (2x2 supersampled). Row 0 is the TOP row.</summary>
        public static Color32[] RenderCard(CardType type, int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Color acc = Color.clear;
                    for (int sy = 0; sy < 2; sy++)
                        for (int sx = 0; sx < 2; sx++)
                            acc += SampleCard(type, (x + 0.25f + 0.5f * sx) / size, (y + 0.25f + 0.5f * sy) / size);
                    acc *= 0.25f;
                    acc.a = 1f;
                    px[y * size + x] = acc;
                }
            return px;
        }

        /// <summary>Creates a readable texture of a card (texture row 0 = bottom, as Unity expects).</summary>
        public static Texture2D CreateTexture(CardType type, int size)
        {
            var top = RenderCard(type, size);
            var flipped = new Color32[top.Length];
            for (int y = 0; y < size; y++)
                System.Array.Copy(top, y * size, flipped, (size - 1 - y) * size, size);
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false) { name = "Card_" + type };
            tex.SetPixels32(flipped);
            tex.Apply();
            return tex;
        }

        // ----------------------------------------------------------------- artwork

        // Blue heptagon with a white seven-spoke wheel (a nod to the Kubernetes logo).
        static Color ClusterArt(float u, float v)
        {
            Vector2 p = new Vector2(u - 0.5f, v - 0.53f);
            const float R = 0.28f;
            if (!InsideRegularPolygon(p, 7, R)) return White;
            float r = p.magnitude;
            float a = Mathf.Atan2(p.x, -p.y); // 0 = straight up
            if (r < 0.05f) return White;                          // hub
            if (r > 0.135f && r < 0.17f) return White;            // wheel rim
            if (r < 0.215f)
            {
                float step = Mathf.PI * 2f / 7f;
                float nearest = Mathf.Round(a / step) * step;
                float perp = Mathf.Abs(Mathf.Sin(a - nearest)) * r;
                if (perp < 0.018f) return White;                  // spokes
            }
            return K8sBlue;
        }

        // Server rack with four units and status LEDs.
        static Color NodeArt(float u, float v)
        {
            if (u < 0.34f || u > 0.66f || v < 0.29f || v > 0.80f) return White;
            if (v > 0.77f && (u < 0.37f || u > 0.63f)) return new Color(0.17f, 0.20f, 0.25f); // feet
            if (v > 0.77f) return White;
            for (int i = 0; i < 4; i++)
            {
                float top = 0.33f + i * 0.108f;
                if (v >= top && v <= top + 0.075f && u >= 0.37f && u <= 0.63f)
                {
                    float dx = u - 0.595f, dy = v - (top + 0.0375f);
                    if (dx * dx + dy * dy < 0.016f * 0.016f) return new Color(0.2f, 0.85f, 0.45f);
                    if (u < 0.52f && Mathf.Repeat((v - top) * 60f, 1f) < 0.4f) return new Color(0.25f, 0.29f, 0.35f);
                    return new Color(0.52f, 0.58f, 0.68f);
                }
            }
            return new Color(0.17f, 0.20f, 0.25f);
        }

        // Isometric cube (a container).
        static Color PodArt(float u, float v)
        {
            Vector2 c = new Vector2(0.5f, 0.54f);
            const float s = 0.25f;
            const float k = 0.866f;
            Vector2 top = c + new Vector2(0, -s), ur = c + new Vector2(k * s, -s * 0.5f), lr = c + new Vector2(k * s, s * 0.5f);
            Vector2 bottom = c + new Vector2(0, s), ll = c + new Vector2(-k * s, s * 0.5f), ul = c + new Vector2(-k * s, -s * 0.5f);
            var p = new Vector2(u, v);
            if (InConvex(p, top, ur, c, ul)) return new Color(0.55f, 0.82f, 0.95f);
            if (InConvex(p, ul, c, bottom, ll)) return new Color(0.16f, 0.50f, 0.75f);
            if (InConvex(p, c, ur, lr, bottom)) return new Color(0.07f, 0.30f, 0.50f);
            return White;
        }

        static bool InsideRegularPolygon(Vector2 p, int n, float circumradius)
        {
            float a = Mathf.Atan2(p.x, -p.y);
            float step = Mathf.PI * 2f / n;
            float local = Mathf.Repeat(a + step * 0.5f, step) - step * 0.5f; // angle from nearest vertex
            float apothemDir = Mathf.Abs(local) - step * 0.5f;               // angle from edge normal
            float apothem = circumradius * Mathf.Cos(step * 0.5f);
            return p.magnitude * Mathf.Cos(apothemDir) <= apothem;
        }

        static bool InConvex(Vector2 p, params Vector2[] poly)
        {
            bool? sign = null;
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length];
                float cross = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                if (Mathf.Abs(cross) < 1e-7f) continue;
                bool s = cross > 0;
                if (sign == null) sign = s;
                else if (sign != s) return false;
            }
            return true;
        }
    }
}
