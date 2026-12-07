using UnityEngine;

namespace K8sAR.AR
{
    /// <summary>3x3 projective transform (row-major), double precision.</summary>
    public struct Homography
    {
        public double a, b, c, d, e, f, g, h; // i = 1

        /// <summary>
        /// Maps the unit square to a quad: (0,0)->p0, (1,0)->p1, (1,1)->p2, (0,1)->p3 (Heckbert's closed form).
        /// </summary>
        public static Homography FromUnitSquare(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
        {
            double x0 = p0.x, y0 = p0.y, x1 = p1.x, y1 = p1.y, x2 = p2.x, y2 = p2.y, x3 = p3.x, y3 = p3.y;
            double sx = x0 - x1 + x2 - x3, sy = y0 - y1 + y2 - y3;
            var H = new Homography();
            if (System.Math.Abs(sx) < 1e-9 && System.Math.Abs(sy) < 1e-9)
            {
                H.a = x1 - x0; H.b = x3 - x0; H.c = x0;
                H.d = y1 - y0; H.e = y3 - y0; H.f = y0;
                return H;
            }
            double dx1 = x1 - x2, dx2 = x3 - x2, dy1 = y1 - y2, dy2 = y3 - y2;
            double den = dx1 * dy2 - dx2 * dy1;
            if (System.Math.Abs(den) < 1e-12) den = 1e-12;
            H.g = (sx * dy2 - dx2 * sy) / den;
            H.h = (dx1 * sy - sx * dy1) / den;
            H.a = x1 - x0 + H.g * x1; H.b = x3 - x0 + H.h * x3; H.c = x0;
            H.d = y1 - y0 + H.g * y1; H.e = y3 - y0 + H.h * y3; H.f = y0;
            return H;
        }

        public Vector2 Map(double u, double v)
        {
            double w = g * u + h * v + 1.0;
            return new Vector2((float)((a * u + b * v + c) / w), (float)((d * u + e * v + f) / w));
        }

        /// <summary>Inverse transform (normalised so the last element is 1).</summary>
        public Homography Inverse()
        {
            // adjugate of [[a b c][d e f][g h 1]]
            double A = e - f * h, B = -(d - f * g), C = d * h - e * g;
            double D = -(b - c * h), E = a - c * g, F = -(a * h - b * g);
            double G = b * f - c * e, Hh = -(a * f - c * d), I = a * e - b * d;
            // inverse = adj^T / det ; normalise by I
            return new Homography { a = A / I, b = D / I, c = G / I, d = B / I, e = E / I, f = Hh / I, g = C / I, h = F / I };
        }

        /// <summary>
        /// Recovers the card pose from this homography (unit square -> pixels).
        /// Camera convention of the result is Unity's: x right, y up, z forward.
        /// Returns false if the decomposition is degenerate.
        /// </summary>
        public bool TryGetPose(float cardSide, float fx, float fy, float cx, float cy, int imageHeight,
                               out Vector3 position, out Quaternion rotation)
        {
            position = default; rotation = Quaternion.identity;

            // Metric card coords X,Y (metres, origin at centre, Y down on the card) -> unit square.
            double s = 1.0 / cardSide;
            // Hm = H * A, with A = [[s,0,.5],[0,s,.5],[0,0,1]]
            double m00 = a * s, m01 = b * s, m02 = a * 0.5 + b * 0.5 + c;
            double m10 = d * s, m11 = e * s, m12 = d * 0.5 + e * 0.5 + f;
            double m20 = g * s, m21 = h * s, m22 = g * 0.5 + h * 0.5 + 1.0;

            // K^-1 * Hm (pixel coords: x right, y down)
            Vector3d h1 = new Vector3d((m00 - cx * m20) / fx, (m10 - cy * m20) / fy, m20);
            Vector3d h2 = new Vector3d((m01 - cx * m21) / fx, (m11 - cy * m21) / fy, m21);
            Vector3d h3 = new Vector3d((m02 - cx * m22) / fx, (m12 - cy * m22) / fy, m22);

            double n1 = h1.Length, n2 = h2.Length;
            if (n1 < 1e-12 || n2 < 1e-12) return false;
            double lambda = 2.0 / (n1 + n2);
            if (h3.z * lambda < 0) lambda = -lambda; // card must be in front of the camera

            Vector3d r1 = h1 * lambda, r2 = h2 * lambda, t = h3 * lambda;
            r1 = r1.Normalized;
            r2 = (r2 - r1 * Vector3d.Dot(r1, r2)).Normalized;
            Vector3d r3 = Vector3d.Cross(r1, r2); // into the card (away from the camera)

            // OpenCV camera (y down) -> Unity camera (y up): flip y of every vector.
            Vector3 up = new Vector3((float)-r3.x, (float)r3.y, (float)-r3.z);       // out of the card, towards viewer
            Vector3 forward = new Vector3((float)-r2.x, (float)r2.y, (float)-r2.z);  // towards the card's top edge
            position = new Vector3((float)t.x, (float)-t.y, (float)t.z);
            if (up.sqrMagnitude < 1e-8f || forward.sqrMagnitude < 1e-8f) return false;
            rotation = Quaternion.LookRotation(forward, up);
            return true;
        }

        struct Vector3d
        {
            public double x, y, z;
            public Vector3d(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
            public double Length => System.Math.Sqrt(x * x + y * y + z * z);
            public Vector3d Normalized { get { double l = Length; return new Vector3d(x / l, y / l, z / l); } }
            public static Vector3d operator *(Vector3d v, double k) => new Vector3d(v.x * k, v.y * k, v.z * k);
            public static Vector3d operator -(Vector3d a, Vector3d b) => new Vector3d(a.x - b.x, a.y - b.y, a.z - b.z);
            public static double Dot(Vector3d a, Vector3d b) => a.x * b.x + a.y * b.y + a.z * b.z;
            public static Vector3d Cross(Vector3d a, Vector3d b) =>
                new Vector3d(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        }
    }
}
