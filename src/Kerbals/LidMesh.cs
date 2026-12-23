// The shape of the skin around one eye: a soft rim that flows into the face, an upper and a lower lid that come out from
// under it, and the lashes on the edge of the upper lid. Modelled after the kerbals of KSP2.
// Pure maths, so it can be tested and drawn without the game. Eyelids turns it into Unity meshes.
//
// Everything is in the space of the eye: the eyeball is a ball of radius 1 and +Z is where the eye points. The stock head
// is not square to that, so there is a second set of axes for the face around the eye. There the skin is almost flat.
using System;

namespace Lonapse
{
    /// <summary>What was measured on the stock head, for one eye.</summary>
    public sealed class EyeShape
    {
        public bool female;
        public int outer;                   // -1 or 1, the side of X where the outer corner is
        public float reach;                 // the pupil stays inside this radius
        public float nx, ny, nz;            // the way the face points
        // height of the face above the middle of the eye: h + hx x + hy y + hxx x² + hxy xy + hyy y²
        public float h, hx, hy, hxx, hxy, hyy;
        public float ux, uy, u0, vx, vy, v0;    // place on the face to texture
    }

    public sealed class LidMesh
    {
        const int RimCols = 32, RimRows = 9, LidCols = 20, LidRows = 8, LashCols = 48, LashRows = 5;
        const float Deg = (float)(Math.PI / 180);
        /// <summary>How far under and over the middle the lids meet, in degrees. They overlap a little.</summary>
        public const float ShutUp = 15f, ShutLow = 11f;
        /// <summary>The edge of the rim goes on this far into the head. In a big grin the cheek drops up to 0.28 away from it.</summary>
        public const float Skirt = 0.32f;
        const float Tilt = 20f;                 // degrees at a slant of 1
        const float Ball = 1.045f;              // radius of the lid at the side, where no pupil comes

        public readonly EyeShape eye;
        /// <summary>x, y, z after each other. The rim is first and never changes.</summary>
        public readonly float[] skin, skinN, lash, lashN;
        public readonly float[] skinUv;         // u, v
        public readonly int[] skinTri, lashTri;
        readonly float xx, xy, xz, yx, yy, yz;  // the X and Y axis of the face
        readonly float rim;                     // radians, from the face axis to the inner edge of the rim
        const int LidStart = (RimCols + 1) * RimRows, LidSize = (LidCols + 1) * LidRows;

        public LidMesh(EyeShape e)
        {
            eye = e;
            float l = (float)Math.Sqrt(1 - e.ny * e.ny);
            yx = -e.nx * e.ny / l; yy = l; yz = -e.nz * e.ny / l;
            xx = yy * e.nz - yz * e.ny; xy = yz * e.nx - yx * e.nz; xz = yx * e.ny - yy * e.nx;
            rim = (float)Math.Acos(e.h) - 1f * Deg;
            int n = LidStart + 2 * LidSize;
            skin = new float[n * 3]; skinN = new float[n * 3]; skinUv = new float[n * 2];
            lash = new float[(LashCols + 1) * LashRows * 3]; lashN = new float[lash.Length];
            var tri = new System.Collections.Generic.List<int>();
            Rim();
            Grid(tri, 0, RimCols, RimRows, false, false);
            Grid(tri, LidStart, LidCols, LidRows, true, false);
            Grid(tri, LidStart + LidSize, LidCols, LidRows, false, false);
            skinTri = tri.ToArray();
            tri.Clear();
            Grid(tri, 0, LashCols, LashRows, false, true);
            lashTri = tri.ToArray();
            float u, v;
            FaceUv(0f, 1.5f, out u, out v);
            for (int i = LidStart; i < n; i++) { skinUv[i * 2] = u; skinUv[i * 2 + 1] = v; }
            // the skirt has the light of the skin next to it, so it does not show as a dark wall
            Normals(skin, skinN, 0, RimCols, RimRows - 1, false);
            int row = (RimCols + 1) * 3;
            Array.Copy(skinN, (RimRows - 2) * row, skinN, (RimRows - 1) * row, row);
            Set(0f, 0f, 0f);
        }

        /// <summary>The point is on the outside of a lid, not on the rim or on the edge that lies against the eyeball.</summary>
        public static bool OnLid(int point) { return point >= LidStart && (point - LidStart) % LidSize > LidCols; }

