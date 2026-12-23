// The kerbals in the main menu blink too. They are the EVA models of KSP without a crew member or a vessel, so FaceDriver and the
// rest of the flight scene do not know them. Here they only get their eyelids and the normal blinks.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    [KSPAddon(KSPAddon.Startup.MainMenu, false)]
    public sealed class MenuEyelids : MonoBehaviour
    {
        sealed class One
        {
            public Transform root;
            public Eyelids lids;
            public LidState state;
        }

        readonly List<One> all = new List<One>();
        readonly HashSet<int> seen = new HashSet<int>();
        Settings settings;
        float lookAt;

        void Start()
        {
            try { settings = Settings.Load(); }
            catch (Exception e) { Log.Exception("MenuEyelids.Start", e); }
            if (settings == null || !settings.eyelids) enabled = false;
        }

        void LateUpdate()
        {
            try
            {
                // KSP switches one of its two scenes on after the start, so look a few times and then now and then
                if (Time.unscaledTime >= lookAt)
                {
                    lookAt = Time.unscaledTime + 1f;
                    Look();
                    foreach (One o in all) o.lids.Sync();
                }
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                for (int i = all.Count - 1; i >= 0; i--)
                {
                    One o = all[i];
                    if (o.root == null || !o.lids.Alive) { o.lids.Destroy(); all.RemoveAt(i); continue; }
                    o.lids.Follow();
                    o.state.Update(new LidInput { tenseAt = 0.3f, panicAt = 0.7f, rest = settings.tuning.lidCalm, still = !settings.blinking }, dt);
                    o.lids.Apply(o.state, -1f, settings.eyelashes);
                }
            }
            catch (Exception e)
            {
                enabled = false;
                Log.Exception("MenuEyelids", e);
            }
        }

        void Look()
        {
            foreach (SkinnedMeshRenderer r in FindObjectsOfType<SkinnedMeshRenderer>())
            {
                if (!r.name.EndsWith("eyeballLeft", StringComparison.Ordinal) || !seen.Add(r.GetInstanceID())) continue;
                Transform root = Body(r.transform);
                if (root == null) continue;
                string why;
                Eyelids lids = Eyelids.Build(root, null, out why);
                Log.Info("Eyelids: main menu, " + root.name + (lids != null ? "" : ", none, " + why));
                if (lids != null) all.Add(new One { root = root, lids = lids, state = new LidState((int)StableHash.Hash(root.name, 31)) });
            }
        }

        /// <summary>The closest object above the eye that has the animation of one whole kerbal.</summary>
        static Transform Body(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.GetComponent<Animation>() != null || t.GetComponent<Animator>() != null) return t;
            return null;
        }

        void OnDestroy()
        {
            foreach (One o in all)
            {
                try { o.lids.Destroy(); }
                catch (Exception e) { Log.Exception("MenuEyelids.OnDestroy", e); }
            }
            all.Clear();
        }
    }
}
