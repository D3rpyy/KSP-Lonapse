// The shape of the skin around one eye: a soft rim that flows into the face, an upper and a lower lid that come out from
// under it, and the lashes on the edge of the upper lid. Modelled after the kerbals of KSP2.
// Pure maths, so it can be tested and drawn without the game. Eyelids turns it into Unity meshes.
//
// Everything is in the space of the eye: the eyeball is a ball of radius 1 and +Z is where the eye points. The stock head
// is not square to that, so there is a second set of axes for the face around the eye. There the skin is almost flat.
// The rim lies on the real skin of the head and has its light, its texture and its bones. Only then is there no line where
// the two meet, and the rim goes along when a cheek moves. BonePos and BoneNormal are in the space of the upper jaw bone.
using System;

namespace Lonapse
{
    /// <summary>What was measured on the stock head, for one eye.</summary>
    public sealed class EyeShape
    {
        public bool female;
        public float cx, cy, cz, fx, fy, fz, sx, sy, sz;    // middle, direction and size of the eyeball, in the upper jaw bone
        public int outer;                   // -1 or 1, the side of X where the outer corner is
        public float reach;                 // the pupil stays inside this radius
        public float nx, ny, nz;            // the way the face points
        // height of the face above the middle of the eye: h + hx x + hy y + hxx x² + hxy xy + hyy y²
        public float h, hx, hy, hxx, hxy, hyy;
        public float ux, uy, u0, vx, vy, v0;    // place on the face to texture, for the colour of the lids
    }

    public sealed class LidMesh
    {
        const int RimCols = 40, RimRows = 11, LandRow = 5, LidCols = 20, LidRows = 8, LashCols = 48, LashRows = 5;
        const float Deg = (float)(Math.PI / 180);
        /// <summary>How far under and over the middle the lids meet, in degrees. They overlap a little.</summary>
        public const float ShutUp = 15f, ShutLow = 11f;
        const float Skirt = 0.08f;              // the edge of the rim goes on this far into the head
        const float Lift = 0.012f;              // the rim lies this far above the skin, so the two do not flicker
        const float Show = 3.5f;                  // degrees of the lid that stay in sight when it is open, with the lash line on it
        const float Tilt = 20f;                 // degrees at a slant of 1
        // degrees from the rim to where the lid has all the room for the pupil. An open lid shows its edge, a shut one has to cover more
        const float Room = 25f, RoomShut = 6f;
        const float Ball = 1.03f;              // radius of the lid at the side, where no pupil comes

        public readonly EyeShape eye;
        /// <summary>x, y, z after each other. The rim is first and never changes.</summary>
        public readonly float[] skin, skinN, lash, lashN;
        public readonly float[] skinUv;         // u, v, as on a stock face. LidSkin changes them for a face with hair around the eye
        /// <summary>Per point of the rim: it does not lie on its own place of the texture, but takes the colour from further out.</summary>
        public readonly bool[] inside = new bool[LidStart];
        public readonly int[] skinTri, lashTri;
        /// <summary>The skin again, in the space of the upper jaw bone. Four bones of the head and their weights per point.</summary>
        public readonly float[] bonePos, boneNormal, boneWeight;
        public readonly int[] boneIndex;
        readonly HeadSkin head;
        readonly float[] ax = new float[9];     // the X, Y and Z axis of the eye in the bone
        float[] hp, hn;                         // the head in the space of the eye
        int[] near;                             // the triangles of it around this eye
        readonly float xx, xy, xz, yx, yy, yz;  // the X and Y axis of the face
        readonly float rim;                     // radians, from the face axis to the inner edge of the rim
        /// <summary>The points of the line and the lashes. Women have two rows after them, for the underside of the lid.</summary>
        public const int LashPoints = (LashCols + 1) * LashRows;
        const float Under = 1.5f;               // degrees the line lies in front of that underside
        public const int LidStart = (RimCols + 1) * RimRows, LidSize = (LidCols + 1) * LidRows;