        /// <summary>Puts the lids in a pose. up and low: 0 open, 1 shut. slant 1 is stern, with the inner corner down.
        /// -1 is sad, with the outer corner down.</summary>
        public void Set(float up, float low, float slant)
        {
            Lid(LidStart, up, slant, true);
            Lid(LidStart + LidSize, low, slant * Clamp01(low) * Clamp01(low), false);
            Normals(skin, skinN, LidStart, LidCols, LidRows, true);
            Normals(skin, skinN, LidStart + LidSize, LidCols, LidRows, false);
            Lashes(up, slant);
        }

        /// <summary>The widest opening between the lids, in degrees. 0 or less is shut.</summary>
        public float Opening(float up, float low, float slant)
        {
            float most = -180f, sa = (float)Math.Sin(rim);
            for (int c = 1; c < LidCols; c++)
            {
                float x = sa * (c * 2f / LidCols - 1f);
                most = Math.Max(most, (Edge(x, low, slant * Clamp01(low) * Clamp01(low), false) - Edge(x, up, slant, true)) / Deg);
            }
            return most;
        }

        // ---- the parts ----

        void Rim()
        {
            float ro = eye.female ? 1.34f : 1.32f, sa = (float)Math.Sin(rim), ca = (float)Math.Cos(rim);
            for (int r = 0; r < RimRows; r++)
                for (int c = 0; c <= RimCols; c++)
                {
                    float th = c * 2f * (float)Math.PI / RimCols, cx = (float)Math.Cos(th), cy = (float)Math.Sin(th);
                    float R = Radius(cx * sa, cy * sa, ca) + 0.02f;
                    float rho, z;
                    if (r == 0) { rho = sa * 1.0f; z = ca * 1.0f; }     // the inside, against the eyeball
                    else
                    {
                        // a curve from the edge over the bulge down to the face, where it lies flat on the skin
                        float t = Math.Min(1f, (r - 1f) / (RimRows - 3f)), t2 = t * t, t3 = t2 * t;
                        float a0 = sa * R, a1 = ca * R, b0 = ro, b1 = Height(cx * ro, cy * ro) - 0.03f;
                        float len = b0 - a0;
                        float slope = (Height(cx * ro * 1.02f, cy * ro * 1.02f) - Height(cx * ro, cy * ro)) / (ro * 0.02f);
                        float ma0 = len * 0.9f, ma1 = len * 0.25f, mb0 = len * 1.2f, mb1 = len * 1.2f * slope;
                        float h00 = 2 * t3 - 3 * t2 + 1, h10 = t3 - 2 * t2 + t, h01 = 3 * t2 - 2 * t3, h11 = t3 - t2;
                        rho = h00 * a0 + h10 * ma0 + h01 * b0 + h11 * mb0;
                        z = h00 * a1 + h10 * ma1 + h01 * b1 + h11 * mb1;
                    }
                    if (r == RimRows - 1) { rho -= 0.05f; z -= Skirt; }
                    int i = r * (RimCols + 1) + c;
                    Put(skin, i, cx * rho, cy * rho, z);
                    // the texture near the eye has a shadow and, with women, a painted lash. Take the skin outside it
                    FaceUv(cx * ro, cy * ro, out skinUv[i * 2], out skinUv[i * 2 + 1]);
                }
        }

        /// <summary>The angle of the lid edge around the side axis, for the place x. Negative is up.</summary>
        float Edge(float x, float closed, float slant, bool upper)
        {
            float sa = (float)Math.Sin(rim), q = x / sa;
            float open = RimAngle(x) - 3f * Deg;
            if (upper) open = -open;
            float shut = (upper ? ShutUp : ShutLow) * Deg * (float)Math.Sqrt(Math.Max(0f, 1f - q * q));
            float a = open + (shut - open) * closed;
            // the slant is strongest halfway to the corners, the corners themselves stay in place
            a += -eye.outer * q * (float)Math.Sqrt(Math.Max(0f, 1f - q * q)) * 2f * slant * Tilt * Deg;
            return upper ? Math.Max(a, open) : Math.Min(a, open);
        }

        float RimAngle(float x)
        {
            float sa = (float)Math.Sin(rim), ca = (float)Math.Cos(rim);
            return (float)Math.Atan2(Math.Sqrt(Math.Max(0f, sa * sa - x * x)), ca);
        }

