// Eyelids on a kerbal model. The stock head has none, so each eye gets two half shells (upper and lower) in the skin
// material of the head, just outside the eyeball. Open, they turn back into the head and are switched off.
//
// The stock eyeballs are no balls: they are flat, turned outward and not equally big. All stock suits, IVA and EVA, use one
// of two heads with the same eyes. The numbers below are ellipsoids fitted to those meshes, in the space of the bone that
// carries the eyeballs. The meshes themselves can not be read in the game for every suit.
//
// The eyeballs do not turn, only the pupils do, so the lids do not follow the gaze. The Animator does not know our objects
// and never writes them.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Lonapse
{
    public sealed class Eyelids
    {
        const string EyeBone = "bn_upperJaw01";
        const int Rings = 8, Segments = 16;

        struct Eye
        {
            public Vector3 centre, forward, size;
            public Eye(float cx, float cy, float cz, float fx, float fy, float fz, float sx, float sy, float sz, float reach)
            {
                centre = new Vector3(cx, cy, cz);
                forward = new Vector3(fx, fy, fz);
                size = new Vector3(sx, sy, sz) * reach;
            }
        }

        // reach: how far the pupil sticks out of the eyeball, plus some room
        static readonly Eye[] Male =
        {
            new Eye(-0.14932f, 0.09857f, -0.09029f, -0.7696f, -0.1013f, -0.6304f, 0.0471f, 0.0471f, 0.0314f, 1.14f),
            new Eye(-0.16704f, 0.10044f, 0.07118f, -0.8214f, -0.1082f, 0.5600f, 0.0521f, 0.0549f, 0.0348f, 1.18f)
        };
        static readonly Eye[] Female =
        {
            new Eye(-0.14130f, 0.08121f, -0.07920f, -0.9053f, -0.1192f, -0.4077f, 0.0500f, 0.0501f, 0.0408f, 1.17f),
            new Eye(-0.14464f, 0.08626f, 0.06850f, -0.9356f, -0.1232f, 0.3309f, 0.0553f, 0.0595f, 0.0458f, 1.21f)
        };
        static readonly Vector3 UpAxis = new Vector3(-0.1305f, 0.9914f, 0f);

        static Mesh upperMesh, lowerMesh;
        static FieldInfo headField;
        static bool headFieldRead;

        sealed class Lid
        {
            public SkinnedMeshRenderer ball;
            public GameObject pivot;
            public Transform upper, lower;
            public MeshRenderer upperR, lowerR;
        }

        readonly Lid[] lids = new Lid[2];
        SkinnedMeshRenderer head;
        Kerbal kerbal;
        bool shown = true;
        readonly float[] lastUp = { -1f, -1f }, lastLow = { -1f, -1f };

        public bool Alive { get { return lids[0].pivot != null && lids[1].pivot != null; } }

        /// <summary>Null when the model has no stock eyes. why says what was missing.</summary>
        public static Eyelids Build(Transform root, Kerbal kerbal, out string why)
        {
            var e = new Eyelids();
            SkinnedMeshRenderer left = null, right = null;
            foreach (SkinnedMeshRenderer r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string n = r.name;
                if (n.EndsWith("eyeballLeft", StringComparison.Ordinal)) left = r;
                else if (n.EndsWith("eyeballRight", StringComparison.Ordinal)) right = r;
                else if (n.StartsWith("headMesh", StringComparison.Ordinal) || n.EndsWith("polySurface51", StringComparison.Ordinal)) e.head = r;
            }
            why = left == null || right == null ? "no eyeballs" : e.head == null || e.head.sharedMaterial == null ? "no head" : null;
            if (why != null) return null;
            Eye[] eyes = left.name.IndexOf("kerbalGirl", StringComparison.Ordinal) >= 0 ? Female : Male;
            EnsureMeshes();
            for (int i = 0; i < 2; i++)
            {
                SkinnedMeshRenderer ball = i == 0 ? left : right;
                Transform[] bones = ball.bones;
                if (bones.Length != 1 || bones[0] == null || bones[0].name != EyeBone)
                {
                    why = "the eyes hang on another bone";
                    e.Destroy();
                    return null;
                }
                e.lids[i] = MakeLid(bones[0], eyes[i], ball, e.head.sharedMaterial);
            }
            e.kerbal = kerbal;
            e.JoinHead();
            e.Show(false);
            return e;
        }

        static Lid MakeLid(Transform bone, Eye eye, SkinnedMeshRenderer ball, Material skin)
        {
            var l = new Lid { ball = ball, pivot = new GameObject("Lonapse_eyelid") };
            Transform t = l.pivot.transform;
            t.SetParent(bone, false);
            t.localPosition = eye.centre;
            t.localRotation = Quaternion.LookRotation(eye.forward, UpAxis);
            t.localScale = eye.size;
            l.pivot.layer = ball.gameObject.layer;
            l.upperR = MakeShell("Lonapse_lid_upper", t, upperMesh, skin, ball.gameObject.layer);
            l.lowerR = MakeShell("Lonapse_lid_lower", t, lowerMesh, skin, ball.gameObject.layer);
            l.upperR.enabled = l.lowerR.enabled = ball.enabled;
            l.upper = l.upperR.transform;
            l.lower = l.lowerR.transform;
            return l;
        }

        static MeshRenderer MakeShell(string name, Transform pivot, Mesh mesh, Material skin, int layer)
        {
            var go = new GameObject(name);
            go.layer = layer;
            go.transform.SetParent(pivot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = skin;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        /// <summary>
        /// Puts the lids on the model. Returns true when something changed, so the portrait needs a new render.
        /// closure as in LidState, force is a fixed closure for the test or -1.
        /// </summary>
        public bool Apply(LidState s, float force)
        {
            bool changed = false, any = false;
            for (int i = 0; i < 2; i++)
            {
                float up = force >= 0f ? force : s.Up(i), low = force >= 0f ? force : s.Low(i);
                any |= up > 0.01f || low > 0.01f;
                if (up == lastUp[i] && low == lastLow[i]) continue;
                lastUp[i] = up;
                lastLow[i] = low;
                changed = true;
                lids[i].upper.localRotation = Quaternion.Euler(LidState.UpAngle(up), 0f, 0f);
                lids[i].lower.localRotation = Quaternion.Euler(LidState.LowAngle(low), 0f, 0f);
            }
            if (any != shown) { Show(any); changed = true; }
            return changed;
        }

        void Show(bool on)
        {
            shown = on;
            foreach (Lid l in lids) if (l != null && l.pivot != null) l.pivot.SetActive(on);
        }

        /// <summary>Once a second: another skin (a texture mod) or another layer on the head goes to the lids too.</summary>
        public void Sync()
        {
            if (!Alive || head == null) return;
            foreach (Lid l in lids)
            {
                if (l.ball == null) continue;
                if (l.upperR.sharedMaterial != head.sharedMaterial) l.upperR.sharedMaterial = l.lowerR.sharedMaterial = head.sharedMaterial;
                int layer = l.ball.gameObject.layer;
                if (l.pivot.layer != layer) l.pivot.layer = l.upper.gameObject.layer = l.lower.gameObject.layer = layer;
            }
        }

        public void Destroy()
        {
            LeaveHead();
            foreach (Lid l in lids) if (l != null && l.pivot != null) UnityEngine.Object.Destroy(l.pivot);
        }

        // ---- your own head in the IVA view ----
        // Stock switches the renderers of the head off while you look through the eyes of that kerbal, and on again for
        // the portrait. The lids are ours, so they have to be in that list. They must leave it before they are destroyed,
        // because stock does not check for a missing renderer.

        static FieldInfo HeadField
        {
            get
            {
                if (headFieldRead) return headField;
                headFieldRead = true;
                headField = typeof(Kerbal).GetField("headRenderers", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (headField == null) Log.Info("Eyelids: the head renderers of the kerbal were not found, the lids may show in the IVA view");
                return headField;
            }
        }

        void JoinHead()
        {
            if (kerbal == null || HeadField == null) return;
            var list = HeadField.GetValue(kerbal) as Renderer[];
            if (list == null || Array.IndexOf(list, lids[0].ball) < 0) return;   // the eyes stay visible then, so the lids do too
            var all = new List<Renderer>(list);
            foreach (Lid l in lids) { all.Add(l.upperR); all.Add(l.lowerR); }
            HeadField.SetValue(kerbal, all.ToArray());
        }

        void LeaveHead()
        {
            if (kerbal == null || HeadField == null) return;
            var list = HeadField.GetValue(kerbal) as Renderer[];
            if (list == null) return;
            var all = new List<Renderer>(list);
            int n = 0;
            foreach (Lid l in lids) if (l != null) n += all.RemoveAll(r => ReferenceEquals(r, l.upperR) || ReferenceEquals(r, l.lowerR));
            if (n > 0) HeadField.SetValue(kerbal, all.ToArray());
        }

        // ---- mesh ----

        static void EnsureMeshes()
        {
            if (upperMesh == null) upperMesh = BuildShell(1f, "Lonapse_lid_upper");
            if (lowerMesh == null) lowerMesh = BuildShell(-1f, "Lonapse_lid_lower");
        }

        /// <summary>Half a unit ball, +Z forward. sign 1 is the upper half and -1 the lower one. Only the outside shows.</summary>
        static Mesh BuildShell(float sign, string name)
        {
            const int cols = Segments + 1;
            var v = new Vector3[(Rings + 1) * cols];
            var tan = new Vector4[v.Length];
            var uv = new Vector2[v.Length];
            for (int i = 0; i <= Rings; i++)
            {
                float phi = (float)i / Rings * Mathf.PI * 0.5f;
                for (int j = 0; j <= Segments; j++)
                {
                    float th = (float)j / Segments * Mathf.PI * 2f;
                    int k = i * cols + j;
                    v[k] = new Vector3(Mathf.Cos(phi) * Mathf.Sin(th), sign * Mathf.Sin(phi), Mathf.Cos(phi) * Mathf.Cos(th));
                    tan[k] = new Vector4(Mathf.Cos(th), 0f, -Mathf.Sin(th), 1f);
                    uv[k] = new Vector2(0.5f, 0.5f);   // plain skin in both head textures
                }
            }
            var tri = new List<int>();
            for (int i = 0; i < Rings; i++)
                for (int j = 0; j < Segments; j++)
                {
                    int a = i * cols + j, b = a + cols, c = a + 1, d = b + 1;
                    tri.AddRange(sign > 0f ? new[] { a, c, b, c, d, b } : new[] { a, b, c, c, b, d });
                }
            var m = new Mesh { name = name, vertices = v, normals = v, tangents = tan, uv = uv, triangles = tri.ToArray() };
            m.RecalculateBounds();
            UnityEngine.Object.DontDestroyOnLoad(m);
            return m;
        }
    }
}
