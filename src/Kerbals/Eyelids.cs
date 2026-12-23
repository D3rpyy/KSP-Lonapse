// Eyelids and lashes on a kerbal model. The stock head has none. Each eye gets a mesh in the skin material of the head
// (a soft rim, an upper and a lower lid) and one for the lashes. LidMesh works out the shape for every pose.
//
// The stock eyeballs are no balls: they are flat, turned outward and not equally big. All stock suits, IVA and EVA, use one
// of two heads with the same eyes. The numbers below are ellipsoids fitted to those meshes, in the space of the bone that
// carries the eyeballs. The meshes themselves can not be read in the game for every suit.
//
// The eyeballs do not turn, only the pupils do, so the lids do not follow the gaze. The Animator does not know our objects
// and never writes them. The lash of the stock women is painted on the face. The rim covers it, because paint can not blink.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Lonapse
{
    public sealed class Eyelids
    {
        const string EyeBone = "bn_upperJaw01";

        struct Eye
        {
            public Vector3 centre, forward, size;
            public Eye(float cx, float cy, float cz, float fx, float fy, float fz, float sx, float sy, float sz)
            {
                centre = new Vector3(cx, cy, cz);
                forward = new Vector3(fx, fy, fz);
                size = new Vector3(sx, sy, sz);
            }
        }

        static readonly Eye[] Male =
        {
            new Eye(-0.14932f, 0.09857f, -0.09029f, -0.7696f, -0.1013f, -0.6304f, 0.0471f, 0.0471f, 0.0314f),
            new Eye(-0.16704f, 0.10044f, 0.07118f, -0.8214f, -0.1082f, 0.5600f, 0.0521f, 0.0549f, 0.0348f)
        };
        static readonly Eye[] Female =
        {
            new Eye(-0.14130f, 0.08121f, -0.07920f, -0.9053f, -0.1192f, -0.4077f, 0.0500f, 0.0501f, 0.0408f),
            new Eye(-0.14464f, 0.08626f, 0.06850f, -0.9356f, -0.1232f, 0.3309f, 0.0553f, 0.0595f, 0.0458f)
        };
        static readonly Vector3 UpAxis = new Vector3(-0.1305f, 0.9914f, 0f);
        static readonly Color LashWomen = new Color(0.07f, 0.05f, 0.03f), LashMen = new Color(0.24f, 0.22f, 0.12f);

        static Material lashWomen, lashMen;
        static FieldInfo headField;
        static bool headFieldRead;

        sealed class Lid
        {
            public SkinnedMeshRenderer ball;
            public GameObject pivot;
            public MeshRenderer skinR, lashR;
            public LidMesh shape;
            public Mesh skin, lash;
            public Vector3[] skinV, skinN, lashV, lashN;    // reused, a blink must not make garbage
            public LidPose last = new LidPose(-9f, 0f, 0f);
        }

        readonly Lid[] lids = new Lid[2];
        SkinnedMeshRenderer head;
        Kerbal kerbal;
        bool lashes = true;

        public bool Alive { get { return lids[0].pivot != null && lids[1].pivot != null; } }

        /// <summary>Null when the model has no stock eyes. why says what was missing.</summary>
        public static Eyelids Build(Transform root, Kerbal kerbal, out string why)
        {
            var e = new Eyelids();
            SkinnedMeshRenderer left = null, right = null, pupil = null;
            foreach (SkinnedMeshRenderer r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string n = r.name;
                if (n.EndsWith("eyeballLeft", StringComparison.Ordinal)) left = r;
                else if (n.EndsWith("eyeballRight", StringComparison.Ordinal)) right = r;
                else if (n.EndsWith("pupilLeft", StringComparison.Ordinal)) pupil = r;
                else if (n.StartsWith("headMesh", StringComparison.Ordinal) || n.EndsWith("polySurface51", StringComparison.Ordinal)) e.head = r;
            }
            why = left == null || right == null || pupil == null || pupil.sharedMaterial == null ? "no eyeballs"
                : e.head == null || e.head.sharedMaterial == null ? "no head" : null;
            if (why != null) return null;
            bool female = left.name.IndexOf("kerbalGirl", StringComparison.Ordinal) >= 0;
            Eye[] eyes = female ? Female : Male;
            EyeShape[] shapes = female ? EyeShapes.Female : EyeShapes.Male;
            Material lash = LashMaterial(female, pupil.sharedMaterial);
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
                e.lids[i] = MakeLid(bones[0], eyes[i], shapes[i], ball, e.head.sharedMaterial, lash);
            }
            e.kerbal = kerbal;
            e.JoinHead();
            return e;
        }

        /// <summary>The material of the pupil in another colour, so the lashes get the same light as the face.</summary>
        static Material LashMaterial(bool female, Material pupil)
        {
            Material m = female ? lashWomen : lashMen;
            if (m != null) return m;
            m = new Material(pupil) { name = "Lonapse_lash", color = female ? LashWomen : LashMen };
            UnityEngine.Object.DontDestroyOnLoad(m);
            if (female) lashWomen = m; else lashMen = m;
            return m;
        }

        static Lid MakeLid(Transform bone, Eye eye, EyeShape shape, SkinnedMeshRenderer ball, Material skin, Material lash)
        {
            var l = new Lid { ball = ball, pivot = new GameObject("Lonapse_eyelid"), shape = new LidMesh(shape) };
            Transform t = l.pivot.transform;
            t.SetParent(bone, false);
            t.localPosition = eye.centre;
            t.localRotation = Quaternion.LookRotation(eye.forward, UpAxis);
            t.localScale = eye.size;
            l.pivot.layer = ball.gameObject.layer;
            l.skinV = new Vector3[l.shape.skin.Length / 3];
            l.skinN = new Vector3[l.skinV.Length];
            l.lashV = new Vector3[l.shape.lash.Length / 3];
            l.lashN = new Vector3[l.lashV.Length];
            var uv = new Vector2[l.skinV.Length];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(l.shape.skinUv[i * 2], l.shape.skinUv[i * 2 + 1]);
            l.skin = new Mesh { name = "Lonapse_lid" };
            l.lash = new Mesh { name = "Lonapse_lash" };
            l.skin.MarkDynamic();
            l.lash.MarkDynamic();
            Write(l);
            l.skin.uv = uv;
            // only a face texture with bumps needs these, and it lies almost flat here
            var tan = new Vector4[uv.Length];
            for (int i = 0; i < tan.Length; i++) tan[i] = new Vector4(1f, 0f, 0f, 1f);
            l.skin.tangents = tan;
            l.skin.triangles = l.shape.skinTri;
            l.lash.uv = new Vector2[l.lashV.Length];
            l.lash.triangles = l.shape.lashTri;
            // no pose reaches outside this, so the bounds never need a new look
            l.skin.bounds = l.lash.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);
            l.skinR = MakePart("Lonapse_lid_skin", t, l.skin, skin, ball);
            l.lashR = MakePart("Lonapse_lid_lash", t, l.lash, lash, ball);
            return l;
        }

        static MeshRenderer MakePart(string name, Transform pivot, Mesh mesh, Material mat, SkinnedMeshRenderer ball)
        {
            var go = new GameObject(name);
            go.layer = ball.gameObject.layer;
            go.transform.SetParent(pivot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.enabled = ball.enabled;
            return r;
        }

        static void Write(Lid l)
        {
            Copy(l.shape.skin, l.skinV);
            Copy(l.shape.skinN, l.skinN);
            Copy(l.shape.lash, l.lashV);
            Copy(l.shape.lashN, l.lashN);
            l.skin.vertices = l.skinV;
            l.skin.normals = l.skinN;
            l.lash.vertices = l.lashV;
            l.lash.normals = l.lashN;
        }

        static void Copy(float[] from, Vector3[] to)
        {
            for (int i = 0, k = 0; i < to.Length; i++, k += 3) to[i] = new Vector3(from[k], from[k + 1], from[k + 2]);
        }

        /// <summary>
        /// Puts the lids on the model. Returns true when something changed, so the portrait needs a new render.
        /// force is a fixed closure for the test, or below 0.
        /// </summary>
        public bool Apply(LidState s, float force, bool withLashes)
        {
            bool changed = false;
            if (lashes != withLashes)
            {
                lashes = withLashes;
                foreach (Lid l in lids) l.lashR.gameObject.SetActive(withLashes);
                changed = true;
            }
            for (int i = 0; i < 2; i++)
            {
                Lid l = lids[i];
                LidPose p = force >= 0f ? new LidPose(force, force, 0f) : s.Pose(i);
                if (Math.Abs(p.up - l.last.up) + Math.Abs(p.low - l.last.low) + Math.Abs(p.slant - l.last.slant) < 0.004f) continue;
                l.last = p;
                l.shape.Set(p.up, p.low, p.slant);
                Write(l);
                changed = true;
            }
            return changed;
        }

        /// <summary>Once a second: another skin (a texture mod) or another layer on the head goes to the lids too.</summary>
        public void Sync()
        {
            if (!Alive || head == null) return;
            foreach (Lid l in lids)
            {
                if (l.ball == null) continue;
                if (l.skinR.sharedMaterial != head.sharedMaterial) l.skinR.sharedMaterial = head.sharedMaterial;
                int layer = l.ball.gameObject.layer;
                if (l.pivot.layer != layer) l.pivot.layer = l.skinR.gameObject.layer = l.lashR.gameObject.layer = layer;
            }
        }

        public void Destroy()
        {
            LeaveHead();
            foreach (Lid l in lids)
            {
                if (l == null) continue;
                if (l.pivot != null) UnityEngine.Object.Destroy(l.pivot);
                UnityEngine.Object.Destroy(l.skin);     // a mesh made in code stays in memory otherwise
                UnityEngine.Object.Destroy(l.lash);
            }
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
            foreach (Lid l in lids) { all.Add(l.skinR); all.Add(l.lashR); }
            HeadField.SetValue(kerbal, all.ToArray());
        }

        void LeaveHead()
        {
            if (kerbal == null || HeadField == null) return;
            var list = HeadField.GetValue(kerbal) as Renderer[];
            if (list == null) return;
            var all = new List<Renderer>(list);
            int n = 0;
            foreach (Lid l in lids) if (l != null) n += all.RemoveAll(r => ReferenceEquals(r, l.skinR) || ReferenceEquals(r, l.lashR));
            if (n > 0) HeadField.SetValue(kerbal, all.ToArray());
        }
    }
}