        void Lid(int start, float closed, float slant, bool upper)
        {
            float sa = (float)Math.Sin(rim);
            for (int c = 0; c <= LidCols; c++)
            {
                float x = sa * (float)Math.Sin((c * 2f / LidCols - 1f) * Math.PI * 0.5), cx = (float)Math.Sqrt(1f - x * x);
                float edge = Edge(x, closed, slant, upper), back = RimAngle(x) + 14f * Deg;
                if (upper) back = -back;
                for (int r = 0; r < LidRows; r++)
                {
                    // the first rows round off the edge, so the lid has a thickness
                    float t = r <= 1 ? 0f : r == 2 ? 0.05f : r == 3 ? 0.13f : 0.13f + 0.87f * (r - 3f) / (LidRows - 4f);
                    float a = edge + (back - edge) * t;
                    float y = -(float)Math.Sin(a) * cx, z = (float)Math.Cos(a) * cx;
                    float R = Radius(x, y, z) + (r == 0 ? -0.05f : r == 1 ? 0f : r == 2 ? 0.018f : r == 3 ? 0.012f : 0f);
                    Put(skin, start + r * (LidCols + 1) + c, x * R, y * R, z * R);
                }
            }
        }

        /// <summary>Women have a line that gets thicker to the outside, and long lashes at the outer corner that curl up.
        /// Men have a thin line with a few short stubs.</summary>
        void Lashes(float closed, float slant)
        {
            float sa = (float)Math.Sin(rim);
            for (int c = 0; c <= LashCols; c++)
            {
                float q = (c * 2f / LashCols - 1f) * eye.outer;     // -1 inner corner, 1 outer corner
                float x = sa * 0.985f * eye.outer * (float)Math.Sin(q * Math.PI * 0.5), cx = (float)Math.Sqrt(1f - x * x);
                float o = Smooth((q + 0.9f) / 1.7f);
                float ends = Smooth((1f - Math.Abs(q)) / 0.12f);
                float line = eye.female ? 2.5f + 8f * o : 3f * ends;      // degrees of the lid that are dark
                float length = eye.female ? 0.02f + 0.07f * o : 0.012f * ends;
                if (eye.female)
                    length += Spike(q, 0.40f, 0.06f) * 0.07f + Spike(q, 0.62f, 0.08f) * 0.18f + Spike(q, 0.86f, 0.11f) * 0.36f;
                else
                    length += (Spike(q, -0.36f, 0.05f) + Spike(q, -0.12f, 0.05f) + Spike(q, 0.12f, 0.05f) + Spike(q, 0.36f, 0.05f) + Spike(q, 0.6f, 0.05f)) * 0.085f;
                float a = Edge(x, closed, slant, true);
                for (int r = 0; r < LashRows; r++)
                {
                    float b = r == 0 ? a - line * Deg : r == 1 ? a - line * 0.5f * Deg : a;
                    float y = -(float)Math.Sin(b) * cx, z = (float)Math.Cos(b) * cx;
                    float R = Radius(x, y, z) + 0.03f;
                    float px = x * R, py = y * R, pz = z * R;
                    if (r > 2)
                    {
                        // out from the eye, to the side at the outer corner, and up at the tip
                        float k = (r - 2f) / (LashRows - 3f);
                        float side = eye.female ? eye.outer * Math.Max(0f, q) * 1.1f : eye.outer * q * 0.25f;
                        float dx = x * 0.5f + side, dy = y * 0.5f + (eye.female ? 0.15f + 0.6f * k : 0.35f) * (1f - 1.5f * Clamp01(closed)), dz = z * 0.5f;
                        float d = length * k / (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                        px += dx * d; py += dy * d; pz += dz * d;
                    }
                    int i = r * (LashCols + 1) + c;
                    Put(lash, i, px, py, pz);
                    Put(lashN, i, x, y, z);
                }
            }
        }

        static float Spike(float q, float at, float half)
        {
            float d = 1f - Math.Abs(q - at) / half;
            return d > 0f ? d : 0f;
        }

        // ---- helpers ----

        float Height(float x, float y) { return eye.h + eye.hx * x + eye.hy * y + eye.hxx * x * x + eye.hxy * x * y + eye.hyy * y * y; }

        void FaceUv(float x, float y, out float u, out float v)
        {
            u = eye.ux * x + eye.uy * y + eye.u0;
            v = eye.vx * x + eye.vy * y + eye.v0;
        }

        /// <summary>Radius of the lid for a direction in face axes. In front it leaves room for the pupil.</summary>
        float Radius(float x, float y, float z)
        {
            float front = x * xz + y * yz + z * eye.nz;
            return Ball + (eye.reach - Ball) * Smooth((front - 0.1f) / 0.5f);
        }

        /// <summary>From face axes to the axes of the eye.</summary>
        void Put(float[] a, int i, float x, float y, float z)
        {
            i *= 3;
            a[i] = x * xx + y * yx + z * eye.nx;
            a[i + 1] = x * xy + y * yy + z * eye.ny;
            a[i + 2] = x * xz + y * yz + z * eye.nz;
        }

        static void Grid(System.Collections.Generic.List<int> tri, int start, int cols, int rows, bool flip, bool both)
        {
            for (int r = 0; r + 1 < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    int a = start + r * (cols + 1) + c, b = a + cols + 1;
                    if (!flip || both) { tri.Add(a); tri.Add(b); tri.Add(a + 1); tri.Add(a + 1); tri.Add(b); tri.Add(b + 1); }
                    if (flip || both) { tri.Add(a); tri.Add(a + 1); tri.Add(b); tri.Add(a + 1); tri.Add(b + 1); tri.Add(b); }
                }
        }

        /// <summary>Smooth normals from the neighbours in the grid.</summary>
        void Normals(float[] p, float[] n, int start, int cols, int rows, bool flip)
        {
            bool ring = start == 0;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c <= cols; c++)
                {
                    int i = start + r * (cols + 1) + c;
                    int l = c > 0 ? i - 1 : ring ? i + cols - 1 : i, m = c < cols ? i + 1 : ring ? i - cols + 1 : i;
                    int d = r > 0 ? i - cols - 1 : i, u = r + 1 < rows ? i + cols + 1 : i;
                    float ax = p[u * 3] - p[d * 3], ay = p[u * 3 + 1] - p[d * 3 + 1], az = p[u * 3 + 2] - p[d * 3 + 2];
                    float bx = p[m * 3] - p[l * 3], by = p[m * 3 + 1] - p[l * 3 + 1], bz = p[m * 3 + 2] - p[l * 3 + 2];
                    float x = ay * bz - az * by, y = az * bx - ax * bz, z = ax * by - ay * bx;
                    float len = (float)Math.Sqrt(x * x + y * y + z * z);
                    if (len < 1e-7f) { x = p[i * 3]; y = p[i * 3 + 1]; z = p[i * 3 + 2]; len = (float)Math.Sqrt(x * x + y * y + z * z); }
                    else if (flip) len = -len;
                    n[i * 3] = x / len; n[i * 3 + 1] = y / len; n[i * 3 + 2] = z / len;
                }
        }

