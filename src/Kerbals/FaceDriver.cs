// Kerbal faces: the face of a speaking kerbal matches the line, and kerbals in the same part turn their
// head toward the speaker. MouthDriver (the jaw) is separate and untouched.
//
// Expression. The stock kerbalExpressionSystem.Update computes `expression` (whee - panic, positive is a grin,
// negative is fear) and calls animator.SetFloat("Expression", expression). Update here only works out the moods. The
// SetFloat pass runs from two PlayerLoop hooks (LoopHook): right before PreLateUpdate.DirectorUpdateAnimationBegin,
// where Animators in Normal mode evaluate, and right before FixedUpdate.DirectorFixedUpdate, where Animators in Fixed
// mode (AnimatePhysics before Unity 6) evaluate inside the physics step. Both points come after the stock Update in
// every engine version, so ours is the last SetFloat before the Animator reads it. The older way, a coroutine on
// `yield return null`, relied on coroutines resuming between Update and the Animator. That order is not guaranteed
// in newer Unity versions and it never covered Fixed-mode Animators, so it is kept only as a fallback for when a
// hook cannot be installed. The pass is idempotent, so running it several times a frame changes nothing. It sets
// the same parameter again: the
// stock value moved toward the mood of the line by a weight (faceWeight). The stock field itself is never written, so
// the stock lerp goes on undisturbed and the face returns to it when the weight eases back to 0 after the line.
// Between lines the stress still caps the face (FaceMath.IdleMood): from the kerbal's own tenseAt it looks more and
// more scared, clearly scared at its panicAt and full fear at 1, even while stock KSP would grin at speed and G.
// Listeners in the same vessel get half the mood. LateUpdate reads the parameter back (after the Animator) and the
// status shows "override ok" or "override lost" when the value is not ours.
//
// Head turn. While a kerbal speaks, the other kerbals in the same part turn bn_headPivot_b01 toward the speaker's
// headTransform, at most headTurnMaxDeg, smoothed with headTurnSpeed. The speaker glances at one listener at half
// the angle. The turn is a rotation around an axis of the kerbal root frame (headTurnAxis, 1 = Y = the body's up axis),
// measured from the body forward (+Z of the root, or -Z with headTurnInvert). It is written on top of the Animator pose
// of the head bone, in LateUpdate and right before a portrait render (Camera.onPreCull for kerbalCam), with the same
// observe-and-restore logic as MouthDriver: a bone value different from our last write is the new Animator pose, an
// unchanged value is still our own write. Once the turn is back at 0 the Animator pose is written once more and the
// bone is left alone.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Lonapse
{
    public class FaceDriver : MonoBehaviour
    {
        public LonapseAddon host;

        private const float RetryResolve = 2f;     // seconds before a kerbal without a face is searched again
        private const float PrefetchEvery = 2f;    // seconds between resolves of the active crew
        private const float MoodRise = 0.35f;      // seconds for the mood weight 0 -> 1 when a line starts
        private const float MoodFall = 0.9f;       // seconds for the mood weight 1 -> 0 after the line
        private const float StayAwake = 3f;        // seconds that we keep a kerbal out of the idle state after the last need for it
        private const float PortraitStep = 0.4f;   // degrees that a head turns before its portrait needs a new render
        private const float JumpDeg = 5f;          // degrees in one frame that nobody turns a head
        private const float YawEps = 0.05f;        // degrees: below this a returning head counts as back at 0
        private const string HeadBone = "bn_headPivot_b01";
        private const float ListenNodTime = 0.5f;  // seconds of a listener's nod

        private sealed class Face
        {
            public string name;
            public Transform root;
            public Kerbal kerbal;              // IVA only
            public bool eva;
            public Vessel vessel;
            public Part part;                  // Kerbal.InPart, IVA only
            public kerbalExpressionSystem kes;
            public Animator anim;
            public int exprHash, varHash, secondHash, idleHash;
            public bool hasVar;                // the Animator has both variances, they choose the kind of mouth
            public bool hasIdle;               // the Animator of a kerbal inside: its idle state does nothing with the expression
            public bool awake;                 // we keep it out of that idle state
            public float awakeUntil;
            public readonly MouthState mouth = new MouthState();
            public float stockVar, stockSecond, ourVar = -1f, ourSecond = -1f;
            public bool hasExpr;               // the Animator has the float parameter
            public Transform head;             // bn_headPivot_b01, may be null
            public Transform lookSource;       // Kerbal.headTransform or the head bone: where others look at
            public Camera portraitCam;
            public int portraitCamId;
            public RenderTexture avatarTex; // Kerbal.avatarTexture, the portrait target
            // expression
            public bool speaking;
            public bool listening;
            public float moodTarget;           // kept while the weight eases out
            public float stress;               // the kerbal's own stress (KerbalVoice.sk), caps the happy side
            public float faceStress;           // stress smoothed for the face (FaceMath.StressCap)
            public float calmStress;           // low vessel or personal stress also rules out stock fear
            public float tenseAt, panicAt;     // the kerbal's own thresholds, so the face turns scared with the voice
            public bool badass;
            public bool thrill;                // a badass in real trouble has the time of their life
            public float moodW;
            public float lastExpr;
            public float noGrin;               // 0..1, how much of the stock grin is taken away under a feeling that is not glad
            public float straight;             // 0..1, somebody who talks gets no crooked mouth from KSP or from the look before it
            public bool exprWritten;           // SetFloat ran this frame
            public bool exprLost;              // LateUpdate read back a different value: the override did not hold
            // a scream, gasp or whimper (ScreamPose). It fades out after the sound
            public Scream scream;
            public float screamT, screamW, screamSeed;
            public float shakeYaw, shakeNod;   // degrees on top of the turn and the nod
            public float Yaw { get { return yaw + shakeYaw; } }
            public float Nod { get { return nod + shakeNod; } }
            public float tilt;                 // degrees to one side, in doubt
            public bool Moved { get { return Yaw != 0f || Nod != 0f || tilt != 0f; } }
            public Arm leftArm, rightArm;      // null: the bones were not found
            public KerbalEVA evaBody;          // null in IVA
            public EvaBumps bumps;
            public bool armsWritten;           // the arms are off their Animator pose
            // eyelids, made on the first frame that needs them
            public Eyelids lids;
            public float lidsLogAt;            // time to write the state of the lids to the log once, only outside a ship
            public LidState lid;
            public bool lidsMissing;           // this model has no stock eyes
            public bool outCold, wasTalking;
            public float stupidity, lidYaw, glare;
            public Emotion emotion;            // of the line this kerbal says or hears, this frame
            public bool hearsLine, hearsControl;
            public Emotion mood;               // the longer mood, only while no line gives an emotion
            public Mood feels;
            public Emotion lastSaid;           // the emotion of the line of last frame, it leaves something behind
            public bool lastHeard, lastGrave, panicked;
            public bool tempered;              // the mood is too bad for the smile of this line
            public bool strained;              // too much stress for a smile
            public bool mourns;                // knows about the death that everybody mourns now
            public Emotion held;               // the emotion of the last line, it stays a few seconds after the voice
            public bool heldHears;
            public float heldLeft, easeLeft;   // and then the face takes this long to glide to the mood
            public PhraseEntry heardLine;      // the line this kerbal hears, what they think of it, and when it shows
            public Emotion reaction;
            public float reactIn;
            public FaceStyle style;
            public int mouthNo = -1, mouthTurn; // which mouth of that emotion, and in which turn of a long mood it was picked
            public Emotion showing;            // for how long the face shows this one
            public float showT;
            public PhraseEntry feelLine;       // that line, for the Debug tab
            public bool directed;              // the writer of a scene chose this emotion, so nothing of the flight changes it
            // head
            public Face lookAt;                // face to turn toward this frame, null = straight
            public float lookScale;            // 1 listener, GlanceScale speaker
            public float yaw;                  // current turn in degrees
            public float yawTarget;
            public float nod;                  // current nod in degrees (speaker accents, listener nod)
            public float nodFast, nodSlow;     // FaceMath.Accent followers
            public float listenNodT = -1f;     // seconds into a listener nod, -1: none
            public bool wasLooking;            // looked at a speaker last frame
            public Quaternion animPose;
            public Quaternion steady;          // the Animator pose without the jumps, see Steady
            public bool steadied;
            public HeadLooks looks;            // looks around while we hold the head
            public bool man;
            public float level;             // 0..1, how much the lean of a scared head is taken away
            public float headSpeed, steadyLeft, settle;  // settle: seconds that it still comes back quickly after a fright
            public Quaternion portraitHead;    // the head in the last portrait we asked for
            public Quaternion lastHead;        // the head at the end of the last frame, see NoteJump
            public bool hasLastHead;
            public Quaternion lastWritten;
            public bool hasWritten;
            public bool needFinal;
            public bool animatorWrites;
            public bool animates;              // the Animator runs also when no camera sees it, see KeepAnimating
            public AnimatorCullingMode stockCulling;
            public int portraitSeen, portraitApplied;
        }

        /// <summary>A bone we turn on top of the Animator, with what we wrote so a new Animator pose is recognised.</summary>
        private sealed class Bone
        {
            public Transform t;
            Quaternion anim, last;
            bool written;
            public Bone(Transform t) { this.t = t; }

            /// <summary>Back to the pose of the Animator.</summary>
            public void Reset()
            {
                if (!written || !Same(t.localRotation, last)) anim = t.localRotation;
                t.localRotation = anim;
                written = false;
            }

            /// <summary>Turns the bone until its child end points along dir, for the part w of the way.</summary>
            public void Aim(Transform end, Vector3 dir, float w)
            {
                Quaternion q = Quaternion.FromToRotation(end.position - t.position, dir);
                t.rotation = Quaternion.Slerp(Quaternion.identity, q, w) * t.rotation;
                last = t.localRotation;
                written = true;
            }
        }

        private sealed class Arm
        {
            public Bone upper, fore;
            public Transform wrist;
            public bool Alive { get { return upper.t != null && fore.t != null && wrist != null; } }
        }

        private readonly Dictionary<string, Face> faces = new Dictionary<string, Face>();
        private readonly Dictionary<string, float> missingUntil = new Dictionary<string, float>();
        private readonly Dictionary<int, Face> portraitCams = new Dictionary<int, Face>();
        private readonly Dictionary<int, Face> portraitTextures = new Dictionary<int, Face>(); // avatarTexture id -> face
        private readonly List<string> dropKeys = new List<string>();
        private readonly List<Face> speakers = new List<Face>();
        private readonly List<float> speakerMoods = new List<float>();
        private readonly List<Scream> speakerScreams = new List<Scream>();
        private readonly List<PhraseEntry> speakerLines = new List<PhraseEntry>();
        private readonly List<Emotion> speakerEmotions = new List<Emotion>();
        private VoiceChannel[] speakingCh = new VoiceChannel[8];
        private int speakingCount;
        private float testUntil = -1f, testStart;
        private bool wasEnabled;
        private bool exprOn, headOn, armsOn, lidsOn;
        private float lastImpulse, lidSyncAt, sunCheckAt, lidTestStart, lidTestUntil = -1f;
        private string lidTestName = "";
        /// <summary>Debug tab: holds the lids at this closure, below 0 is off. Not saved.</summary>
        public float lidForce = -1f;
        private bool active;                    // LateUpdate ran with the head turn on: the pre-cull hook may write
        private bool crewDirty = true;
        private bool portraitMapDirty;
        private float prefetchAt, statusAt, portraitCheckAt;
        private bool preCullLogged;
        private Tuning activeTuning;
        private Camera.CameraCallback preCullCb;
        // expression pass (coroutine), values from this frame's Update
        private bool exprPass, exprTest;
        private float exprSign = 1f, exprTestMood, exprWeight;
        private Coroutine exprLoop;
        private bool hookAnim, hookFixed;       // PlayerLoop hooks installed (LoopHook)
        private bool lostLogged;
        private static FaceDriver current;      // the instance the PlayerLoop hooks call
        private sealed class ExprBeforeAnimation { }       // PlayerLoop marker types
        private sealed class ExprBeforeFixedAnimation { }
        private int overrideOk, overrideLost;   // LateUpdate read-back of the written frames since the last status
        private string status = "face: idle";

        /// <summary>One line for the overlay and the Debug tab.</summary>
        public string Status { get { return status; } }

        /// <summary>
        /// Test for the Debug tab: every resolvable kerbal of the active vessel sweeps its expression between grin and
        /// fear (4 s period) and turns its head between -headTurnMaxDeg and +headTurnMaxDeg (3 s period). The feature
        /// switches still apply: with faceExpressions off only the head moves, with headTurn off only the face.
        /// </summary>
        public void TestFace(float seconds)
        {
            try
            {
                float now = Time.unscaledTime;
                testStart = now;
                testUntil = now + Math.Max(0.1f, seconds);
                missingUntil.Clear();
                ResolveActiveCrew(now);
                int withExpr = 0, withHead = 0;
                foreach (Face f in faces.Values)
                {
                    if (f.hasExpr) withExpr++;
                    if (f.head != null) withHead++;
                }
                status = "face test: " + faces.Count + " kerbal(s), " + withExpr + " with expression, " + withHead +
                         " with head bone, " + seconds.ToString("0.0") + " s";
                Log.Info(status);
            }
            catch (Exception e) { Log.Exception("FaceDriver.TestFace", e); }
        }

        /// <summary>Test for the Debug tab: shows every lid pose for a few seconds, one after the other.</summary>
        public void TestLids()
        {
            lidTestStart = Time.unscaledTime;
            lidTestUntil = lidTestStart + LidTests.Length * LidTestStep;
        }

        // the emotion test of the Debug tab, not saved
        private const float EmotionTestStep = 4f;
        private float emotionTestStart = -1000f;
        /// <summary>Debug tab: everybody keeps this emotion. None is off.</summary>
        public Emotion emotionHold;
        /// <summary>Debug tab: show how a listener does it.</summary>
        public bool emotionTestHears;

        public void TestEmotions() { emotionTestStart = Time.unscaledTime; }

        private Emotion TestedEmotion(float now)
        {
            int n = (int)((now - emotionTestStart) / EmotionTestStep) + 1;
            return n < Emotions.Names.Length ? (Emotion)n : emotionHold;
        }

        // ---- moods: how the crew feels after something happened ----

        private const string MoodsRel = "GameData/Lonapse/Phrases/moods.tsv";
        private readonly MoodBook moods = new MoodBook();
        /// <summary>Debug tab: the event for the button. Not saved.</summary>
        public string moodTest = MoodTable.Events[0];

        public void LoadMoods()
        {
            var errors = new List<string>();
            try
            {
                string path = System.IO.Path.Combine(KSPUtil.ApplicationRootPath, MoodsRel);
                if (System.IO.File.Exists(path)) moods.table = MoodTable.Parse(System.IO.File.ReadAllLines(path, Encoding.UTF8), errors);
                else errors.Add("no file at " + path);
            }
            catch (Exception e) { errors.Add("read failed: " + e.Message); }
            for (int i = 0; i < errors.Count && i < 10; i++) Log.Warn("moods.tsv: " + errors[i]);
            Log.Info("Moods: " + moods.table.rows.Count + " rows");
        }

        private static Persona PersonaOf(KerbalVoice k) { return k.personaEffects ? k.persona : null; }

        private static string ProbeKeyOf(Vessel v) { return FlightLogModule.ProbeKey + v.id; }

        /// <summary>Something happened to the active vessel, or only to one kerbal. Everybody there feels it, see moods.tsv.</summary>
        public void Happened(string ev, string only = null)
        {
            try
            {
                if (host == null || host.roster == null) return;
                if (ev == "land" && fell.Tipped) return;     // nobody cheers yet, the event tipped does that later
                foreach (KerbalVoice k in host.roster.voices) if (only == null || k.name == only) moods.Happened(k.name, ev, PersonaOf(k));
                // a death is felt by everybody near
                if (ev == EventWatchers.CrewLost) foreach (KerbalVoice k in host.roster.radio) moods.Happened(k.name, ev, PersonaOf(k));
                Vessel v = FlightGlobals.ActiveVessel;
                if (host.probeMode && v != null) moods.Happened(ProbeKeyOf(v), ev, null);
                if (ev != "descent" && ev != "entry") Log.Debug("Mood: " + ev + (only != null ? " for " + only : ""));
            }
            catch (Exception e) { Log.Exception("FaceDriver.Happened", e); }
        }

        /// <summary>Something happened to a kerbal who is not aboard the active vessel.</summary>
        public void HappenedTo(KerbalVoice k, string ev)
        {
            try { if (k != null) moods.Happened(k.name, ev, PersonaOf(k)); }
            catch (Exception e) { Log.Exception("FaceDriver.HappenedTo", e); }
        }

        /// <summary>The kind of beep the probe is in the mood for, or null. The stronger the mood, the more often. dice is 0..1.</summary>
        public string ProbeBeepMood(double dice)
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || !host.probeMode) return null;
            Mood m = moods.Of(ProbeKeyOf(v));
            return dice < m.Level ? Mood.Beep(m.Shown) : null;
        }

        private readonly WorkWatch work = new WorkWatch();
        private readonly List<string> worked = new List<string>();
        private readonly TipWatch fell = new TipWatch();   // the radio has its own, but that one stands still when nobody can talk
        private float chuteAgo = 99f;
        private Vessel workVessel;
        private float workLeft;

        /// <summary>Twice a second: an engine that starts, a new maneuver or one that is close.</summary>
        private void TickWork(float dt)
        {
            if ((workLeft -= dt) > 0f) return;
            workLeft = 0.5f;
            Vessel v = FlightGlobals.ActiveVessel;
            if (!ReferenceEquals(v, workVessel)) { workVessel = v; work.Reset(); fell.Reset(); chuteAgo = 99f; }
            if (v == null || v.isEVA || !host.sample.valid) return;
            List<ManeuverNode> nodes = v.patchedConicSolver != null ? v.patchedConicSolver.maneuverNodes : null;
            double ut = Planetarium.GetUniversalTime(), next = -1;
            int count = nodes != null ? nodes.Count : 0;
            for (int i = 0; i < count; i++)
            {
                double left = nodes[i].UT - ut;
                if (left >= 0 && (next < 0 || left < next)) next = left;
            }
            worked.Clear();
            work.Update(0.5f, host.sample.thrust, count, next, worked);
            FlightSample s = host.sample;
            work.Fall(0.5f, s.landed || s.mainOpen, s.h, s.vs, worked, s.plane && s.atmDensity > 0);     // under a parachute there is nothing left to do
            work.Entry(0.5f, s.phase == FlightPhase.Reentry || s.phase == FlightPhase.Blackout, s.mainOpen, s.landed, worked);
            if (TipsOver(v, s)) worked.Add("tipped");
            foreach (string ev in worked) Happened(ev);
        }

        /// <summary>True once, when the ship falls over after a landing.</summary>
        private bool TipsOver(Vessel v, FlightSample s)
        {
            chuteAgo = s.mainOpen ? 0f : chuteAgo + 0.5f;
            Transform t = v.rootPart != null ? v.rootPart.transform : null;
            if (t == null) return false;
            Vector3 up = t.InverseTransformDirection((Vector3)v.upAxis);
            bool was = fell.Tipped;
            fell.Update(new TipInput
            {
                onGround = s.landed, height = s.h, x = up.x, y = up.y, z = up.z,
                // a plane, or a capsule under a parachute, lies down however it likes
                counts = !s.rover && !s.plane && chuteAgo > 5f && v.situation != Vessel.Situations.SPLASHED
            }, 0.5);
            return fell.Tipped && !was;
        }

        private readonly HashSet<string> started = new HashSet<string>();

        /// <summary>After a load or a revert nobody has a feeling yet, and a new face on board neither. They get one that fits the place.</summary>
        private void StartMood(KerbalVoice k, Vessel v)
        {
            if (v == null || !host.sample.valid || !started.Add(k.name) || moods.Of(k.name).Shown != Emotion.None) return;
            FlightSample s = host.sample;
            string stuck = host.director != null ? host.director.StuckMood(k) : null;
            if (stuck != null) { moods.Happened(k.name, stuck, PersonaOf(k)); return; }
            moods.Happened(k.name, v.situation == Vessel.Situations.PRELAUNCH ? "start_pad" : s.landed ? "start_ground" : s.atmDensity > 0 ? "start_air" : "start_space", PersonaOf(k));
        }

        private void TickMoods(float dt)
        {
            if (host.paused) return;
            foreach (KerbalVoice k in host.roster.voices) StartMood(k, FlightGlobals.ActiveVessel);
            TickWork(dt);
            // a long warp is long for them too
            dt *= Mathf.Clamp(TimeWarp.CurrentRate, 1f, 20f);
            foreach (KerbalVoice k in host.roster.voices) moods.Update(k.name, dt, k.sk < k.tenseAt * 0.6f, PersonaOf(k), host.railsWarp);
            foreach (KerbalVoice k in host.roster.radio) moods.Update(k.name, dt, k.sk < k.tenseAt * 0.6f, PersonaOf(k), host.railsWarp);
            Vessel v = FlightGlobals.ActiveVessel;
            if (host.probeMode && v != null) moods.Update(ProbeKeyOf(v), dt, host.stress == null || host.stress.stress < 0.2f, null, host.railsWarp);
        }

        /// <summary>After the emotions of the lines are known: what a line leaves behind, and the mood where no line plays.</summary>
        private void TickMood(Face f, KerbalVoice k, bool test, float dt)
        {
            Persona p = k != null ? PersonaOf(k) : null;
            f.feels = moods.Of(f.name);
            // somebody behind the window of another ship is not on the radio, but what they felt has to fade too
            if (k == null && !host.paused) moods.Update(f.name, dt, false, null, host.railsWarp);
            if (f.speaking || test) f.heardLine = null;
            bool somber = !test && host.director != null && host.director.Mourns;
            if (!somber) f.mourns = false;
            else
            {
                // who came aboard or became the active crew after it did not get the news yet
                if (!f.mourns) { f.mourns = true; if (f.feels.Shown != Emotion.Sad) moods.Happened(f.name, EventWatchers.CrewLost, p); }
                if (!f.directed && Emotions.Good(f.emotion)) { f.emotion = Emotion.None; f.hearsLine = false; f.feelLine = null; }
                if (!f.directed && Emotions.Good(f.held)) f.heldLeft = 0f;
            }
            bool grave = Emotions.Bad(f.emotion);
            if (f.badass && !test) f.emotion = Emotions.Fearless(f.emotion);
            bool holds = !test && f.heldLeft > 0f && !f.speaking && f.scream == Scream.None && !f.outCold;
            // the own line goes before what they think of the answer
            if (holds && !f.heldHears && f.hearsLine) { f.emotion = Emotion.None; f.hearsLine = false; f.feelLine = null; }
            // what a kerbal acts in a scene is not how the flight makes them feel
            if (!test && !f.directed && f.lastSaid != Emotion.None && f.lastSaid != f.emotion) f.feels.Line(f.lastSaid, f.lastHeard, p, f.tempered, f.lastGrave);
            f.lastSaid = test || f.directed ? Emotion.None : f.emotion;
            f.lastHeard = f.hearsLine;
            f.lastGrave = grave;
            f.tempered = false;
            if (!test && !f.directed && activeTuning.moodStrength > 0f)
            {
                Emotion under = f.strained ? Emotion.Worried : f.feels.Shown;
                if (f.badass) under = Emotions.Fearless(under);
                Emotion shows = Emotions.Under(f.emotion, under, !f.strained && f.feels.Relief(f.hearsLine));
                if (shows != f.emotion)
                {
                    // no emotion of the line, so the mood just goes on
                    f.tempered = true;
                    f.emotion = Emotion.None;
                    f.hearsLine = false;
                    f.moodTarget = Math.Min(f.moodTarget, Emotions.Mood(shows, f.badass));
                }
                // something bad happened right after a joke
                if (Emotions.Bad(under) && !Emotions.Bad(f.held) && f.held != Emotion.Relieved) { f.heldLeft = 0f; holds = false; }
            }
            if (f.emotion != Emotion.None && !test)
            {
                f.held = f.emotion;
                f.heldHears = f.hearsLine;
                f.heldLeft = (f.hearsLine ? 1.5f : 2.5f) + 1.5f * (float)StableHash.Unit(f.name, 74);
                f.easeLeft = EaseTime;
            }
            else if (holds)
            {
                f.emotion = f.held;
                f.hearsLine = f.heldHears;
                if (!host.paused) f.heldLeft -= dt;
            }
            else
            {
                f.heldLeft = 0f;
                f.easeLeft = test ? 0f : f.easeLeft - dt;
            }
            if (k != null)
            {
                if (f.outCold && !k.outDueToG) moods.Happened(f.name, "woke_up", p);
                if (k.band == Band.Panic) f.panicked = true;
                else if (f.panicked && k.band == Band.Calm) { f.panicked = false; moods.Happened(f.name, "calm_again", p); }
            }
            f.mood = f.emotion == Emotion.None && !test && activeTuning.moodStrength > 0f ? f.feels.Shown : Emotion.None;
            // the eyes mourn, so the mouth does too
            if (somber && activeTuning.moodStrength > 0f && f.emotion == Emotion.None && !Emotions.Bad(f.mood)) f.mood = Emotion.Sad;
            f.strained = !test && FaceMath.Strained(f.strained, f.faceStress, f.tenseAt, f.panicAt);
            if (f.strained && f.mood != Emotion.None && !Emotions.Bad(f.mood)) f.mood = Emotion.Worried;
            if (f.badass && !test)
            {
                f.mood = Emotions.Fearless(f.mood);
                if (f.thrill && !somber && !f.feels.Paused && f.emotion == Emotion.None && activeTuning.moodStrength > 0f && !Emotions.Bad(f.mood)) f.mood = Emotion.Excited;
            }
            Emotion now = f.emotion != Emotion.None ? f.emotion : f.mood;
            // back to a smile without news goes slowly
            if (!test && f.emotion == Emotion.None && Emotions.Good(now) && f.showing != Emotion.None && !Emotions.Good(f.showing)) f.easeLeft = EaseTime;
            f.showT = now == f.showing ? f.showT + dt : 0f;
            PickMouth(f, now);
            f.showing = now;
        }

        /// <summary>How strong the mood is. One that comes from stress or mourning is not in the book, so it shows in full.</summary>
        private static float MoodLevel(Face f) { return f.mood != f.feels.Shown ? 1f : f.feels.Level; }

        private const float EaseTime = 3f;

        /// <summary>On the way from the emotion of a line to the mood after it. News is not slow.</summary>
        private static bool Eases(Face f) { return !f.speaking && f.emotion == Emotion.None && f.easeLeft > 0f && f.feels != null && !f.feels.Burst; }

        /// <summary>What this kerbal thinks of a line of somebody else. It is chosen once per line and comes a moment later.</summary>
        private Emotion React(Face f, Emotion said, PhraseEntry line, float dt)
        {
            if (line == null || said == Emotion.None) return Emotion.None;
            if (!ReferenceEquals(f.heardLine, line))
            {
                bool copied = false;
                foreach (Face o in faces.Values)
                    if (!ReferenceEquals(o, f) && ReferenceEquals(o.heardLine, line) && o.reaction == Emotions.Heard(said)) copied = true;
                f.heardLine = line;
                f.reaction = Emotions.Reaction(said, UnityEngine.Random.value, copied);
                f.reactIn = 0.4f + 1.4f * UnityEngine.Random.value;
            }
            if (f.reactIn > 0f) { f.reactIn -= dt; return Emotion.None; }
            return f.reaction;
        }

        /// <summary>One mouth for as long as the emotion lasts, and in a long mood another one after a breather. Never the one of
        /// somebody else with that emotion, as long as there are enough.</summary>
        private void PickMouth(Face f, Emotion e)
        {
            if (f.style == null) f.style = new FaceStyle(f.name);
            int turn = f.mood != Emotion.None ? f.feels.Turn : f.mouthTurn;
            if (e == Emotion.None) { f.mouthNo = -1; f.mouthTurn = turn; return; }
            if (e == f.showing && f.mouthNo >= 0 && turn == f.mouthTurn) return;
            f.mouthTurn = turn;
            int taken = 0;
            foreach (Face o in faces.Values)
                if (!ReferenceEquals(o, f) && o.mouthNo >= 0 && o.showing == e) taken |= 1 << o.mouthNo;
            f.mouthNo = FaceStyle.Pick(f.style.Liked(e, turn), taken, FaceStyle.Count(e));
        }

        /// <summary>How much of a line shows on this face. Not everybody goes along as much with a line they hear.</summary>
        private static float LineShare(Face f) { return f.hearsLine ? Emotions.HeardShare * 1.3f * f.style.Listen : 1f; }

        /// <summary>Who shows which emotion, and where it came from.</summary>
        public string EmotionStatus
        {
            get
            {
                Emotion t = TestedEmotion(Time.unscaledTime);
                var sb = new StringBuilder("emotions");
                if (t != Emotion.None) sb.Append(", test: ").Append(Emotions.Name(t));
                foreach (Face f in faces.Values)
                {
                    if (f.lid == null) continue;
                    sb.Append('\n').Append(f.name).Append(": ").Append(Emotions.Name(f.lid.Feeling)).Append(' ').Append(f.lid.FeelingW.ToString("0.00"));
                    if (f.feelLine != null)
                        sb.Append(f.hearsLine ? ", hears " : ", says ").Append(f.feelLine.ClipKey).Append(string.IsNullOrEmpty(f.feelLine.Emotion) ? " (automatic)" : " (table)");
                    if (f.feels != null && f.feels.Shown != Emotion.None)
                        sb.Append(", mood ").Append(Emotions.Name(f.feels.Shown)).Append(' ').Append(f.feels.Level.ToString("0.00")).Append(" from ").Append(f.feels.From);
                }
                return sb.ToString();
            }
        }

        public string LidStatus
        {
            get
            {
                int n = 0, none = 0;
                foreach (Face f in faces.Values) { if (f.lids != null) n++; else if (f.lidsMissing) none++; }
                return "eyelids: " + (lidsOn ? n + " kerbal(s)" : "off") + (none > 0 ? ", " + none + " without stock eyes" : "") +
                       (Time.unscaledTime < lidTestUntil ? ", test: " + lidTestName : "");
            }
        }

        /// <summary>Vessel or crew membership changed: faces are resolved again, heads that were turned go back.</summary>
        public void CrewChanged()
        {
            crewDirty = true;
            prefetchAt = 0f;
            missingUntil.Clear();
        }

        /// <summary>Drop every cached face. Heads that were turned go back to their Animator pose.</summary>
        public void Invalidate()
        {
            RestoreAll();
            faces.Clear();
            portraitCams.Clear();
            portraitTextures.Clear();
            missingUntil.Clear();
            speakers.Clear();
            speakerMoods.Clear();
            active = false;
        }

        private void OnEnable()
        {
            if (preCullCb == null) preCullCb = OnCameraPreCull;
            Camera.onPreCull -= preCullCb;
            Camera.onPreCull += preCullCb;
            InstallHooks();
            exprLoop = StartCoroutine(ExpressionLoop());
        }

        private void OnDisable()
        {
            if (preCullCb != null) Camera.onPreCull -= preCullCb;
            active = false;
            exprPass = false;
            RemoveHooks();
            if (exprLoop != null) { StopCoroutine(exprLoop); exprLoop = null; }
        }

        /// <summary>The SetFloat pass right before the Animator evaluates, in both update modes (see the header).</summary>
        private void InstallHooks()
        {
            current = this;
            try
            {
                hookAnim = LoopHook.Insert(typeof(ExprBeforeAnimation),
                    typeof(UnityEngine.PlayerLoop.PreLateUpdate.DirectorUpdateAnimationBegin), HookApply);
                hookFixed = LoopHook.Insert(typeof(ExprBeforeFixedAnimation),
                    typeof(UnityEngine.PlayerLoop.FixedUpdate.DirectorFixedUpdate), HookApply);
            }
            catch (Exception e) { Log.Exception("FaceDriver.InstallHooks", e); }
            Log.Info("Face: expression pass " + (hookAnim ? "before the Animator" : "in a coroutine (no animation hook)") +
                     (hookFixed ? ", also before Fixed-mode Animators" : ", no hook for Fixed-mode Animators"));
        }

        private void RemoveHooks()
        {
            if (ReferenceEquals(current, this)) current = null;
            try
            {
                if (hookAnim) LoopHook.Remove(typeof(ExprBeforeAnimation));
                if (hookFixed) LoopHook.Remove(typeof(ExprBeforeFixedAnimation));
            }
            catch (Exception e) { Log.Exception("FaceDriver.RemoveHooks", e); }
            hookAnim = hookFixed = false;
        }

        private static void HookApply()
        {
            FaceDriver d = current;
            if (d == null) return;   // Unity null: destroyed
            try { d.ApplyExpression(); }
            catch (Exception e) { d.exprPass = false; Log.Exception("FaceDriver.HookApply", e); }
        }

        /// <summary>
        /// Fallback: resumes once per frame after Update. Before Unity 6 this was also before the Animator; with the
        /// hooks installed it only repeats the same write.
        /// </summary>
        private IEnumerator ExpressionLoop()
        {
            while (true)
            {
                yield return null;
                if (hookAnim) continue;
                try { ApplyExpression(); }
                catch (Exception e) { exprPass = false; Log.Exception("FaceDriver.ExpressionLoop", e); }
            }
        }

        private void OnDestroy()
        {
            if (preCullCb != null) Camera.onPreCull -= preCullCb;
            RemoveHooks();
            active = false;
            try { RestoreAll(); } catch (Exception) { }
            faces.Clear();
            portraitCams.Clear();
            portraitTextures.Clear();
        }

        // ---- Update: speakers, moods, expression ----

        private void Update()
        {
            try { TickExpression(); }
            catch (Exception e) { Log.Exception("FaceDriver.Update", e); }
        }

        private void TickExpression()
        {
            exprPass = false;   // set again at the end when this frame's weights are ready
            Settings s = host != null ? host.settings : null;
            bool on = s != null && host.Started && HighLogic.LoadedSceneIsFlight && (s.faceExpressions || s.headTurn || s.armFlail || s.eyelids);
            if (!on)
            {
                exprOn = headOn = armsOn = lidsOn = false;
                if (wasEnabled) { Invalidate(); status = "face: off"; }
                wasEnabled = false;
                return;
            }
            wasEnabled = true;
            exprOn = s.faceExpressions;
            headOn = s.headTurn;
            armsOn = s.armFlail;
            lidsOn = s.eyelids;
            Tuning tu = s.tuning;
            activeTuning = tu;
            float now = Time.unscaledTime;
            float dt = Math.Min(Math.Max(0f, Time.unscaledDeltaTime), 0.1f);
            bool test = now < testUntil;

            if (crewDirty) Rebuild(now);
            else if (now >= prefetchAt) { prefetchAt = now + PrefetchEvery; ResolveActiveCrew(now); RecheckExpressions(); }
            DropDead();

            CollectSpeakers(now);

            foreach (Face f in faces.Values)
            {
                f.speaking = false;
                f.listening = f.hearsLine = f.hearsControl = false;
                f.emotion = Emotion.None;
                f.feelLine = null;
                f.lookAt = null;
                f.lookScale = 0f;
                f.exprWritten = false;
                // it stays for as long as the face holds the emotion after the line
                f.directed = f.directed && f.heldLeft > 0f && SceneStage.Active;
            }
            TickScreams(dt);

            // speakers: their own mood, and the strongest mood they hear for the listeners
            for (int i = 0; i < speakers.Count; i++)
            {
                Face sp = speakers[i];
                sp.speaking = true;
                sp.moodTarget = speakerMoods[i];
                sp.emotion = speakerEmotions[i];
                sp.feelLine = speakerLines[i];
                sp.directed = SceneStage.Directs(speakerLines[i]);
            }
            // Mission Control has no face, but everybody aboard hears it
            VoiceChannel mc = SceneStage.Active ? SceneStage.Control : host.control;
            Emotion news = mc != null && mc.src != null && mc.Busy && !mc.paused ? mc.emotion : Emotion.None;
            Vessel radio = news != Emotion.None ? FlightGlobals.ActiveVessel : null;
            foreach (Face f in faces.Values)
            {
                if (f.speaking) continue;
                bool heard = false, asked = false;
                for (int i = 0; i < speakers.Count; i++)
                {
                    Face sp = speakers[i];
                    if (sp.vessel == null || !ReferenceEquals(sp.vessel, f.vessel)) continue;
                    heard = true;
                    // one line at a time, or two people talking at once would start the reaction over every frame
                    if (!asked && speakerEmotions[i] != Emotion.None && speakerLines[i] != null)
                    {
                        asked = true;
                        if ((f.emotion = React(f, speakerEmotions[i], speakerLines[i], dt)) != Emotion.None) f.feelLine = speakerLines[i];
                    }
                    // head turn: the first speaker in the same part
                    if (f.lookAt == null && SamePart(f, sp)) { f.lookAt = sp; f.lookScale = 1f; }
                }
                // a listener reacts to the line, but not with more fear than its own stress gives
                if (heard)
                {
                    f.listening = true;
                    // their own feeling and not the one of the speaker, or the whole crew smiles along
                    Emotion own = f.emotion != Emotion.None ? f.emotion : f.feels != null ? f.feels.Shown : Emotion.None;
                    f.moodTarget = FaceMath.ListenerMood(Emotions.Mood(own, f.badass), f.faceStress, f.tenseAt, f.panicAt);
                }
                else if (radio != null && ReferenceEquals(f.vessel, radio) && (f.emotion = React(f, news, mc.line, dt)) != Emotion.None)
                {
                    f.hearsControl = true;
                    f.feelLine = mc.line;
                    f.moodTarget = FaceMath.ListenerMood(Emotions.Mood(f.emotion, f.badass), f.faceStress, f.tenseAt, f.panicAt);
                }
                if (!heard && radio == null) f.heardLine = null;
                f.hearsLine = f.emotion != Emotion.None;
            }
            Emotion show = TestedEmotion(now);
            if (show != Emotion.None)
                foreach (Face f in faces.Values)
                {
                    f.emotion = emotionTestHears ? Emotions.Heard(show) : show;
                    f.hearsLine = emotionTestHears;
                    f.hearsControl = f.emotion != Emotion.None;
                    f.feelLine = null;
                    float m = Emotions.Mood(f.emotion, f.badass);
                    f.moodTarget = emotionTestHears ? FaceMath.ListenerMood(m, f.faceStress, f.tenseAt, f.panicAt) : m;
                }
            // the speaker glances at the nearest listener in the same part
            for (int i = 0; i < speakers.Count; i++)
            {
                Face sp = speakers[i];
                if (speakerScreams[i] != Scream.None) continue;   // nobody looks around while screaming
                Face best = null;
                float bestD = float.MaxValue;
                foreach (Face f in faces.Values)
                {
                    if (ReferenceEquals(f, sp) || !SamePart(f, sp) || f.lookSource == null || sp.lookSource == null) continue;
                    float d = (f.lookSource.position - sp.lookSource.position).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = f; }
                }
                if (best != null) { sp.lookAt = best; sp.lookScale = FaceMath.GlanceScale; }
            }

            // expression weights. The SetFloat itself runs in ExpressionLoop, after the stock Update.
            float testMood = FaceMath.TestMood(now - testStart);
            TickMoods(dt);
            foreach (Face f in faces.Values)
            {
                bool engaged = f.speaking || f.listening || f.hearsControl;
                KerbalVoice kv = host.roster != null ? host.roster.Find(f.name) : null;
                f.stress = kv != null ? kv.sk : 0f;
                f.calmStress = Math.Min(f.stress, host.stress != null ? host.stress.stress : 0f);
                // smoothed for the face, so a short stress jump does not make it twitch (about 0.7 s to follow)
                float shown = f.stress;
                // the voice is tense at most without a real danger, so the face is not scared either
                if (kv != null && host.stress != null && !host.stress.realDanger) shown = Math.Min(shown, (kv.tenseAt + kv.panicAt) / 2f);
                f.badass = kv != null && kv.BadassEffective && !f.directed;
                if (f.badass)
                {
                    // the stress is there, but a badass does not show it. KSP's own scared face is held back too
                    f.calmStress = 0f;
                    shown = Math.Min(shown, 0.5f * kv.tenseAt);
                    f.thrill = f.thrill ? kv.sk > kv.tenseAt : kv.sk > kv.panicAt;
                }
                else f.thrill = false;
                if (f.directed)
                {
                    // the emotion of a scene goes first: no smile that fades in a rough flight, and real fear on a quiet pad
                    shown = f.calmStress = (f.speaking ? f.emotion : f.held) == Emotion.Scared ? 1f : 0f;
                }
                f.faceStress = FaceMath.Follow(f.faceStress, shown, dt, f.directed ? 8f : 1.5f);
                f.man = kv != null && !kv.isFemale;
                TickMood(f, kv, test || show != Emotion.None, dt);
                f.outCold = kv != null && kv.outDueToG && !f.directed;
                f.stupidity = kv != null && kv.personaEffects ? kv.stupidity : 0f;
                f.tenseAt = kv != null ? kv.tenseAt : 0.3f;
                // the own panicAt, not the escalated one: escalation keeps panic lines from repeating, the face should
                // not look calmer for it
                f.panicAt = kv != null ? kv.panicAt : 0.7f;
                bool feels = f.emotion != Emotion.None && !test, mooded = f.mood != Emotion.None && (f.speaking || !f.feels.Breather || !Emotions.Good(f.mood));
                float share = f.directed && feels ? 1f : feels ? tu.emotionStrength * LineShare(f) : mooded ? tu.moodStrength * Mathf.Min(1f, MoodLevel(f) * 1.2f) : 0f;
                bool mouthOn = feels || mooded || f.speaking && !test;   // a line without an emotion only keeps the mouth straight
                f.mouth.Update(mouthOn, mouthOn ? MouthOf(f, show != Emotion.None) : f.mouth.Pose, share, dt, Eases(f));
                f.noGrin = FaceMath.Ramp(f.noGrin, share > 0f && !Emotions.Good(f.showing), dt, MouthState.Rise, MouthState.Fall);
                f.straight = FaceMath.Ramp(f.straight, f.speaking && !test, dt, 0.15f, 0.6f);
                if (f.mouth.Moving && exprOn && f.kerbal != null && tu.portraitRefresh > 0.5f && host.portraits != null) host.portraits.Request(f.kerbal);
                f.moodW = FaceMath.Ramp(f.moodW, engaged || test, dt, MoodRise, MoodFall);
                if (test) f.moodTarget = testMood; // the fade after the test starts from the last test value
            }
            exprSign = tu.faceExpressionSign < 0f ? -1f : 1f;
            exprTest = test;
            exprTestMood = testMood;
            exprWeight = FaceMath.Clamp01(tu.faceWeight);
            exprPass = exprOn;
        }

        /// <summary>
        /// The mouth of the emotion. The widest mouth is only for the first moment of something big, and never while the kerbal talks.
        /// Stress still takes the smile away. A calm kerbal can frown, but only real stress gives the
        /// whole scared mouth. The test in the Debug tab shows everything.
        /// </summary>
        private static MouthPose MouthOf(Face f, bool test)
        {
            bool wide = !f.speaking && f.showT < Mood.BurstTime && (test || (f.mood != Emotion.None && f.feels.Burst));
            // KSP only has the idle state inside, so that tells which of the two Animators it is
            MouthPose m = f.style.Mouth(f.showing, wide ? MouthKind.Wide : f.speaking ? MouthKind.Talk : MouthKind.Quiet, Math.Max(0, f.mouthNo), f.hasIdle, f.badass);
            if (test || f.directed) return m;
            m.expression = Math.Min(m.expression, FaceMath.StressCap(f.faceStress, f.tenseAt, f.panicAt));
            m.expression = Math.Max(m.expression, Math.Min(-0.5f, FaceMath.LimitFear(-1f, f.calmStress)));
            return m;
        }

        /// <summary>
        /// The SetFloat pass: the stock value moved toward the mood, only while a weight is up. Idempotent (it only
        /// reads this frame's weights and the stock value), so the hooks and the fallback may each run it.
        /// </summary>
        private void ApplyExpression()
        {
            if (!exprPass) return;
            foreach (Face f in faces.Values)
            {
                if (!f.hasExpr || f.anim == null || f.kes == null) continue;
                // the face keeps its fear and follows the stress: a calm line never turns a scared face into a grin
                float stockMood = exprSign < 0f ? -f.kes.expression : f.kes.expression;
                float grin = exprTest ? 0f : FaceMath.Smooth01(f.noGrin) * Math.Min(1f, exprWeight * 1.25f);
                float straight = exprTest ? 0f : FaceMath.Smooth01(f.straight) * Math.Min(1f, exprWeight * 1.25f);
                float mood, w, feel = exprTest ? 0f : f.mouth.Weight * Math.Min(1f, exprWeight * 1.25f);   // all of it at the normal faceWeight
                if (exprTest) { mood = exprTestMood; w = 1f; }
                else
                {
                    // between lines the stress still caps the face, so it does not grin between two scared lines
                    float lw = FaceMath.Smooth01(f.moodW);
                    mood = FaceMath.FaceMood(f.moodTarget, lw, stockMood, f.faceStress, f.tenseAt, f.panicAt);
                    bool idle = lw <= 0f && feel <= 0f && grin <= 0f && straight <= 0f && Math.Abs(mood - stockMood) < 1e-4f
                        && stockMood >= FaceMath.LimitFear(-1f, f.calmStress);
                    // not at once: a face on the edge went in and out of the idle state of KSP, and the kerbal jumped every time
                    if (!idle) f.awakeUntil = Time.unscaledTime + StayAwake;
                    else if (Time.unscaledTime >= f.awakeUntil) { f.awake = false; continue; }
                    // under stress the stock face (a grin at speed and G) no longer waters the fear down
                    w = FaceMath.StressWeight(exprWeight, f.faceStress, f.tenseAt, f.panicAt);
                }
                if (w <= 0f) continue;
                f.lastExpr = FaceMath.Blend(f.kes.expression, mood, w, exprSign);
                if (!exprTest) f.lastExpr = exprSign * FaceMath.LimitFear(exprSign * f.lastExpr, f.calmStress);
                if (grin > 0f) f.lastExpr = exprSign * FaceMath.NoGrin(exprSign * f.lastExpr, grin);
                if (feel > 0f) f.lastExpr += (exprSign * f.mouth.Pose.expression - f.lastExpr) * feel;
                // a scream is always scared, also when the stress is still low
                if (!exprTest && f.screamW > 0f)
                    f.lastExpr += (exprSign * ScreamPose.Mood(f.scream, f.badass) - f.lastExpr) * FaceMath.Smooth01(f.screamW);
                f.anim.SetFloat(f.exprHash, f.lastExpr);
                if (f.hasVar) ApplyVariance(f, Math.Max(straight, Math.Max(exprTest ? 0f : f.mouth.Shape * Math.Min(1f, exprWeight * 1.25f), grin)) * (1f - FaceMath.Smooth01(f.screamW)));
                if (f.hasIdle) Wake(f);
                f.exprWritten = true;
            }
        }

        /// <summary>Which mouth it is. Stock writes both numbers every frame, so a value that is not ours is the stock one.</summary>
        private static void ApplyVariance(Face f, float w)
        {
            float v = f.anim.GetFloat(f.varHash), s = f.anim.GetFloat(f.secondHash);
            if (v != f.ourVar) f.stockVar = v;
            if (s != f.ourSecond) f.stockSecond = s;
            if (w <= 0f) { f.ourVar = f.ourSecond = -1f; return; }
            f.ourVar = f.stockVar + (f.mouth.Pose.variance - f.stockVar) * w;
            f.ourSecond = f.stockSecond + (f.mouth.Pose.second - f.stockSecond) * w;
            f.anim.SetFloat(f.varHash, f.ourVar);
            f.anim.SetFloat(f.secondHash, f.ourSecond);
        }

        private static readonly int FaceState = Animator.StringToHash("Facial Expressions"), HeadState = Animator.StringToHash("Head Rotation");

        /// <summary>
        /// After 10 calm seconds the Animator of a kerbal inside goes to an idle state that ignores the expression, so the mouth
        /// stayed still in a quiet ship. Stock leaves it in a snap of 0.04 s, so we fade ourselves. Stock writes the switch every
        /// frame and goes back to idle by itself when we stop.
        /// </summary>
        private static void Wake(Face f)
        {
            if (!f.awake && f.anim.GetBool(f.idleHash))
            {
                if (f.anim.HasState(0, FaceState)) f.anim.CrossFadeInFixedTime(FaceState, 0.3f, 0);
                if (f.anim.layerCount > 1 && f.anim.HasState(1, HeadState)) f.anim.CrossFadeInFixedTime(HeadState, 0.5f, 1);
            }
            f.awake = true;
            f.anim.SetBool(f.idleHash, false);
        }

        /// <summary>LateUpdate (after the Animator): the parameter still holds our value, or something wrote over it.</summary>
        private void CheckExpression()
        {
            foreach (Face f in faces.Values)
            {
                if (!f.exprWritten || f.anim == null) continue;
                bool ok = FaceMath.OverrideHeld(f.anim.GetFloat(f.exprHash), f.lastExpr);
                f.exprLost = !ok;
                if (ok) overrideOk++; else overrideLost++;
                if (!ok && !lostLogged)
                {
                    lostLogged = true;
                    Log.Info("Face: expression override lost on " + f.name + " (wrote " + f.lastExpr.ToString("0.00") + ", read " +
                             f.anim.GetFloat(f.exprHash).ToString("0.00") + ", Animator " + f.anim.updateMode + "/" + f.anim.cullingMode +
                             ", hooks " + (hookAnim ? "anim" : "-") + (hookFixed ? "+fixed" : "") + ")");
                }
            }
        }

        /// <summary>Busy crew and callout channels with a kerbal speaker (same rule as MouthDriver), with their mood.</summary>
        private void CollectSpeakers(float now)
        {
            speakers.Clear();
            speakerMoods.Clear();
            speakerScreams.Clear();
            speakerLines.Clear();
            speakerEmotions.Clear();
            speakingCount = 0;
            VoiceChannel[] crew = host.crew;
            VoiceChannel[] stage = SceneStage.Speakers;
            int need = (crew != null ? crew.Length : 0) + stage.Length + 1;
            if (speakingCh.Length < need) speakingCh = new VoiceChannel[need];
            if (crew != null)
                for (int i = 0; i < crew.Length; i++) AddSpeaker(crew[i]);
            AddSpeaker(host.calloutCh);
            for (int i = 0; i < stage.Length; i++) AddSpeaker(stage[i]);
            for (int i = 0; i < speakingCount; i++)
            {
                VoiceChannel c = speakingCh[i];
                Face f = GetFace(c.speaker.name, now);
                if (f == null || speakers.Contains(f)) continue;
                speakers.Add(f);
                speakerMoods.Add(MoodOf(c, c.line != null && c.line.Event == "scene" && host.roster != null ? host.roster.Find(c.speaker.name) : null));
                speakerScreams.Add(c.scream);
                speakerLines.Add(c.line);
                speakerEmotions.Add(c.emotion);
            }
        }

        private void TickScreams(float dt)
        {
            foreach (Face f in faces.Values)
            {
                int i = speakers.IndexOf(f);
                bool on = i >= 0 && speakerScreams[i] != Scream.None;
                f.screamT += dt * ScreamPose.Speed(f.scream);
                if (on && f.screamW > 0f && ScreamPose.Held(f.scream) && ScreamPose.Held(speakerScreams[i])) f.scream = speakerScreams[i];
                else if (on && f.scream != speakerScreams[i]) { f.scream = speakerScreams[i]; f.screamT = 0f; f.screamSeed = UnityEngine.Random.value * 6f; }
                f.screamW = FaceMath.Ramp(f.screamW, on, dt, ScreamPose.Rise, ScreamPose.Fall);
                if (f.screamW <= 0f) f.scream = Scream.None;
            }
        }

        private void AddSpeaker(VoiceChannel c)
        {
            if (c == null || c.src == null || !c.Busy || c.paused || c.speaker == null) return;
            speakingCh[speakingCount++] = c;
        }

        /// <summary>
        /// Mood of the playing line. The emotion of the line decides, and without one its band, event and phase do. Clips
        /// without a line (or band "none") use the speaker's current stress band.
        /// </summary>
        private static float MoodOf(VoiceChannel c, KerbalVoice aboard)
        {
            // the voice in a scene is a copy that doesn't know how tense the flight is, the one of the crew does
            KerbalVoice k = aboard ?? c.speaker;
            if (c.scream != Scream.None) return ScreamPose.Mood(c.scream, k.BadassEffective);
            string band = null, ev = null, phase = null;
            if (c.emotion != Emotion.None) return Emotions.Mood(c.emotion, k.BadassEffective);
            PhraseEntry e = c.line;
            if (e != null)
            {
                band = e.Band;
                ev = e.Event;
                phase = e.Phase;
            }
            if (string.IsNullOrEmpty(band) || band == "none") band = FaceMath.BandName((int)k.band);
            // the badass is a persona flag, only with personalityEffects
            return Math.Min(Emotions.PlainGrin, FaceMath.Mood(band, ev, phase, c.intercom, k.BadassEffective));
        }

        private static bool SamePart(Face a, Face b)
        {
            return !a.eva && !b.eva && a.part != null && ReferenceEquals(a.part, b.part);
        }

        // ---- LateUpdate and portraits: head turn ----

        private void LateUpdate()
        {
            long begin = FrameWatch.Begin();
            try { LateTick(); }
            finally { FrameWatch.End(begin); }
        }

        private void LateTick()
        {
            try { TickHead(); }
            catch (Exception e) { active = false; Log.Exception("FaceDriver.LateUpdate", e); }
            try { TickLids(); }
            catch (Exception e) { Log.Exception("FaceDriver.TickLids", e); }
        }

        // ---- eyelids ----

        private const float LidTestStep = 2.5f;   // s per pose
        private static readonly string[] LidTests = { "blinks", "smile", "worried", "high G", "impact", "fall", "gasp", "whimper",
                                                      "good news", "relief", "sun in the eyes", "startled", "bad news", "mourning", "drowsy", "passed out", "falls over" };
        private static readonly EyeReaction[] LidTestReactions = { EyeReaction.Joy, EyeReaction.Relief, EyeReaction.Glare, EyeReaction.Startle, EyeReaction.Grief };
        private int lidTestStep = -1;
        private readonly Dictionary<VoiceChannel, string> heardLines = new Dictionary<VoiceChannel, string>();

        /// <summary>Something happened: the eyes of everybody aboard the active vessel react. Works without a voice line.</summary>
        public void React(EyeReaction r)
        {
            if (r == EyeReaction.None || !lidsOn) return;
            Vessel v = FlightGlobals.ActiveVessel;
            foreach (Face f in faces.Values)
            {
                if (f.lid == null || f.root == null || f.vessel == null || !ReferenceEquals(f.vessel, v)) continue;
                // outside it is known whether the sun is in the face
                if (r == EyeReaction.Glare && f.eva && SunGlare(f) <= 0f) continue;
                f.lid.React(r);
            }
        }

        /// <summary>
        /// Bad news gives the crew a shock when its line starts to play, also from Mission Control. Only the first line of a
        /// scene, or they would jump at every answer. The emotion of the line does the rest.
        /// </summary>
        private void HearLine(VoiceChannel c)
        {
            if (c == null) return;
            string key = c.src != null && c.Busy ? c.phraseKey : null, old;
            heardLines.TryGetValue(c, out old);
            if (key == old) return;
            heardLines[c] = key;
            PhraseEntry e = key == null ? null : c.line;
            if (e == null || e.Seq > 1) return;
            EyeReaction r = EyeReactions.For(e.Event);
            if (r == EyeReaction.Startle || r == EyeReaction.Grief) React(r);
        }

        /// <summary>How much a kerbal outside looks into the sun, 0..1. Inside a ship nobody knows where the windows are.</summary>
        private float SunGlare(Face f)
        {
            if (!f.eva || f.vessel == null || !f.vessel.directSunlight || Planetarium.fetch == null || Planetarium.fetch.Sun == null) return 0f;
            // behind the gold visor the sun is no trouble
            if (f.evaBody != null && (f.evaBody.VisorState == KerbalEVA.VisorStates.Lowered || f.evaBody.VisorState == KerbalEVA.VisorStates.Lowering)) return 0f;
            Vector3 sun = ((Vector3)(Planetarium.fetch.Sun.position - f.vessel.GetWorldPos3D())).normalized;
            float glare = LidState.Smooth((Vector3.Dot(ForwardWorld(f, activeTuning), sun) - 0.6f) / 0.3f);
            // the ray comes last, most kerbals do not look at the sun
            return glare > 0f && !SunBlocked(f, sun) ? glare : 0f;
        }

        private const float SunCheckEvery = 0.25f;     // s
        private const float SunRay = 5000f;            // m. Loaded ships are closer than this
        private const int SunBlockers = 1 | 1 << 15;   // parts, and the terrain with the buildings
        private static readonly RaycastHit[] sunHits = new RaycastHit[8];

        /// <summary>A planet, a hill, a building or a part stands between the eyes and the sun.</summary>
        private static bool SunBlocked(Face f, Vector3 sun)
        {
            CelestialBody b = f.vessel.mainBody;
            if (b != null)
            {
                Vector3d p = f.vessel.GetWorldPos3D() - b.position, s = Planetarium.fetch.Sun.position - b.position;
                if (DcMath.InShadow(p.x, p.y, p.z, s.x, s.y, s.z, b.Radius)) return true;
            }
            int n = Physics.RaycastNonAlloc(f.root.position, sun, sunHits, SunRay, SunBlockers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = sunHits[i].collider;
                // the suit and the helmet of this kerbal do not count
                if (c != null && (f.evaBody == null || !c.transform.IsChildOf(f.evaBody.transform))) return true;
            }
            return false;
        }

        private void TickLids()
        {
            if (!wasEnabled || activeTuning == null) return;
            float now = Time.unscaledTime;
            float dt = host.paused ? 0f : Math.Min(Math.Max(0f, Time.unscaledDeltaTime), 0.1f);
            float impulse = host.stress != null ? host.stress.impulse : 0f;
            bool jolt = impulse > lastImpulse + 0.15f;
            lastImpulse = impulse;
            bool sync = now >= lidSyncAt;
            if (sync) lidSyncAt = now + 1f;
            bool sunCheck = now >= sunCheckAt;
            if (sunCheck) sunCheckAt = now + SunCheckEvery;
            if (lidsOn)
            {
                for (int k = 0; k < host.crew.Length; k++) HearLine(host.crew[k]);
                HearLine(host.calloutCh);
                HearLine(host.control);
            }
            int test = now < lidTestUntil ? Math.Min((int)((now - lidTestStart) / LidTestStep), LidTests.Length - 1) : -1;
            bool newTest = test >= 0 && test != lidTestStep;
            lidTestStep = test;
            if (test >= 0) lidTestName = LidTests[test];
            bool somber = host.director != null && host.director.Mourns;
            foreach (Face f in faces.Values)
            {
                if (f.root == null) continue;
                if (!lidsOn) { DropLids(f); continue; }
                if (f.lids != null && !f.lids.Alive) DropLids(f);
                if (f.lids == null)
                {
                    if (f.lidsMissing) continue;
                    string why;
                    f.lids = Eyelids.Build(f.root, f.kerbal, out why);
                    if (f.lids == null) { f.lidsMissing = true; Log.Info("Eyelids: none for " + f.name + ", " + why); continue; }
                    if (f.lid == null) f.lid = new LidState((int)StableHash.Hash(f.name, 31));
                    f.glare = 0f;
                    if (f.evaBody != null) f.bumps = EvaBumps.On(f.evaBody);
                    f.lidsLogAt = f.eva ? now + 3f : 0f;
                }
                else if (sync) f.lids.Sync();
                if (sunCheck) f.glare = SunGlare(f);

                f.lids.Follow();
                if (f.lidsLogAt > 0f && now > f.lidsLogAt)
                {
                    f.lidsLogAt = 0f;
                    Log.Info("Eyelids: outside, " + f.name + ", " + f.lids.Describe());
                }

                bool aboard = !f.eva && ReferenceEquals(f.vessel, FlightGlobals.ActiveVessel);   // the G force is only known there
                bool talking = f.speaking || f.listening || f.hearsControl;
                // the mood the face shows, so the eyes and the mouth say the same
                float stock = f.kes != null ? FaceMath.NoGrin(exprSign * f.kes.expression, FaceMath.Smooth01(f.noGrin)) : 0f;
                LidInput i = new LidInput
                {
                    outCold = f.outCold, scream = f.scream, screamW = f.screamW, gStrain = aboard && !f.directed && host.stress != null ? host.stress.gStrain : 0f,
                    mood = FaceMath.FaceMood(f.moodTarget, FaceMath.Smooth01(f.moodW), stock, f.faceStress, f.tenseAt, f.panicAt),
                    stress = f.faceStress, tenseAt = f.tenseAt, panicAt = f.panicAt, badass = f.badass, somber = somber && !f.directed, stupidity = f.stupidity,
                    flinch = aboard && jolt && !f.directed, cue = (f.wasTalking && !talking) || Math.Abs(f.yawTarget - f.lidYaw) > 8f, busy = talking,
                    glare = f.glare, rest = activeTuning.lidCalm, emotion = f.showing, own = FaceStyle.Eyes(f.showing, f.mouthNo), hears = f.hearsLine, lasting = f.mood != Emotion.None, slow = Eases(f), tired = f.mood != Emotion.None ? f.feels.Tired : 0f,
                    emotionW = f.mood != Emotion.None ? activeTuning.moodStrength * MoodLevel(f) : f.directed ? 1f : activeTuning.emotionStrength * LineShare(f)
                };
                if (f.evaBody != null && f.bumps != null)
                {
                    i.hit = f.bumps.Take();
                    i.down = f.evaBody.isRagdoll;
                }
                f.wasTalking = talking;
                f.lidYaw = f.yawTarget;
                if (test >= 0)
                {
                    i = LidTest(test, i.rest);
                    if (newTest && test >= 8 && test < 8 + LidTestReactions.Length) f.lid.React(LidTestReactions[test - 8]);
                }
                i.still = !host.settings.blinking;
                f.lid.Update(i, dt);
                if (f.lids.Apply(f.lid, lidForce, host.settings.eyelashes) && f.kerbal != null && activeTuning.portraitRefresh > 0.5f && host.portraits != null)
                    host.portraits.Request(f.kerbal);
            }
        }

        private static LidInput LidTest(int n, float rest)
        {
            LidInput i = new LidInput { tenseAt = 0.3f, panicAt = 0.7f, rest = rest, screamW = 1f };
            switch (n)
            {
                case 0: i.cue = true; break;
                case 1: i.mood = 1f; break;
                case 2: i.mood = -1f; break;
                case 3: i.gStrain = 1f; break;
                case 4: i.scream = Scream.Impact; break;
                case 5: i.scream = Scream.Fall; break;
                case 6: i.scream = Scream.Gasp; break;
                case 7: i.scream = Scream.Whimper; break;
                case 13: i.somber = true; break;
                case 14: i.drowsy = true; break;
                case 15: i.outCold = true; break;
                case 16: i.down = true; break;
            }
            return i;
        }

        private static void DropLids(Face f)
        {
            if (f.lids == null) return;
            f.lids.Destroy();
            f.lids = null;
        }

        private void TickHead()
        {
            if (!wasEnabled) { active = false; return; }
            CheckExpression();
            Tuning tu = activeTuning;
            if (tu == null) { active = false; return; }
            float now = Time.unscaledTime;
            float dt = Math.Min(Math.Max(0f, Time.unscaledDeltaTime), 0.1f);
            bool test = now < testUntil;
            float testYaw = FaceMath.TestYaw(now - testStart, tu.headTurnMaxDeg);

            foreach (Face f in faces.Values)
            {
                if (f.head == null || f.root == null) continue;
                Observe(f, true);
                Steady(f, dt);
                LookAround(f, !test, dt);
                if (!headOn) f.yawTarget = 0f;
                else if (test) f.yawTarget = testYaw;
                else if (f.lookAt != null && f.lookAt.lookSource != null) f.yawTarget = AngleTo(f, f.lookAt.lookSource.position, tu);
                else f.yawTarget = 0f;
                f.yaw = FaceMath.Follow(f.yaw, f.yawTarget, dt, tu.headTurnSpeed);
                if (f.yawTarget == 0f && Math.Abs(f.yaw) < YawEps) f.yaw = 0f;
                float nodTarget = headOn && !test ? NodTarget(f, dt, tu) : 0f;
                f.nod = FaceMath.Follow(f.nod, nodTarget, dt, 14f);
                if (nodTarget == 0f && Math.Abs(f.nod) < YawEps) f.nod = 0f;
                float tiltTo = 0f;
                if (headOn && !test && !f.speaking && f.showing == Emotion.Doubtful && !f.outCold && f.scream == Scream.None && f.lid != null)
                    tiltTo = Emotions.DoubtTilt * Math.Min(1f, f.lid.FeelingW) * (StableHash.Unit(f.name, 73) < 0.5 ? -1f : 1f);
                f.tilt = FaceMath.Follow(f.tilt, tiltTo, dt, 4f);
                if (tiltTo == 0f && Math.Abs(f.tilt) < YawEps) f.tilt = 0f;
                f.shakeYaw = f.shakeNod = 0f;
                if (headOn && !test && f.screamW > 0f)
                {
                    ScreamPose.Head(f.scream, f.screamT, f.screamSeed, out f.shakeYaw, out f.shakeNod);
                    float w = FaceMath.Smooth01(f.screamW);
                    f.shakeYaw *= w;
                    f.shakeNod *= tu.headNodInvert > 0.5f ? -w : w;
                }
                if (TickArms(f, tu, armsOn && !test) && f.kerbal != null && tu.portraitRefresh > 0.5f && host.portraits != null)
                    host.portraits.Request(f.kerbal);
                KeepAnimating(f, true);
                if (f.Moved || f.steadied || f.needFinal)
                {
                    Quaternion q = Compose(f, f.Yaw, f.Nod, tu);
                    // a slow drift needs it too: with only the 10 portraits per second of the game the head goes in steps
                    bool ours = f.Moved || !f.steadied || f.looks.Moving || Quaternion.Angle(q, f.portraitHead) > PortraitStep;
                    Write(f, q);
                    if (ours && f.kerbal != null && tu.portraitRefresh > 0.5f && host.portraits != null)
                    {
                        f.portraitHead = q;
                        host.portraits.Request(f.kerbal);
                    }
                }
                NoteJump(f, dt);
            }
            // the portrait camera and avatarTexture may appear after the face was resolved (same check as MouthDriver)
            if (now >= portraitCheckAt)
            {
                portraitCheckAt = now + 1f;
                foreach (Face f in faces.Values)
                    if (f.kerbal != null && (f.portraitCam != f.kerbal.kerbalCam || f.avatarTex != f.kerbal.avatarTexture)) portraitMapDirty = true;
            }
            if (portraitMapDirty) RebuildPortraitMap();
            active = true;

            if (now >= statusAt) { statusAt = now + 0.5f; status = BuildStatus(tu, test); }
        }

        /// <summary>
        /// KSP Retooled switches a portrait camera on for one frame at a time, so a kerbal inside keeps going in and out of view. The
        /// stock Animator only moves the bones while a camera sees them, and the head twitched with Crew Portrait Updates on 0.1 s and
        /// not on Every Frame. So the Animator runs every frame, and our pose always comes after it. Not only while we hold the head,
        /// because the body jumped to its new pose whenever a feeling came or went.
        /// </summary>
        private static void KeepAnimating(Face f, bool on)
        {
            if (f.anim == null || f.kerbal == null || f.eva) on = false;
            if (on == f.animates) return;
            f.animates = on;
            if (f.anim == null) return;
            if (on) { f.stockCulling = f.anim.cullingMode; f.anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
            else f.anim.cullingMode = f.stockCulling;
        }

        private int jumps;

        /// <summary>A head that still jumps goes to the log with everything that can move it, a few times per flight.</summary>
        private void NoteJump(Face f, float dt)
        {
            Quaternion q = f.head.localRotation;
            float angle = f.hasLastHead ? Quaternion.Angle(q, f.lastHead) : 0f;
            f.lastHead = q;
            f.hasLastHead = true;
            if (angle < JumpDeg || dt > 0.05f || f.screamW > 0f || f.eva || jumps >= 12) return;
            jumps++;
            Log.Info("Face: the head of " + f.name + " jumped " + angle.ToString("0.0") + " deg, shows " + Emotions.Name(f.showing) + ", expression " + f.lastExpr.ToString("0.00")
                     + (f.steadied ? ", held " + f.steadyLeft.ToString("0.0") : ", not held") + (f.awake ? ", awake" : ", idle") + (f.speaking ? ", speaks" : "")
                     + ", yaw " + f.Yaw.ToString("0.0") + ", nod " + f.Nod.ToString("0.0") + ", tilt " + f.tilt.ToString("0.0"));
        }

        /// <summary>The arms in a scream (ScreamPose). True when they were moved or put back this frame.</summary>
        private static bool TickArms(Face f, Tuning tu, bool on)
        {
            if (f.leftArm == null || f.rightArm == null || !f.leftArm.Alive || !f.rightArm.Alive) return false;
            // on a ladder the hands hold on, and in ragdoll the physics move the arms
            if (f.evaBody != null && f.evaBody.isRagdoll) { f.armsWritten = false; return false; }
            if (f.evaBody != null && f.evaBody.OnALadder) on = false;
            float w = on && f.screamW > 0f ? FaceMath.Smooth01(f.screamW) * ScreamPose.ArmAmount(f.scream, f.screamT, f.badass) : 0f;
            if (w <= 0f && !f.armsWritten) return false;
            ResetArms(f);
            if (w <= 0f) return true;
            Vector3 up = AxisWorld(f, tu), fwd = ForwardWorld(f, tu);
            Vector3 left = Vector3.ProjectOnPlane(f.leftArm.upper.t.position - f.rightArm.upper.t.position, up).normalized;
            for (int i = 0; i < 2; i++)
            {
                Arm a = i == 0 ? f.leftArm : f.rightArm;
                Vector3 side = i == 0 ? left : -left;
                float ux, uy, uz, fx, fy, fz;
                ScreamPose.Arm(f.scream, i == 0, f.screamT, f.screamSeed, out ux, out uy, out uz, out fx, out fy, out fz);
                a.upper.Aim(a.fore.t, side * ux + up * uy + fwd * uz, w);
                a.fore.Aim(a.wrist, side * fx + up * fy + fwd * fz, w);
                if (f.evaBody != null) KeepOffHelmet(a, f.evaBody.helmetCollider, side, Mathf.Clamp01(w * 4f));
            }
            f.armsWritten = true;
            return true;
        }

        private const float ArmThick = 0.05f;     // m, half a sleeve or glove. A guess
        private const float HandLength = 0.09f;   // m, from the wrist to the fingertips. A guess

        /// <summary>The EVA helmet is a lot bigger than the one in the cabin. KSP has a sphere around it, which shrinks when the helmet comes
        /// off. First the elbow goes out of it and then the forearm with the hand.</summary>
        private static void KeepOffHelmet(Arm a, SphereCollider helmet, Vector3 side, float w)
        {
            if (helmet == null) return;
            Vector3 middle = helmet.transform.TransformPoint(helmet.center), size = helmet.transform.lossyScale;
            float radius = helmet.radius * Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) + ArmThick;
            TurnAway(a.upper, a.fore.t, middle, radius, 0f, side, w);
            TurnAway(a.fore, a.wrist, middle, radius, HandLength, side, w);
        }

        private static void TurnAway(Bone b, Transform end, Vector3 middle, float radius, float extra, Vector3 side, float w)
        {
            Vector3 dir = end.position - b.t.position, to = middle - b.t.position;
            float least = (float)ScreamPose.ClearAngle(to.magnitude, dir.magnitude + extra, radius);
            float angle = Vector3.Angle(to, dir);
            if (angle >= least) return;
            // the shortest way out. One that points at the middle has no shortest way, so it goes to its own side
            Vector3 axis = Vector3.Cross(to, angle > 1f ? dir : side);
            if (axis.sqrMagnitude < 1e-10f) return;
            b.Aim(end, Quaternion.AngleAxis(least, axis.normalized) * to, w);
        }

        private static void ResetArms(Face f)
        {
            f.leftArm.upper.Reset();
            f.leftArm.fore.Reset();
            f.rightArm.upper.Reset();
            f.rightArm.fore.Reset();
            f.armsWritten = false;
        }

        /// <summary>Upper arm, forearm and wrist of one side in the skeleton of this head. Null when they do not hang
        /// together as expected, then the arms stay as they are.</summary>
        private static Arm FindArm(Transform head, Transform root, string side)
        {
            string pre = "bn_" + side + "_";
            for (Transform p = head; p != null; p = p.parent)
            {
                Transform fore = null, wrist = null;
                foreach (Transform t in p.GetComponentsInChildren<Transform>(true))
                {
                    if (fore == null && t.name == pre + "elbow_a01") fore = t;
                    else if (wrist == null && t.name == pre + "wrist01") wrist = t;
                }
                if (fore != null && wrist != null && wrist.IsChildOf(fore))
                    for (Transform u = fore.parent; u != null && u != root; u = u.parent)
                        if (u.name.StartsWith(pre + "arm01"))
                            return new Arm { upper = new Bone(u), fore = new Bone(fore), wrist = wrist };
                if (p == root) break;
            }
            return null;
        }

        /// <summary>Head nod in degrees: the speaker dips the head on stressed syllables (the mouth gets wider than
        /// its average), a listener in the same part nods once when a line that is not a fearful one ends.</summary>
        private float NodTarget(Face f, float dt, Tuning tu)
        {
            bool looking = f.lookAt != null && f.lookScale >= 1f;
            if (f.wasLooking && !looking && !f.speaking && f.moodTarget > -0.3f) f.listenNodT = 0f;
            f.wasLooking = looking;
            float accent = 0f;
            float open = f.speaking && host.mouth != null ? host.mouth.Speech(f.name) : 0f;
            accent = FaceMath.Accent(ref f.nodFast, ref f.nodSlow, open, dt);
            float listen = 0f;
            if (f.listenNodT >= 0f)
            {
                f.listenNodT += dt;
                listen = FaceMath.ListenerNod(f.listenNodT, ListenNodTime);
                if (f.listenNodT > ListenNodTime) f.listenNodT = -1f;
            }
            float deg = tu.headNodDeg * Math.Max(accent, 0.8f * listen);
            return tu.headNodInvert > 0.5f ? -deg : deg;
        }

        /// <summary>Turn target in degrees for f toward a world position, limited and scaled.</summary>
        private static float AngleTo(Face f, Vector3 target, Tuning tu)
        {
            Vector3 axis = AxisWorld(f, tu);
            Vector3 fwd = ForwardWorld(f, tu);
            Vector3 to = target - f.head.position;
            float a = FaceMath.SignedAngleAround(axis.x, axis.y, axis.z, fwd.x, fwd.y, fwd.z, to.x, to.y, to.z);
            return FaceMath.TurnTarget(a, tu.headTurnMaxDeg, f.lookScale);
        }

        private static Vector3 AxisWorld(Face f, Tuning tu)
        {
            switch (FaceMath.AxisIndex(tu.headTurnAxis))
            {
                case 0: return f.root.right;
                case 1: return f.root.up;
                default: return f.root.forward;
            }
        }

        /// <summary>Body forward (+Z of the root, -Z with headTurnInvert). With the turn axis on Z the root up is used.</summary>
        private static Vector3 ForwardWorld(Face f, Tuning tu)
        {
            Vector3 v = FaceMath.AxisIndex(tu.headTurnAxis) == 2 ? f.root.up : f.root.forward;
            return tu.headTurnInvert > 0.5f ? -v : v;
        }

        /// <summary>Animator pose of the head with a rotation of yaw degrees around the world turn axis and a nod of
        /// nod degrees around the side axis (turn axis cross forward) applied on top.</summary>
        private static Quaternion Compose(Face f, float yaw, float nod, Tuning tu)
        {
            Quaternion from = f.steadied ? f.steady : f.animPose;
            if (f.steadied && f.looks != null) { yaw += f.looks.Yaw; nod += f.looks.Nod; }
            if (yaw == 0f && nod == 0f && f.tilt == 0f) return from;
            Transform p = f.head.parent;
            Vector3 axisW = AxisWorld(f, tu);
            Vector3 axisP = p != null ? p.InverseTransformDirection(axisW) : axisW;
            Quaternion q = Quaternion.AngleAxis(yaw, axisP);
            if (nod != 0f)
            {
                Vector3 sideW = Vector3.Cross(axisW, ForwardWorld(f, tu));
                if (sideW.sqrMagnitude > 1e-6f)
                {
                    Vector3 sideP = p != null ? p.InverseTransformDirection(sideW.normalized) : sideW.normalized;
                    q = Quaternion.AngleAxis(nod, sideP) * q;
                }
            }
            if (f.tilt != 0f)
            {
                Vector3 fwdW = ForwardWorld(f, tu);
                q *= Quaternion.AngleAxis(f.tilt, p != null ? p.InverseTransformDirection(fwdW) : fwdW);
            }
            return q * from;
        }

        /// <summary>
        /// Inside a ship KSP picks the turn of the head with the same numbers as the mouth. So every new mouth of ours also
        /// picked another head pose and the head jumped there. The head poses of the men also start again and again, and the women
        /// have them once, so a man with a feeling kept bobbing. While we steer the mouth the head only drifts toward that pose, too
        /// slow for a bob. Only a scream comes through as fast as it is. A scared head shakes along quickly but without the jumps between two poses, a scared man does not lean to the sides, and after that it comes back quickly.
        /// </summary>
        private void Steady(Face f, float dt)
        {
            const float letGo = 2f;
            if (exprPass && f.hasIdle && f.awake) f.steadyLeft = letGo;
            else if (f.steadied) f.steadyLeft -= dt;
            if (f.steadyLeft <= 0f) { f.steadied = false; return; }
            if (!f.steadied)
            {
                f.steadied = true;
                f.steady = f.animPose;
                f.headSpeed = 0f;
                return;
            }
            // free is how much of the pose comes through at once: in a scream, and in the end when we let go of the head
            float fear = FaceMath.Clamp01((-exprSign * f.lastExpr - 0.6f) / 0.3f);
            float free = Math.Max(FaceMath.Smooth01(f.screamW), FaceMath.Smooth01(1f - f.steadyLeft / letGo));
            // one of the fear poses rocks the head 20 degrees to both sides, and a man does that without end
            f.level = FaceMath.Ramp(f.level, f.man && f.awake && (f.showing == Emotion.Scared || fear > 0f), dt, 0.2f, 0.6f);
            Quaternion to = f.animPose;
            if (f.level > 0f)
            {
                Transform p = f.head.parent;
                Vector3 ahead = ForwardWorld(f, activeTuning);
                if (p != null) ahead = p.InverseTransformDirection(ahead);
                FaceMath.Level(ref to.x, ref to.y, ref to.z, ref to.w, ahead.x, ahead.y, ahead.z, FaceMath.Smooth01(f.level));
            }
            float angle = Quaternion.Angle(f.steady, to);
            if (free > 0f || f.awake && fear > 0f) f.settle = 1.5f;
            else f.settle -= dt;
            float step = f.settle > 0f ? FaceMath.HeadStep(angle, ref f.headSpeed, dt) : FaceMath.HeadStep(angle, ref f.headSpeed, dt, FaceMath.DriftPull, FaceMath.DriftTop);
            step += (angle - step) * free;
            f.steady = angle > 1e-3f ? Quaternion.Slerp(f.steady, to, step / angle) : to;
        }

        /// <summary>
        /// The held head looks around a bit, or it stays in one pose until the feeling is over. Not while it looks at somebody, and a
        /// scream has its own moves. When we let go it is back at the pose of KSP before Steady is.
        /// </summary>
        private void LookAround(Face f, bool on, float dt)
        {
            if (f.looks == null) f.looks = new HeadLooks(f.name);
            if (!f.steadied) { f.looks.Reset(); return; }
            if (host.paused) dt = 0f;
            bool quiet = f.showing == Emotion.Sad || f.showing == Emotion.Bored;
            f.looks.Update(on && f.awake && exprPass && f.lookAt == null && !f.outCold && f.scream == Scream.None, quiet ? 0.6f : 1f, dt);
        }

        /// <summary>A bone value different from our last write came from the Animator: it is the new Animator pose.</summary>
        private static void Observe(Face f, bool frame)
        {
            Quaternion cur = f.head.localRotation;
            if (!f.hasWritten || !Same(cur, f.lastWritten))
            {
                f.animPose = cur;
                if (frame) f.animatorWrites = f.hasWritten;
            }
            else if (frame) f.animatorWrites = false;
        }

        private static void Write(Face f, Quaternion q)
        {
            Transform h = f.head;
            if (h == null) return;
            h.localRotation = q;
            f.lastWritten = h.localRotation;
            f.hasWritten = true;
            f.needFinal = f.Moved || f.steadied;
        }

        /// <summary>Camera.onPreCull: a kerbalCam portrait render (avatar coroutine, before the Animator and LateUpdate).</summary>
        private void OnCameraPreCull(Camera cam)
        {
            if (!active || (portraitCams.Count == 0 && portraitTextures.Count == 0) || ReferenceEquals(cam, null)) return;
            Face f;
            try
            {
                // Most pods render portraits with InternalSeat.portraitCamera into Kerbal.avatarTexture, not kerbalCam.
                if (!portraitCams.TryGetValue(cam.GetInstanceID(), out f))
                {
                    RenderTexture rt = cam.targetTexture;
                    if (ReferenceEquals(rt, null) || !portraitTextures.TryGetValue(rt.GetInstanceID(), out f)) return;
                }
                if (f.head == null || f.root == null) return;
                if (PortraitRefresh.Rendering) return; // our end-of-frame render: LateUpdate already set the head
                f.portraitSeen++;
                if (!f.Moved && !f.steadied) return; // not turned: the Animator pose stays untouched
                Tuning tu = activeTuning;
                if (tu == null) return;
                Observe(f, false);
                Write(f, Compose(f, f.Yaw, f.Nod, tu));
                f.portraitApplied++;
            }
            catch (Exception e)
            {
                if (!preCullLogged) { preCullLogged = true; Log.Exception("FaceDriver.OnCameraPreCull", e); }
            }
        }

        private void RebuildPortraitMap()
        {
            portraitMapDirty = false;
            portraitCams.Clear();
            portraitTextures.Clear();
            foreach (Face f in faces.Values)
            {
                if (f.kerbal != null) { f.portraitCam = f.kerbal.kerbalCam; f.avatarTex = f.kerbal.avatarTexture; }
                if (f.head == null) continue;
                if (f.avatarTex != null) portraitTextures[f.avatarTex.GetInstanceID()] = f;
                if (f.portraitCam == null) continue;
                f.portraitCamId = f.portraitCam.GetInstanceID();
                portraitCams[f.portraitCamId] = f;
            }
        }

        private static bool Same(Quaternion a, Quaternion b)
        {
            return Math.Abs(a.x - b.x) < 1e-5f && Math.Abs(a.y - b.y) < 1e-5f &&
                   Math.Abs(a.z - b.z) < 1e-5f && Math.Abs(a.w - b.w) < 1e-5f;
        }

        private void RestoreAll()
        {
            foreach (Face f in faces.Values) Restore(f);
        }

        private static void Restore(Face f)
        {
            try { DropLids(f); } catch (Exception) { }
            try { KeepAnimating(f, false); } catch (Exception) { }
            try
            {
                if (f.head != null && f.hasWritten && Same(f.head.localRotation, f.lastWritten))
                    f.head.localRotation = f.animPose;
                f.yaw = 0f;
                f.nod = 0f;
                f.tilt = f.shakeYaw = f.shakeNod = f.screamW = 0f;
                if (f.armsWritten && f.leftArm.Alive && f.rightArm.Alive && (f.evaBody == null || !f.evaBody.isRagdoll)) ResetArms(f);
                f.listenNodT = -1f;
                f.steadied = false;
                if (f.looks != null) f.looks.Reset();
                f.steadyLeft = 0f;
                f.needFinal = false;
            }
            catch (Exception) { }
        }

        // ---- resolution ----

        /// <summary>After CrewChanged: resolve the active crew again, keep faces whose rig is unchanged, restore the rest.</summary>
        private void Rebuild(float now)
        {
            crewDirty = false;
            prefetchAt = now + PrefetchEvery;
            Dictionary<string, Face> old = new Dictionary<string, Face>(faces);
            faces.Clear();
            portraitCams.Clear();
            portraitTextures.Clear();
            portraitMapDirty = true;
            ResolveActiveCrew(now);
            foreach (KeyValuePair<string, Face> kv in old)
            {
                Face nf;
                if (faces.TryGetValue(kv.Key, out nf) && Reusable(kv.Value, nf))
                {
                    Face o = kv.Value;
                    o.vessel = nf.vessel;
                    o.part = nf.part;
                    o.kerbal = nf.kerbal;
                    o.portraitCam = nf.portraitCam;
                    o.lookSource = nf.lookSource;
                    o.root = nf.root;
                    o.eva = nf.eva;
                    faces[kv.Key] = o;
                }
                else Restore(kv.Value);
            }
        }

        private static bool Reusable(Face o, Face n)
        {
            return o.head != null && ReferenceEquals(o.head, n.head) && ReferenceEquals(o.kes, n.kes);
        }

        private void DropDead()
        {
            dropKeys.Clear();
            foreach (KeyValuePair<string, Face> kv in faces)
                if (kv.Value.root == null) dropKeys.Add(kv.Key);
            for (int i = 0; i < dropKeys.Count; i++)
            {
                faces.Remove(dropKeys[i]);
                portraitMapDirty = true;
            }
        }

        private void ResolveActiveCrew(float now)
        {
            Vessel av = FlightGlobals.ActiveVessel;
            if (av == null) return;
            List<ProtoCrewMember> crew = av.RealCrew();
            for (int i = 0; i < crew.Count; i++)
                if (crew[i] != null) GetFace(crew[i].name, now);
            // everybody outside nearby has a face too, or they lose their eyelids when you switch away
            List<Vessel> loaded = FlightGlobals.VesselsLoaded;
            for (int i = 0; i < loaded.Count; i++)
            {
                Vessel v = loaded[i];
                if (v == null || ReferenceEquals(v, av)) continue;
                List<ProtoCrewMember> others = v.RealCrew();
                // and so does the crew of a ship you can look into through the windows, with a mod
                for (int j = 0; j < others.Count; j++)
                    if (others[j] != null && (v.isEVA || ModelOf(others[j]) != null)) GetFace(others[j].name, now);
            }
        }

        private Face GetFace(string name, float now)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Face f;
            if (faces.TryGetValue(name, out f))
            {
                if (f.root != null) return f;
                faces.Remove(name);
                portraitMapDirty = true;
            }
            float until;
            if (missingUntil.TryGetValue(name, out until) && now < until) return null;
            f = Resolve(name);
            if (f == null) { missingUntil[name] = now + RetryResolve; return null; }
            missingUntil.Remove(name);
            faces[name] = f;
            portraitMapDirty = true;
            return f;
        }

        /// <summary>The model in the seat of a ship. KSP or another mod must have made the inside of that ship.</summary>
        private static Kerbal ModelOf(ProtoCrewMember pcm)
        {
            Kerbal k = pcm.KerbalRef;
            if (k == null && pcm.seat != null) k = pcm.seat.kerbalRef;
            return k;
        }

        private static Face Inside(Vessel v, string name, bool dbg)
        {
            if (v == null || v.isEVA) return null;
            List<ProtoCrewMember> crew = v.RealCrew();
            for (int i = 0; i < crew.Count; i++)
            {
                if (crew[i] == null || crew[i].name != name) continue;
                Kerbal k = ModelOf(crew[i]);
                Face f = k != null ? MakeFace(name, k.transform, false, dbg) : null;
                if (f == null) return null;
                f.kerbal = k;
                f.vessel = v;
                f.part = k.InPart;
                f.portraitCam = k.kerbalCam;
                if (k.headTransform != null) f.lookSource = k.headTransform;
                return f;
            }
            return null;
        }

        private Face Resolve(string name)
        {
            bool dbg = host != null && host.settings != null && host.settings.mouthDebug;
            try
            {
                Vessel av = FlightGlobals.ActiveVessel;
                Face inside = Inside(av, name, dbg);
                if (inside != null) return inside;
                List<Vessel> loaded = FlightGlobals.VesselsLoaded;
                for (int i = 0; i < loaded.Count; i++)
                {
                    Vessel v = loaded[i];
                    if (v == null || v.rootPart == null) continue;
                    if (!v.isEVA)
                    {
                        if (!ReferenceEquals(v, av) && (inside = Inside(v, name, dbg)) != null) return inside;
                        continue;
                    }
                    List<ProtoCrewMember> crew = v.RealCrew();
                    if (crew.Count == 0 || crew[0] == null || crew[0].name != name) continue;
                    KerbalEVA eva = v.rootPart.GetComponent<KerbalEVA>();
                    Transform root = eva != null ? eva.transform : v.rootPart.transform;
                    Face f = MakeFace(name, root, true, dbg);
                    if (f == null) continue;
                    f.vessel = v;
                    return f;
                }
                // command seat: the kerbal's own EVA model, as a part of the seat's vessel
                ProtoCrewMember seated;
                Part seat = SeatedKerbal.Find(name, out seated);
                if (seat != null)
                {
                    Face f = MakeFace(name, seat.transform, true, dbg);
                    if (f != null)
                    {
                        f.vessel = seat.vessel;
                        return f;
                    }
                }
                if (dbg) Log.Info("Face: no face found for " + name);
            }
            catch (Exception e) { Log.Exception("FaceDriver.Resolve", e); }
            return null;
        }

        private static Face MakeFace(string name, Transform root, bool eva, bool dbg)
        {
            kerbalExpressionSystem kes = root.GetComponent<kerbalExpressionSystem>();
            if (kes == null) kes = root.GetComponentInChildren<kerbalExpressionSystem>(true);
            Transform head = FindHead(root);
            if (kes == null && head == null)
            {
                if (dbg) Log.Info("Face: " + (eva ? "EVA " : "IVA ") + name + ": no kerbalExpressionSystem and no " + HeadBone);
                return null;
            }
            Face f = new Face();
            f.name = name;
            f.root = root;
            f.eva = eva;
            f.kes = kes;
            f.head = head;
            f.lookSource = head;
            if (head != null)
            {
                f.animPose = head.localRotation;
                f.lastWritten = f.animPose;
                f.leftArm = FindArm(head, root, "l");
                f.rightArm = FindArm(head, root, "r");
                if (eva) f.evaBody = root.GetComponentInParent<KerbalEVA>();
                if (f.leftArm == null || f.rightArm == null) Log.Info("Face: no arm bones found for " + name + ", the arms stay still in a scream");
            }
            if (kes != null)
            {
                f.exprHash = Animator.StringToHash(ExprParam(kes));
                CheckExpr(f);
            }
            if (dbg)
            {
                Log.Info("Face: " + (eva ? "EVA " : "IVA ") + name + ": expression " + (f.hasExpr ? "yes" : "no") +
                         (f.anim != null ? " (Animator " + f.anim.updateMode + "/" + f.anim.cullingMode + ")" : "") +
                         ", head " + (head != null ? head.name : "not found") +
                         ", arms " + (f.leftArm != null && f.rightArm != null ? "yes" : "no"));
            }
            return f;
        }

        private static string ExprParam(kerbalExpressionSystem kes)
        {
            return string.IsNullOrEmpty(kes.expressionParameterName) ? "Expression" : kes.expressionParameterName;
        }

        /// <summary>Animator and expression parameter of a face. Before the Animator is initialised the answer is no.</summary>
        private static void CheckExpr(Face f)
        {
            if (f.kes == null) return;
            if (f.anim == null) f.anim = f.kes.animator != null ? f.kes.animator : f.root.GetComponentInChildren<Animator>(true);
            f.hasExpr = HasParam(f.anim, ExprParam(f.kes), AnimatorControllerParameterType.Float);
            string v = f.kes.varianceParameterName, s = f.kes.secondaryVarianceParameterName, idle = f.kes.idleBoolName;
            f.hasVar = HasParam(f.anim, v, AnimatorControllerParameterType.Float) && HasParam(f.anim, s, AnimatorControllerParameterType.Float);
            f.hasIdle = HasParam(f.anim, idle, AnimatorControllerParameterType.Bool);
            if (f.hasVar) { f.varHash = Animator.StringToHash(v); f.secondHash = Animator.StringToHash(s); }
            if (f.hasIdle) f.idleHash = Animator.StringToHash(idle);
        }

        /// <summary>
        /// Prefetch tick: a face whose Animator was not initialised yet when it was resolved (hasExpr false) is checked
        /// again, so the expression is not off for the rest of the flight.
        /// </summary>
        private void RecheckExpressions()
        {
            bool dbg = host != null && host.settings != null && host.settings.mouthDebug;
            foreach (Face f in faces.Values)
            {
                if (f.hasExpr || f.kes == null || f.root == null) continue;
                CheckExpr(f);
                if (f.hasExpr && dbg) Log.Info("Face: " + f.name + ": expression found on a later check");
            }
        }

        /// <summary>True when the Animator has this parameter (a write to a missing one logs a warning).</summary>
        private static bool HasParam(Animator an, string param, AnimatorControllerParameterType type)
        {
            // an Animator that is not initialised yet has no parameters: no cached "no" from that (rechecked later)
            if (an == null || an.runtimeAnimatorController == null || !an.isInitialized) return false;
            AnimatorControllerParameter[] ps = an.parameters;
            for (int i = 0; i < ps.Length; i++)
                if (ps[i].name == param && ps[i].type == type) return true;
            return false;
        }

        /// <summary>bn_headPivot_b01, or the shallowest bone with "headpivot" in its name that is not an end bone.</summary>
        private static Transform FindHead(Transform root)
        {
            Transform best = null;
            int bestDepth = int.MaxValue;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t.name == HeadBone) return t;
                string low = t.name.ToLowerInvariant();
                if (!low.Contains("headpivot_b") || low.StartsWith("be_")) continue;
                int d = 0;
                for (Transform p = t; p != null && p != root; p = p.parent) d++;
                if (d < bestDepth) { best = t; bestDepth = d; }
            }
            return best;
        }

        private string BuildStatus(Tuning tu, bool test)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("face: ").Append(faces.Count).Append(" kerbal(s), expr ").Append(exprOn ? "on" : "off")
              .Append(", head ").Append(headOn ? "on" : "off").Append(" axis ").Append("XYZ"[FaceMath.AxisIndex(tu.headTurnAxis)])
              .Append(tu.headTurnInvert > 0.5f ? " inverted" : "").Append(" max ").Append(tu.headTurnMaxDeg.ToString("0")).Append(" deg");
            if (test) sb.Append(", TEST");
            if (overrideOk + overrideLost > 0)
                sb.Append(overrideLost == 0 ? ", override ok" : ", override lost " + overrideLost + "/" + (overrideOk + overrideLost));
            overrideOk = overrideLost = 0;
            foreach (Face f in faces.Values)
            {
                bool stressed = f.faceStress > f.tenseAt;
                if (!f.speaking && !f.listening && f.moodW <= 0f && f.yaw == 0f && !stressed && !test) continue;
                sb.Append(" | ").Append(f.name).Append(f.eva ? " EVA" : " IVA")
                  .Append(f.speaking ? " speaks" : (f.listening ? " listens" : ""))
                  .Append(" mood ").Append(f.moodTarget.ToString("0.00"))
                  .Append(" w ").Append(f.moodW.ToString("0.00"));
                if (stressed) sb.Append(" sk ").Append(f.faceStress.ToString("0.00")).Append(" cap ")
                                .Append(FaceMath.StressCap(f.faceStress, f.tenseAt, f.panicAt).ToString("0.00"));
                if (f.exprWritten && f.kes != null)
                {
                    sb.Append(" expr ").Append(f.kes.expression.ToString("0.00")).Append("->").Append(f.lastExpr.ToString("0.00"));
                    if (f.exprLost) sb.Append(" LOST");
                }
                else if (!f.hasExpr) sb.Append(" no expr");
                if (f.head != null)
                {
                    sb.Append(" yaw ").Append(f.yaw.ToString("0")).Append("/").Append(f.yawTarget.ToString("0"));
                    if (f.lookAt != null) sb.Append(" at ").Append(f.lookAt.name);
                    if (f.animatorWrites) sb.Append(" anim");
                    if (f.portraitCam != null) sb.Append(" portrait ").Append(f.portraitApplied).Append('/').Append(f.portraitSeen);
                }
                else sb.Append(" no head");
            }
            return sb.ToString();
        }
    }
}