        public LidMesh(EyeShape e, HeadSkin on)
        {
            eye = e;
            head = on;
            Frame();
            float l = (float)Math.Sqrt(1 - e.ny * e.ny);
            yx = -e.nx * e.ny / l; yy = l; yz = -e.nz * e.ny / l;
            xx = yy * e.nz - yz * e.ny; xy = yz * e.nx - yx * e.nz; xz = yx * e.ny - yy * e.nx;
            rim = (float)Math.Acos(e.h) - 1f * Deg;
            int n = LidStart + 2 * LidSize;
            skin = new float[n * 3]; skinN = new float[n * 3]; skinUv = new float[n * 2];
            bonePos = new float[n * 3]; boneNormal = new float[n * 3]; boneWeight = new float[n * 4]; boneIndex = new int[n * 4];
            lash = new float[(LashCols + 1) * (LashRows + (e.female ? 2 : 0)) * 3]; lashN = new float[lash.Length];
            var tri = new System.Collections.Generic.List<int>();
            Rim();
            Grid(tri, 0, RimCols, RimRows, false, false);
            Grid(tri, LidStart, LidCols, LidRows, true, false);
            Grid(tri, LidStart + LidSize, LidCols, LidRows, false, false);
            skinTri = tri.ToArray();
            tri.Clear();
            Grid(tri, 0, LashCols, LashRows, false, true);
            if (e.female) Grid(tri, LashPoints, LashCols, 2, false, true);
            lashTri = tri.ToArray();
            float u, v;
            FaceUv(0f, 1.5f, out u, out v);
            for (int i = LidStart; i < n; i++)
            {
                skinUv[i * 2] = u; skinUv[i * 2 + 1] = v;
                boneIndex[i * 4] = head.jaw; boneWeight[i * 4] = 1f;
            }
            ToBone(0, LidStart);
            hp = hn = null;
            near = null;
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
            ToBone(LidStart, skin.Length / 3);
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

        /// <summary>Out from the edge at the eyeball, over a small bulge, down to the skin of the face and a bit along it.</summary>
        void Rim()
        {
            float sa = (float)Math.Sin(rim), ca = (float)Math.Cos(rim);
            var flat = new float[LidStart * 4];     // the normal of the head and how much of it the rim has
            for (int c = 0; c <= RimCols; c++)
            {
                float th = c * 2f * (float)Math.PI / RimCols, cx = (float)Math.Cos(th), cy = (float)Math.Sin(th);
                float R = Radius(cx * sa, cy * sa, ca, 0f) + 0.012f, r0 = sa * R, z0 = ca * R;
                Hit h = Skin(cx * r0, cy * r0);
                z0 = Math.Max(z0, h.z + 0.03f);
                // where the eye stands further out of the face the slope is longer
                float land = r0 + 0.13f + 0.45f * Math.Max(0f, z0 - h.z);
                // the stock women have a painted lash next to the eye. The skin further out has to cover it
                // that lash is not there on the side of the nose, and the skin can be the real one closer to the eye
                float paint = eye.female ? 1.12f - 0.14f * Smooth(-cx * eye.outer * 1.5f) + 0.34f * Smooth((cy + 0.25f) / 0.6f) * Smooth((cx * eye.outer + 0.9f) / 1.1f) : 1.1f;
                float end = Math.Max(land + 0.12f, eye.female ? paint + 0.04f : 1.3f);
                Hit l = Skin(cx * land, cy * land), m = Skin(cx * (land + 0.05f), cy * (land + 0.05f));
                float len = land - r0, slope = (m.z - l.z) / 0.05f;
                for (int r = 0; r < RimRows; r++)
                {
                    int i = r * (RimCols + 1) + c;
                    float rho, z;
                    if (r == 0) { rho = sa; z = ca; h = Skin(cx * r0, cy * r0); }   // the inside, against the eyeball
                    else if (r <= LandRow)
                    {
                        float t = (r - 1f) / (LandRow - 1f), t2 = t * t, t3 = t2 * t;
                        rho = r0 + len * t;
                        h = Skin(cx * rho, cy * rho);
                        z = (2 * t3 - 3 * t2 + 1) * z0 + (t3 - 2 * t2 + t) * len * 0.25f + (3 * t2 - 2 * t3) * (l.z + Lift) + (t3 - t2) * len * slope;
                        z = Math.Max(z, h.z + Lift);
                    }
                    else
                    {
                        rho = land + (end - land) * Math.Min(1f, (r - LandRow) / (RimRows - 2f - LandRow));
                        h = Skin(cx * rho, cy * rho);
                        z = h.z + Lift * (r < RimRows - 2 ? 1f : 0.3f);
                        if (r == RimRows - 1) z -= Skirt;
                    }
                    Put(skin, i, cx * rho, cy * rho, z);
                    float w = Smooth((rho - r0) / len);
                    flat[i * 4] = h.nx; flat[i * 4 + 1] = h.ny; flat[i * 4 + 2] = h.nz; flat[i * 4 + 3] = w;
                    Bones(i, h, r == 0 ? 0f : 0.45f + 0.55f * Smooth((rho - r0) / (len * 0.35f)));
                    inside[i] = rho < paint;
                    if (inside[i]) h = Skin(cx * paint, cy * paint);
                    skinUv[i * 2] = h.u; skinUv[i * 2 + 1] = h.v;
                }
            }
            Normals(skin, skinN, 0, RimCols, RimRows, false);
            for (int i = 0; i < LidStart; i++)
            {
                float w = flat[i * 4 + 3], x = skinN[i * 3], y = skinN[i * 3 + 1], z = skinN[i * 3 + 2];
                x += (flat[i * 4] - x) * w; y += (flat[i * 4 + 1] - y) * w; z += (flat[i * 4 + 2] - z) * w;
                float d = (float)Math.Sqrt(x * x + y * y + z * z);
                skinN[i * 3] = x / d; skinN[i * 3 + 1] = y / d; skinN[i * 3 + 2] = z / d;
            }
        }

        // ---- the head ----

        struct Hit { public int tri; public float a, b, z, nx, ny, nz, u, v; }

        void Frame()
        {
            float fl = (float)Math.Sqrt(eye.fx * eye.fx + eye.fy * eye.fy + eye.fz * eye.fz), fx = eye.fx / fl, fy = eye.fy / fl, fz = eye.fz / fl;
            const float ux = -0.1305f, uy = 0.9914f;    // up for the head, seen from the bone
            float x = uy * fz, y = -ux * fz, z = ux * fy - uy * fx, l = (float)Math.Sqrt(x * x + y * y + z * z);
            ax[0] = x /= l; ax[1] = y /= l; ax[2] = z /= l;
            ax[3] = fy * z - fz * y; ax[4] = fz * x - fx * z; ax[5] = fx * y - fy * x;
            ax[6] = fx; ax[7] = fy; ax[8] = fz;
            hp = new float[head.p.Length]; hn = new float[hp.Length];
            for (int i = 0; i < hp.Length; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    float s = k == 0 ? eye.sx : k == 1 ? eye.sy : eye.sz;
                    hp[i + k] = ((head.p[i] - eye.cx) * ax[k * 3] + (head.p[i + 1] - eye.cy) * ax[k * 3 + 1] + (head.p[i + 2] - eye.cz) * ax[k * 3 + 2]) / s;
                    hn[i + k] = (head.n[i] * ax[k * 3] + head.n[i + 1] * ax[k * 3 + 1] + head.n[i + 2] * ax[k * 3 + 2]) * s;
                }
            var close = new System.Collections.Generic.List<int>();
            for (int t = 0; t < head.tri.Length; t += 3)
                if (Close(head.tri[t]) || Close(head.tri[t + 1]) || Close(head.tri[t + 2]))
                    for (int k = 0; k < 3; k++) close.Add(head.tri[t + k]);
            near = close.ToArray();
        }

        bool Close(int i) { i *= 3; return hp[i] * hp[i] + hp[i + 1] * hp[i + 1] + hp[i + 2] * hp[i + 2] < 9f; }

        /// <summary>The skin of the head at this place of the face. Without any it gives the fitted height.</summary>
        Hit Skin(float x, float y)
        {
            float ox = x * xx + y * yx, oy = x * xy + y * yy, oz = x * xz + y * yz, dx = eye.nx, dy = eye.ny, dz = eye.nz;
            float guess = Height(x, y);
            var best = new Hit { tri = -1, z = guess, nx = dx, ny = dy, nz = dz };
            FaceUv(x, y, out best.u, out best.v);
            float most = 0.35f;
            int[] tri = near;
            for (int t = 0; t < tri.Length; t += 3)
            {
                int p = tri[t] * 3, q = tri[t + 1] * 3, r = tri[t + 2] * 3;
                float ex = hp[q] - hp[p], ey = hp[q + 1] - hp[p + 1], ez = hp[q + 2] - hp[p + 2];
                float gx = hp[r] - hp[p], gy = hp[r + 1] - hp[p + 1], gz = hp[r + 2] - hp[p + 2];
                float hx = dy * gz - dz * gy, hy = dz * gx - dx * gz, hz = dx * gy - dy * gx, det = ex * hx + ey * hy + ez * hz;
                if (Math.Abs(det) < 1e-9f) continue;
                float sx = ox - hp[p], sy = oy - hp[p + 1], sz = oz - hp[p + 2], a = (sx * hx + sy * hy + sz * hz) / det;
                if (a < -1e-4f || a > 1.0001f) continue;
                float qx = sy * ez - sz * ey, qy = sz * ex - sx * ez, qz = sx * ey - sy * ex, b = (dx * qx + dy * qy + dz * qz) / det;
                if (b < -1e-4f || a + b > 1.0001f) continue;
                float z = (gx * qx + gy * qy + gz * qz) / det, off = Math.Abs(z - guess);
                if (off >= most) continue;      // hair or the inside of the mouth
                most = off;
                best.tri = t; best.a = a; best.b = b; best.z = z;
            }
            if (best.tri < 0) return best;
            int i0 = tri[best.tri], i1 = tri[best.tri + 1], i2 = tri[best.tri + 2];
            float w1 = best.a, w2 = best.b, w0 = 1f - w1 - w2;
            best.u = head.uv[i0 * 2] * w0 + head.uv[i1 * 2] * w1 + head.uv[i2 * 2] * w2;
            best.v = head.uv[i0 * 2 + 1] * w0 + head.uv[i1 * 2 + 1] * w1 + head.uv[i2 * 2 + 1] * w2;
            float nx = hn[i0 * 3] * w0 + hn[i1 * 3] * w1 + hn[i2 * 3] * w2, ny = hn[i0 * 3 + 1] * w0 + hn[i1 * 3 + 1] * w1 + hn[i2 * 3 + 1] * w2;
            float nz = hn[i0 * 3 + 2] * w0 + hn[i1 * 3 + 2] * w1 + hn[i2 * 3 + 2] * w2, l = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (l > 1e-9f) { best.nx = nx / l; best.ny = ny / l; best.nz = nz / l; }
            return best;
        }

        /// <summary>The bones of the skin under this point, for the share w. The rest stays with the eyeball on the upper jaw.</summary>
        void Bones(int i, Hit h, float w)
        {
            var sum = new float[head.bones.Length];
            if (h.tri < 0) w = 0f;
            else
                for (int k = 0; k < 3; k++)
                {
                    int p = near[h.tri + k] * 4;
                    float s = w * (k == 0 ? 1f - h.a - h.b : k == 1 ? h.a : h.b);
                    for (int j = 0; j < 4; j++) sum[head.bone[p + j]] += head.weight[p + j] * s;
                }
            sum[head.jaw] += 1f - w;
            float all = 0f;
            for (int j = 0; j < 4; j++)     // the four strongest, the strongest first
            {
                int b = 0;
                for (int k = 1; k < sum.Length; k++) if (sum[k] > sum[b]) b = k;
                boneIndex[i * 4 + j] = b;
                all += boneWeight[i * 4 + j] = Math.Max(0f, sum[b]);
                sum[b] = -1f;
            }
            for (int j = 0; j < 4; j++) boneWeight[i * 4 + j] /= all;
        }

        void ToBone(int from, int to)
        {
            for (int i = from * 3; i < to * 3; i += 3)
            {
                float x = skin[i] * eye.sx, y = skin[i + 1] * eye.sy, z = skin[i + 2] * eye.sz;
                bonePos[i] = eye.cx + x * ax[0] + y * ax[3] + z * ax[6];
                bonePos[i + 1] = eye.cy + x * ax[1] + y * ax[4] + z * ax[7];
                bonePos[i + 2] = eye.cz + x * ax[2] + y * ax[5] + z * ax[8];
                x = skinN[i] / eye.sx; y = skinN[i + 1] / eye.sy; z = skinN[i + 2] / eye.sz;
                float l = (float)Math.Sqrt(x * x + y * y + z * z);
                x /= l; y /= l; z /= l;
                boneNormal[i] = x * ax[0] + y * ax[3] + z * ax[6];
                boneNormal[i + 1] = x * ax[1] + y * ax[4] + z * ax[7];
                boneNormal[i + 2] = x * ax[2] + y * ax[5] + z * ax[8];
            }
        }

        // ---- the lids ----

        /// <summary>The angle of the lid edge around the side axis, for the place x. Negative is up.</summary>
        float Edge(float x, float closed, float slant, bool upper)
        {
            float sa = (float)Math.Sin(rim), q = x / sa;
            float open = RimAngle(x) * (1f - Show * Deg / rim);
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
                    // the first row lies against the eyeball, or the face behind it shows through
                    float R = r == 0 ? 1f : Thin(Radius(x, y, z, closed), Math.Abs(a - edge), closed, upper) + (r == 2 ? 0.01f : r == 3 ? 0.007f : 0f);
                    Put(skin, start + r * (LidCols + 1) + c, x * R, y * R, z * R);
                }
            }
        }