        static float Clamp01(float x) { return !(x > 0f) ? 0f : x > 1f ? 1f : x; }
        static float Smooth(float x) { x = Clamp01(x); return x * x * (3f - 2f * x); }
    }

    /// <summary>The two stock heads. All suits, inside and outside, use one of them.</summary>
    public static class EyeShapes
    {
        public static readonly EyeShape[] Male =
        {
            new EyeShape { outer = -1, reach = 1.14f, nx = -0.2147f, ny = -0.0716f, nz = 0.9741f,
                h = 0.2697f, hx = -0.0102f, hy = -0.0007f, hxx = -0.2651f, hxy = 0.0036f, hyy = 0.0056f,
                ux = -0.05399f, uy = 0.00078f, u0 = 0.6168f, vx = 0.00066f, vy = 0.07055f, v0 = 0.4776f },
            new EyeShape { outer = 1, reach = 1.18f, nx = 0.0376f, ny = -0.0756f, nz = 0.9964f,
                h = 0.2479f, hx = 0.0024f, hy = -0.0006f, hxx = -0.3127f, hxy = -0.0006f, hyy = 0.0009f,
                ux = -0.06358f, uy = -0.00231f, u0 = 0.40527f, vx = -0.00187f, vy = 0.08445f, v0 = 0.48725f }
        };
        public static readonly EyeShape[] Female =
        {
            new EyeShape { female = true, outer = -1, reach = 1.17f, nx = -0.5066f, ny = -0.0719f, nz = 0.8592f,
                h = 0.4137f, hx = -0.0118f, hy = -0.007f, hxx = -0.2097f, hxy = -0.0213f, hyy = 0.0014f,
                ux = -0.04145f, uy = -0.00112f, u0 = 0.55998f, vx = 0.00274f, vy = 0.04448f, v0 = 0.56546f },
            new EyeShape { female = true, outer = 1, reach = 1.21f, nx = 0.5032f, ny = -0.0652f, nz = 0.8617f,
                h = 0.5121f, hx = 0.0169f, hy = -0.0013f, hxx = -0.2479f, hxy = 0.0163f, hyy = -0.0138f,
                ux = -0.04688f, uy = 0.00287f, u0 = 0.38819f, vx = -0.00156f, vy = 0.05295f, v0 = 0.5721f }
        };
    }
}
