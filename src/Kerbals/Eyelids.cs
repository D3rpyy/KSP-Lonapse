// Eyelids and lashes on a kerbal model. The stock head has none. Each eye gets a mesh in the skin material of the head
// (a soft rim, an upper and a lower lid) and one for the lashes. LidMesh works out the shape for every pose.
//
// The stock eyeballs are no balls: they are flat, turned outward and not equally big. All stock suits, IVA and EVA, use one
// of two heads with the same eyes. EyeShapes has ellipsoids fitted to those, in the space of the bone that carries the
// eyeballs. The rim needs the skin of the head itself. It comes from the head mesh, or from HeadSkinData for the suits where
// the game does not let us read that mesh. The skin part hangs on the bones of the head, so it goes along with the cheeks.
//
// The objects hang under the eyeball and not under the bone. Outside a ship KSP switches the objects of the bones off, except
// when the kerbal falls over (ragdoll), and everything under them goes along. A skinned mesh still follows such a bone.
//
// The eyeballs do not turn, only the pupils do, so the lids do not follow the gaze. The pupils also grow and shrink. For that they
// hang on two bones of ours under the stock one (Pupil), so the Animator can go on turning it. The Animator does not know our objects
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

        static readonly Vector3 UpAxis = new Vector3(-0.1305f, 0.9914f, 0f);
        static readonly Color LashWomen = new Color(0.07f, 0.05f, 0.03f), LashMen = new Color(0.24f, 0.22f, 0.12f);

        static readonly Dictionary<string, Material> lashMaterials = new Dictionary<string, Material>();     // the main menu and a flight can have other shaders
        static FieldInfo headField;
        static bool headFieldRead;
        static readonly Dictionary<int, HeadSkin> skins = new Dictionary<int, HeadSkin>();     // by mesh, a crew shares a few

        sealed class Lid
        {
            public SkinnedMeshRenderer ball;
            public GameObject holder;
            public SkinnedMeshRenderer skinR, lashR;
            public LidMesh shape;
            public Mesh skin, lash;
            public Vector3[] skinV, skinN, lashV, lashN;    // reused, a blink must not make garbage
            public LidPose last = new LidPose(-9f, 0f, 0f);
        }

        /// <summary>
        /// One pupil on a bone of ours. It scales around the middle of its front. It is a round cap on the eyeball, and with the
        /// square of the size for its depth a smaller one still lies on the eyeball. That takes a turned bone and one that turns back.
        /// </summary>
        sealed class Pupil
        {
            SkinnedMeshRenderer r;
            Transform[] stock;
            Transform turn;
            float size = 1f;

            public static Pupil Make(SkinnedMeshRenderer r, Vector3 front, Vector3 outward)
            {
                Transform[] b = r.bones;
                if (b.Length != 1 || b[0] == null || !b[0].name.EndsWith("_eye01", StringComparison.Ordinal)) return null;
                Transform turn = new GameObject("Lonapse_pupil").transform, back = new GameObject("Lonapse_pupil_back").transform;
                turn.SetParent(b[0], false);
                turn.localPosition = front;
                turn.localRotation = Quaternion.LookRotation(outward);
                back.SetParent(turn, false);
                back.localRotation = Quaternion.Inverse(turn.localRotation);
                back.localPosition = back.localRotation * -front;
                r.bones = new[] { back };
                return new Pupil { r = r, stock = b, turn = turn };
            }

            public bool Set(float s)
            {
                if (turn == null || Math.Abs(s - size) < 0.004f && (s != 1f || size == 1f)) return false;
                size = s;
                turn.localScale = new Vector3(s, s, s * s);
                return true;
            }

            public void Destroy()
            {
                if (r != null) r.bones = stock;
                if (turn != null) UnityEngine.Object.Destroy(turn.gameObject);
            }
        }

        // the middle of the front of every pupil and the way it faces, in the space of its bone. Left man, right man, left woman, right woman
        static readonly Vector3[] PupilFront = { new Vector3(-0.0384f, -0.0005f, -0.0340f), new Vector3(0.0581f, -0.0006f, 0.0244f),
                                                 new Vector3(-0.0487f, 0.0013f, -0.0382f), new Vector3(0.0605f, -0.0047f, 0.0197f) };
        static readonly Vector3[] PupilOut = { new Vector3(-0.772f, -0.032f, -0.635f), new Vector3(0.876f, 0.007f, 0.482f),
                                               new Vector3(-0.772f, -0.032f, -0.635f), new Vector3(0.934f, -0.029f, 0.356f) };

        readonly Lid[] lids = new Lid[2];
        readonly Pupil[] pupils = new Pupil[2];
        SkinnedMeshRenderer head;
        Kerbal kerbal;
        bool lashes = true;

        public bool Alive { get { return lids[0].holder != null && lids[1].holder != null; } }

        /// <summary>Null when the model has no stock eyes. why says what was missing.</summary>
        public static Eyelids Build(Transform root, Kerbal kerbal, out string why)
        {
            var e = new Eyelids();
            SkinnedMeshRenderer left = null, right = null, pupil = null, pupilRight = null;
            foreach (SkinnedMeshRenderer r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string n = r.name;
                if (n.EndsWith("eyeballLeft", StringComparison.Ordinal)) left = r;
                else if (n.EndsWith("eyeballRight", StringComparison.Ordinal)) right = r;
                else if (n.EndsWith("pupilLeft", StringComparison.Ordinal)) pupil = r;
                else if (n.EndsWith("pupilRight", StringComparison.Ordinal)) pupilRight = r;
                else if (n.StartsWith("headMesh", StringComparison.Ordinal) || n.EndsWith("polySurface51", StringComparison.Ordinal)) e.head = r;
            }
            why = left == null || right == null || pupil == null || pupil.sharedMaterial == null ? "no eyeballs"
                : e.head == null || e.head.sharedMaterial == null ? "no head" : null;
            if (why != null) return null;
            bool female = left.name.IndexOf("kerbalGirl", StringComparison.Ordinal) >= 0;
            EyeShape[] shapes = female ? EyeShapes.Female : EyeShapes.Male;
            HeadSkin on = SkinOf(e.head, female, kerbal != null);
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
                e.lids[i] = MakeLid(bones[0], shapes[i], on, ball, e.head, lash);
            }
            for (int i = 0; i < 2; i++)
            {
                SkinnedMeshRenderer r = i == 0 ? pupil : pupilRight;
                int k = i + (female ? 2 : 0);
                if (r != null) e.pupils[i] = Pupil.Make(r, PupilFront[k], PupilOut[k]);
            }
            e.kerbal = kerbal;
            e.JoinHead();
            return e;
        }

        /// <summary>The material of the pupil in another colour, so the lashes get the same light as the face.</summary>
        static Material LashMaterial(bool female, Material pupil)
        {
            string key = (female ? "women " : "men ") + pupil.shader.name;
            Material m;
            if (lashMaterials.TryGetValue(key, out m) && m != null) return m;
            m = new Material(pupil) { name = "Lonapse_lash", color = female ? LashWomen : LashMen };
            UnityEngine.Object.DontDestroyOnLoad(m);
            lashMaterials[key] = m;
            return m;
        }

        /// <summary>The skin of this head out of its mesh, or the baked one.</summary>
        static HeadSkin SkinOf(SkinnedMeshRenderer head, bool female, bool inside)
        {
            Mesh m = head.sharedMesh;
            int id = m != null ? m.GetInstanceID() : 0;
            HeadSkin s;
            if (skins.TryGetValue(id, out s)) return s;
            try { s = m != null && m.isReadable ? Read(m, head.bones) : null; }
            catch (Exception x) { Log.Exception("Eyelids.Read", x); }
            Log.Info("Eyelids: the skin of " + (m != null ? m.name : "no mesh") + (s != null ? " was read from the game" : " is the baked one"));
            if (s == null) s = HeadSkin.Stock(female, head.bones.Length > 22, inside);
            return skins[id] = s;
        }

        /// <summary>Null when something is missing. Every point goes to the space of the upper jaw bone.</summary>
        static HeadSkin Read(Mesh m, Transform[] bones)
        {
            Vector3[] p = m.vertices, n = m.normals;
            Vector2[] uv = m.uv;
            BoneWeight[] w = m.boneWeights;
            Matrix4x4[] bind = m.bindposes;
            int jaw = Array.FindIndex(bones, b => b != null && b.name == EyeBone);
            if (jaw < 0 || p.Length == 0 || n.Length != p.Length || uv.Length != p.Length || w.Length != p.Length || bind.Length != bones.Length) return null;
            var s = new HeadSkin
            {
                p = new float[p.Length * 3], n = new float[p.Length * 3], uv = new float[p.Length * 2], weight = new float[p.Length * 4],
                bone = new int[p.Length * 4], tri = m.triangles, bones = new string[bones.Length], bind = new float[bones.Length * 12], jaw = jaw
            };
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 a = bind[jaw].MultiplyPoint3x4(p[i]), b = bind[jaw].MultiplyVector(n[i]).normalized;
                for (int k = 0; k < 3; k++) { s.p[i * 3 + k] = a[k]; s.n[i * 3 + k] = b[k]; }
                s.uv[i * 2] = uv[i].x; s.uv[i * 2 + 1] = uv[i].y;
                s.bone[i * 4] = w[i].boneIndex0; s.bone[i * 4 + 1] = w[i].boneIndex1; s.bone[i * 4 + 2] = w[i].boneIndex2; s.bone[i * 4 + 3] = w[i].boneIndex3;
                s.weight[i * 4] = w[i].weight0; s.weight[i * 4 + 1] = w[i].weight1; s.weight[i * 4 + 2] = w[i].weight2; s.weight[i * 4 + 3] = w[i].weight3;
            }
            Matrix4x4 back = bind[jaw].inverse;
            for (int i = 0; i < bones.Length; i++)
            {
                s.bones[i] = bones[i] != null ? bones[i].name : "";
                Matrix4x4 rel = bind[i] * back;
                for (int k = 0; k < 12; k++) s.bind[i * 12 + k] = rel[k / 4, k % 4];
            }
            return s;
        }

        static Lid MakeLid(Transform bone, EyeShape eye, HeadSkin on, SkinnedMeshRenderer ball, SkinnedMeshRenderer head, Material lash)
        {
            var l = new Lid { ball = ball, holder = new GameObject("Lonapse_eyelid"), shape = new LidMesh(eye, on) };
            Transform t = l.holder.transform;
            t.SetParent(ball.transform, false);
            l.holder.layer = ball.gameObject.layer;
            var middle = new Vector3(eye.cx, eye.cy, eye.cz);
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
            Transform[] bones = BonesFor(on, head, bone);
            HangOn(l.skin, l.shape, on, bones);
            // the lashes are in the space of the eye and go along with the upper jaw only
            var one = new BoneWeight[l.lashV.Length];
            for (int i = 0; i < one.Length; i++) one[i].weight0 = 1f;
            l.lash.boneWeights = one;
            l.lash.bindposes = new[] { Matrix4x4.TRS(middle, Quaternion.LookRotation(new Vector3(eye.fx, eye.fy, eye.fz), UpAxis), new Vector3(eye.sx, eye.sy, eye.sz)) };
            l.skinR = MakePart("Lonapse_lid_skin", t, ball, l.skin, bones, bone, middle);
            l.lashR = MakePart("Lonapse_lid_lash", t, ball, l.lash, new[] { bone }, bone, middle);
            l.skinR.quality = head.quality;
            l.skinR.sharedMaterial = head.sharedMaterial;
            l.lashR.sharedMaterial = lash;
            return l;
        }

        static SkinnedMeshRenderer MakePart(string name, Transform holder, SkinnedMeshRenderer ball, Mesh mesh, Transform[] bones, Transform root, Vector3 middle)
        {
            var go = new GameObject(name);
            go.layer = ball.gameObject.layer;
            go.transform.SetParent(holder, false);
            SkinnedMeshRenderer r = go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = mesh;
            r.bones = bones;
            r.rootBone = root;
            // no pose reaches outside this, so the bounds never need a new look
            r.localBounds = new Bounds(middle, Vector3.one * 0.3f);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.enabled = ball.enabled;
            return r;
        }

        static void HangOn(Mesh mesh, LidMesh shape, HeadSkin on, Transform[] bones)
        {
            var w = new BoneWeight[shape.boneIndex.Length / 4];
            int[] b = shape.boneIndex;
            float[] f = shape.boneWeight;
            for (int i = 0, k = 0; i < w.Length; i++, k += 4)
                w[i] = new BoneWeight
                {
                    boneIndex0 = b[k], boneIndex1 = b[k + 1], boneIndex2 = b[k + 2], boneIndex3 = b[k + 3],
                    weight0 = f[k], weight1 = f[k + 1], weight2 = f[k + 2], weight3 = f[k + 3]
                };
            mesh.boneWeights = w;
            var bind = new Matrix4x4[on.bones.Length];
            for (int i = 0; i < bind.Length; i++)
            {
                Matrix4x4 m = Matrix4x4.identity;
                if (bones[i].name == on.bones[i]) for (int k = 0; k < 12; k++) m[k / 4, k % 4] = on.bind[i * 12 + k];
                bind[i] = m;
            }
            mesh.bindposes = bind;
        }

        /// <summary>The bones of this head by name. A bone it does not have becomes the upper jaw.</summary>
        static Transform[] BonesFor(HeadSkin on, SkinnedMeshRenderer head, Transform jaw)
        {
            Transform[] all = head.bones;
            var r = new Transform[on.bones.Length];
            for (int i = 0; i < r.Length; i++)
            {
                r[i] = Array.Find(all, b => b != null && b.name == on.bones[i]);
                if (r[i] == null) r[i] = jaw;
            }
            return r;
        }

        static void Write(Lid l)
        {
            Copy(l.shape.bonePos, l.skinV);
            Copy(l.shape.boneNormal, l.skinN);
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
            foreach (Pupil p in pupils) if (p != null && p.Set(s.Pupil)) changed = true;
            return changed;
        }

        /// <summary>
        /// Every frame: the lids show whenever the eyeballs do. A kerbal that just left the hatch can still be
        /// hidden when the lids are made. Inside a ship stock does this for the portrait
        /// itself (JoinHead), but a mod that shows the crew through the windows does not know the lids.
        /// </summary>
        public void Follow()
        {
            foreach (Lid l in lids)
                if (l.ball != null && l.skinR.enabled != l.ball.enabled) l.skinR.enabled = l.lashR.enabled = l.ball.enabled;
        }

        /// <summary>For the log: everything that can keep the lids out of sight.</summary>
        public string Describe()
        {
            Lid l = lids[0];
            if (l.ball == null || !Alive) return "gone";
            return "eyeball " + Show(l.ball) + ", lid " + Show(l.skinR) + ", lash " + Show(l.lashR) + ", " +
                   (l.skinR.bounds.center - l.ball.bounds.center).magnitude.ToString("0.000") + " m from the eyeball, shader " + (l.skinR.sharedMaterial != null ? l.skinR.sharedMaterial.shader.name : "none");
        }

        static string Show(Renderer r)
        {
            return (r.enabled ? "on" : "off") + (r.gameObject.activeInHierarchy ? "" : " inactive") + (r.isVisible ? " seen" : " not seen") + " layer " + r.gameObject.layer;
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
                if (l.holder.layer != layer) l.holder.layer = l.skinR.gameObject.layer = l.lashR.gameObject.layer = layer;
            }
        }

        public void Destroy()
        {
            LeaveHead();
            foreach (Pupil p in pupils) if (p != null) p.Destroy();
            foreach (Lid l in lids)
            {
                if (l == null) continue;
                if (l.holder != null) UnityEngine.Object.Destroy(l.holder);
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