        /// <summary>The lower lid starts thin at its edge and gets its room for the pupil further down, or a squint shows a thick ledge.
        /// Almost shut the pupil is behind that edge, so then it has all the room.</summary>
        static float Thin(float R, float down, float closed, bool upper)
        {
            if (upper || R <= Ball) return R;
            float room = Math.Max(0.3f + 0.7f * Smooth(down / (22f * Deg)), Smooth((closed - 0.72f) / 0.2f));
            return Ball + (R - Ball) * room;
        }

        /// <summary>Women have a line that gets thicker to the outside, and long lashes at the outer corner that curl up.
        /// Men have a thin line with short lashes that are a little longer at the outside. The line never goes under the rim.</summary>
        void Lashes(float closed, float slant)
        {
            float sa = (float)Math.Sin(rim);
            for (int c = 0; c <= LashCols; c++)
            {
                float q = (c * 2f / LashCols - 1f) * eye.outer;     // -1 inner corner, 1 outer corner
                float x = sa * 0.985f * eye.outer * (float)Math.Sin(q * Math.PI * 0.5), cx = (float)Math.Sqrt(1f - x * x);
                float o = Smooth((q + 0.9f) / 1.7f);
                float ends = Smooth((1f - Math.Abs(q)) / 0.12f);
                float line = eye.female ? 2.5f + 8f * o : (2.2f + 1.3f * o) * ends;      // degrees of the lid that are dark
                float length = eye.female ? 0.02f + 0.07f * o : (0.02f + 0.04f * o) * ends;
                if (eye.female)
                    length += Spike(q, 0.62f, 0.08f) * 0.18f + Spike(q, 0.86f, 0.11f) * 0.36f;
                float a = Edge(x, closed, slant, true), top = Math.Min(a, -RimAngle(x) + 0.3f * Deg);
                for (int r = 0; r < LashRows; r++)
                {
                    float b = r == 0 ? Math.Max(top, a - line * Deg) : r == 1 ? Math.Max(top, a - line * 0.5f * Deg) : a;
                    float y = -(float)Math.Sin(b) * cx, z = (float)Math.Cos(b) * cx;
                    float R = Radius(x, y, z, closed) + 0.018f;
                    float px = x * R, py = y * R, pz = z * R;
                    if (r > 2)
                    {
                        // out from the eye, to the side at the outer corner, and up at the tip
                        float k = (r - 2f) / (LashRows - 3f);
                        float side = eye.female ? eye.outer * Math.Max(0f, q) * 1.1f : eye.outer * q * 0.25f;
                        float dx = x * 0.5f + side, dy = y * 0.5f + (eye.female ? 0.15f + 0.6f * k : 0.35f) * (1f - 0.6f * Clamp01(closed)), dz = z * 0.5f;
                        float d = length * k / (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                        px += dx * d; py += dy * d; pz += dz * d;
                    }
                    int i = r * (LashCols + 1) + c;
                    Put(lash, i, px, py, pz);
                    Put(lashN, i, x, y, z);
                }
                if (!eye.female) continue;
                // the lid is thick, because the pupil has to fit under it. Without this its edge shows as a strip of skin under the line
                for (int r = 0; r < 2; r++)
                {
                    float b = r == 0 ? a : a + Under * Deg, y = -(float)Math.Sin(b) * cx, z = (float)Math.Cos(b) * cx;
                    float R = r == 0 ? Radius(x, y, z, closed) + 0.018f : 1f;
                    int i = LashPoints + r * (LashCols + 1) + c;
                    Put(lash, i, x * R, y * R, z * R);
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

        public void FaceUv(float x, float y, out float u, out float v)
        {
            u = eye.ux * x + eye.uy * y + eye.u0;
            v = eye.vx * x + eye.vy * y + eye.v0;
        }

        /// <summary>Radius of the lid for a direction in face axes. In front it leaves room for the pupil. The rest lies close to
        /// the eyeball, or the edge of the lid looks like a thick wall from nearby. The eyes of the women look 30 degrees away from
        /// the face, so their front reaches the rim on the side of the nose. The room for the pupil starts at the rim with nothing.</summary>
        float Radius(float x, float y, float z, float closed)
        {
            float front = x * xz + y * yz + z * eye.nz;
            float inside = rim - (float)Math.Acos(Math.Max(-1f, Math.Min(1f, z)));
            return Ball + (eye.reach - Ball) * Smooth((front - 0.6f) / 0.3f) * Smooth(inside / ((Room + (RoomShut - Room) * Clamp01(closed)) * Deg));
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
            new EyeShape {
                cx = -0.14932f, cy = 0.09857f, cz = -0.09029f, fx = -0.7696f, fy = -0.1013f, fz = -0.6304f, sx = 0.0471f, sy = 0.0471f, sz = 0.0314f,
                outer = -1, reach = 1.14f, nx = -0.2147f, ny = -0.0716f, nz = 0.9741f,
                h = 0.2697f, hx = -0.0102f, hy = -0.0007f, hxx = -0.2651f, hxy = 0.0036f, hyy = 0.0056f,
                ux = -0.05399f, uy = 0.00078f, u0 = 0.6168f, vx = 0.00066f, vy = 0.07055f, v0 = 0.4776f },
            new EyeShape {
                cx = -0.16704f, cy = 0.10044f, cz = 0.07118f, fx = -0.8214f, fy = -0.1082f, fz = 0.5600f, sx = 0.0521f, sy = 0.0549f, sz = 0.0348f,
                outer = 1, reach = 1.18f, nx = 0.0376f, ny = -0.0756f, nz = 0.9964f,
                h = 0.2479f, hx = 0.0024f, hy = -0.0006f, hxx = -0.3127f, hxy = -0.0006f, hyy = 0.0009f,
                ux = -0.06358f, uy = -0.00231f, u0 = 0.40527f, vx = -0.00187f, vy = 0.08445f, v0 = 0.48725f }
        };
        public static readonly EyeShape[] Female =
        {
            new EyeShape { female = true,
                cx = -0.14130f, cy = 0.08121f, cz = -0.07920f, fx = -0.9053f, fy = -0.1192f, fz = -0.4077f, sx = 0.0500f, sy = 0.0501f, sz = 0.0408f,
                outer = -1, reach = 1.17f, nx = -0.5066f, ny = -0.0719f, nz = 0.8592f,
                h = 0.4137f, hx = -0.0118f, hy = -0.007f, hxx = -0.2097f, hxy = -0.0213f, hyy = 0.0014f,
                ux = -0.04145f, uy = -0.00112f, u0 = 0.55998f, vx = 0.00274f, vy = 0.04448f, v0 = 0.56546f },
            new EyeShape { female = true,
                cx = -0.14464f, cy = 0.08626f, cz = 0.06850f, fx = -0.9356f, fy = -0.1232f, fz = 0.3309f, sx = 0.0553f, sy = 0.0595f, sz = 0.0458f,
                outer = 1, reach = 1.21f, nx = 0.5032f, ny = -0.0652f, nz = 0.8617f,
                h = 0.5121f, hx = 0.0169f, hy = -0.0013f, hxx = -0.2479f, hxy = 0.0163f, hyy = -0.0138f,
                ux = -0.04688f, uy = 0.00287f, u0 = 0.38819f, vx = -0.00156f, vy = 0.05295f, v0 = 0.5721f }
        };
    }
}
