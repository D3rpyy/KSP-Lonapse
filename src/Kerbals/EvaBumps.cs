// Feels every hit while a kerbal falls over outside. KSP switches to a body of loose parts then, and Unity tells every part on
// its own what it bumps into. FaceDriver reads the hardest hit of the frame and shuts the eyes with it.
using UnityEngine;

namespace Lonapse
{
    public sealed class EvaBumps
    {
        float hardest;

        /// <summary>The hardest hit since the last call, in m/s.</summary>
        public float Take()
        {
            float h = hardest;
            hardest = 0f;
            return h;
        }

        public static EvaBumps On(KerbalEVA eva)
        {
            var b = new EvaBumps();
            b.Listen(eva.gameObject, eva.transform);
            if (eva.ragdollNodes != null)
                foreach (KerbalRagdollNode n in eva.ragdollNodes)
                    if (n != null && n.go != null) b.Listen(n.go, eva.transform);
            return b;
        }

        void Listen(GameObject go, Transform body)
        {
            // after a crew change the face is new, but the kerbal may still have the old ear
            Ear e = go.GetComponent<Ear>();
            if (e == null) e = go.AddComponent<Ear>();
            e.to = this;
            e.body = body;
        }

        sealed class Ear : MonoBehaviour
        {
            public EvaBumps to;
            public Transform body;

            void OnCollisionEnter(Collision c)
            {
                // an arm against the own chest is no hit
                if (to == null || c.transform == null || body == null || c.transform.IsChildOf(body)) return;
                to.hardest = Mathf.Max(to.hardest, c.relativeVelocity.magnitude);
            }
        }
    }
}
