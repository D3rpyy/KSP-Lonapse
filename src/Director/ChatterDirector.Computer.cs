// MechJeb beeps at everything it does (MechJebBridge). The beep has a channel of its own, so it does not wait until the others
// are done talking. What the probe, the crew or Mission Control say about it is apart: that waits for free air, is dropped when it
// is too late, and has a maximum (AutopilotComments). The beeps are the lines mechjeb_says_ in Phrases/Probe/events.tsv.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float BeepLate = 6f, BeepPause = 0.4f, ProbeWait = 3f, CalloutWait = 2f, PraiseShare = 0.35f, StageJokeShare = 0.25f;
        const float AnswerShare = 0.45f, StageCheckShare = 0.6f, ReplyWait = 3f;
        const float ProbeThinksMin = 0.9f, ProbeThinksMax = 1.2f;   // s of silence before the probe beeps back, so it does not sound like one long beep
        struct Saying { public string topic; public float at; }
        readonly List<Saying> sayings = new List<Saying>();
        readonly AutopilotComments comments = new AutopilotComments();
        float computerClock, computerFree;
        string commentTopic, lastComputerBeep;
        float commentAt;

        /// <summary>Another ship: nothing that waits is about this one.</summary>
        public void ComputerReset() { sayings.Clear(); replies.Clear(); commentTopic = checkTopic = saidTopic = null; comments.Reset(); checks.Reset(); }

        /// <summary>MechJeb beeps about this topic as soon as its last beep is done.</summary>
        public void ComputerSays(string topic, float now)
        {
            if (topic != null && !sayings.Exists(s => s.topic == topic)) sayings.Add(new Saying { topic = topic, at = now });
        }

        /// <summary>Every frame, also in time warp when the rest is quiet.</summary>
        public void ComputerTick(float now)
        {
            computerClock = now;
            sayings.RemoveAll(s => now - s.at > BeepLate);
            ReplyTick(now);
            if (sayings.Count == 0 || now < computerFree || !host.ComputerMayBeep || host.computerCh.Busy) return;
            // two beeps at once over the link are hard to tell apart, so the probe may finish first
            if (host.probeMode && host.beep[1].Busy && now - sayings[0].at < ProbeWait) return;
            // a callout is one word, so that may finish too
            if (host.calloutCh.Busy && now - sayings[0].at < CalloutWait) return;
            string topic = sayings[0].topic;
            sayings.RemoveAt(0);
            PhraseScene sc;
            PhraseEntry e = ComputerLine(topic, out sc);
            if (e == null) return;
            float seconds = PlayComputer(e);
            computerFree = now + seconds + BeepPause;
            PrepareCheck(sc, topic, now, seconds);
        }

        // ---- the probe answers MechJeb ----

        readonly ProbeChecks checks = new ProbeChecks();
        readonly List<PhraseEntry> replies = new List<PhraseEntry>();   // the beeps that still come: the probe, MechJeb, the probe
        readonly Utterance checkBeep = new Utterance();
        bool checkStarted;
        float replyAt, replySince;
        string replyTopic, checkTopic;      // what waits, and the last topic that the probe did check
        PhraseScene checkScene;             // Mission Control closes this one
        float checkAt;

        /// <summary>The probe checks what MechJeb just did, with the beep that belongs to it. Now and then MechJeb beeps back.</summary>
        void PrepareCheck(PhraseScene said, string topic, float now, float seconds)
        {
            replies.Clear();
            if (!host.probeMode || host.ProbeIsComputer || !checks.Wants(topic, now)) return;
            PhraseScene sc = said;
            if (topic == "stage" && rng.NextDouble() < StageCheckShare)
                sc = PickProbe(ProbeRules.AutopilotEvent, x => x.Topic == AutopilotComments.StageCheck, AutopilotComments.StageCheck) ?? said;
            PhraseEntry check = PlayLines(sc).Find(l => l.Role == PhraseTable.RoleProbe && !MechJebRules.IsBeep(l.ClipKey));
            if (check == null) return;
            replies.Add(check);
            if (checks.WantsAnswer(now) && rng.NextDouble() < AnswerShare)
            {
                PhraseScene back = PickProbe(ProbeRules.AutopilotEvent, x => x.Topic == ProbeChecks.AnswerTopic, ProbeChecks.AnswerTopic);
                if (back != null)
                {
                    replies.AddRange(PlayLines(back).FindAll(l => l.Role == PhraseTable.RoleProbe));
                    if (back.McLines > 0) sc = back;
                }
            }
            checkScene = sc;
            replyTopic = topic;
            checkStarted = false;
            replySince = now;
            replyAt = now + seconds + U(ProbeThinksMin, ProbeThinksMax);
        }

        void ReplyTick(float now)
        {
            if (replies.Count == 0 || now < replyAt) return;
            // MechJeb already does the next thing, or somebody else kept talking
            if (checkStarted && sayings.Count > 0 || now - replySince > (checkStarted ? ReplyWait : ProbeChecks.Late)) { replies.Clear(); return; }
            if (!host.probeMode || !host.CanStartAudio || radioSilent || !host.settings.radioEnabled || !ProbeLink || ProbeAsleep || CrashCertain || ScreamOnAir) return;
            if (host.beep[1].Busy || host.computerCh.Busy || host.control.Busy || host.calloutCh.Busy) return;
            if (!checkStarted && (!AirFree || runtimeChatPending)) return;
            PhraseEntry e = replies[0];
            float seconds = 1f;
            if (MechJebRules.IsBeep(e.ClipKey))
            {
                seconds = PlayComputer(e);
                computerFree = now + seconds + BeepPause;
                checks.Answered(now);
            }
            else
            {
                checkBeep.Set(UttKind.ProbeBeep, null, 0f, 0f, null);
                checkBeep.entry = e;
                checkBeep.text = PhraseClips.Subtitle(e);   // a scared probe still says what it checks
                VoiceChannel ch;
                if (StartProbe(checkBeep, out ch) == StartResult.Skip) { replies.Clear(); return; }
                if (ch != null) seconds = ch.duration;
                Log.Info("Probe " + (checkStarted ? "answers" : "checks " + replyTopic) + ": " + PhraseClips.Subtitle(e));
            }
            if (!checkStarted) { checkStarted = true; checkTopic = replyTopic; checkAt = now; checks.Checked(replyTopic, now); }
            replies.RemoveAt(0);
            replySince = now + seconds;
            bool probeNext = replies.Count > 0 && !MechJebRules.IsBeep(replies[0].ClipKey);
            replyAt = now + seconds + (probeNext ? U(ProbeThinksMin, ProbeThinksMax) : U(0.2f, 0.45f));
            // nobody else starts in between
            holdUntil = Math.Max(holdUntil, clock + seconds + (probeNext ? ProbeThinksMax + 0.2f : 0.6f));
        }

        /// <summary>The probe already did its check, so only Mission Control still says something, about that same check.</summary>
        void CloseCheck(string topic)
        {
            checkTopic = null;
            if (checkScene == null || checkScene.McLines == 0) return;
            bool ok;
            checkSaidIt = true;
            try { ok = EnqueueProbeScene(checkScene, ResponseDelay(host.stress.stress)); }
            finally { checkSaidIt = false; }
            if (!ok) return;
            if (topic != "stage") comments.Said(topic, computerClock);
            Log.Info("MechJeb: Mission Control closes the check of " + topic + ", " + checkScene.Id);
        }

        bool checkSaidIt;   // EnqueueProbeScene leaves out all the beeps

        PhraseEntry ComputerLine(string topic, out PhraseScene sc)
        {
            sc = null;
            if (!PhraseClips.Loaded || host.evaMode || PhraseClips.mutedMods.Contains("MechJeb2")) return null;
            if (host.probeMode && (!host.settings.radioEnabled || !ProbeLink || ProbeAsleep)) return null;
            List<PhraseScene> list = PhraseClips.table.ProbeScenesFor(ProbeRules.AutopilotEvent, Core, CurrentPhase, false,
                x => x.Topic == topic && x.Lines.Count > 0 && MechJebRules.IsBeep(x.Lines[0].ClipKey));
            if (list.Count > 1) list.RemoveAll(x => x.Id == lastComputerBeep);
            if (list.Count == 0) return null;
            sc = list[rng.Next(list.Count)];
            lastComputerBeep = sc.Id;
            return PlayLines(sc).Find(e => MechJebRules.IsBeep(e.ClipKey));
        }

        /// <summary>Plays the beep with its subtitle and returns how long it takes. It is as loud as a
        /// probe, in the cabin of a ship with crew or over the link.</summary>
        float PlayComputer(PhraseEntry e)
        {
            bool aboard = !host.probeMode;
            string mood = string.IsNullOrEmpty(e.Beep) ? ProbeRules.HappyMood : e.Beep;
            string text = PhraseClips.Subtitle(e), who = host.ComputerName;
            AudioClip clip = host.settings.beepsEnabled ? VoiceClip(ComputerVoice, mood) : null;
            VoiceChannel b = host.computerCh;
            if (clip != null)
            {
                RadioProfile p = Profile;
                if (aboard) { b.SetBand(CabinBeepHighPass, CabinBeepLowPass); b.baseDistortion = 0f; }
                else { b.SetBand(p.HighPassHz, p.LowPassHz); b.baseDistortion = Math.Max(0.08f, 0.5f * p.Distortion) + 0.3f * host.StaticLevel * host.settings.weakSignalVolume; }
                b.Play(clip, aboard ? CabinBeepVolume : 0.7f, 1f, false, 0f);
                b.probeBeep = true;
                b.dropout = aboard ? 0f : host.Dropout;
            }
            float seconds = clip != null ? b.duration : 1f;
            // its own last subtitle makes room, so a busy moment does not push the talk off the screen
            if (host.settings.subtitles && host.subtitles != null && !string.IsNullOrEmpty(text)) host.subtitles.ShowInPlace(who, text, Math.Max(2.5f, seconds + 1f));
            Audit.Add(who + ": " + text);
            Log.Info("MechJeb beep " + e.ClipKey + ": " + text);
            return seconds;
        }

        ProbeVoiceSpec ComputerVoice
        {
            get { return host.ProbeIsComputer && host.probeVoice != null ? host.probeVoice : host.probeVoices.Get(MechJebRules.VoiceName) ?? computerVoice; }
        }

        /// <summary>Somebody may say something about what MechJeb just did, as soon as the air is free.</summary>
        public void ComputerComment(string topic, string job, float now)
        {
            comments.Job(job);
            checks.Job(job);
            if (topic != "stage" && !comments.Wants(topic, now)) return;
            commentTopic = topic; commentAt = now;
        }

        void ComputerCommentTick()
        {
            if (commentTopic == null) return;
            if (computerClock - commentAt > AutopilotComments.LateFor(commentTopic)) { Log.Info("MechJeb: nothing said about " + commentTopic + ", no free air"); commentTopic = null; return; }
            // first the beep, then what they think of it
            if (host.computerCh.Busy || sayings.Count > 0 || replies.Count > 0 || !host.CanStartAudio || radioSilent || runtimeChatPending || HasChatItems() || !AirFree) return;
            // whoever reads the numbers of the burn or the landing checks it already, but nobody else checks a stage
            if (CommentHeld) return;
            string topic = commentTopic;
            float since = commentAt;
            commentTopic = saidTopic = null;
            if (checkTopic == topic && computerClock - checkAt < AutopilotComments.Late + ProbeChecks.Late) { CloseCheck(topic); return; }
            if (topic == "stage" && (host.stress.stress >= Tu.burstBand || rng.NextDouble() >= StageJokeShare || !comments.Wants(topic, computerClock)))
            {
                string check = PlayMod("mechjeb." + AutopilotComments.StageCheck, new ModData());
                if (check != null) { saidTopic = topic; saidSince = since; saidCounts = false; }
                Log.Info("MechJeb stage check: " + (check ?? "nothing fits now"));
                return;
            }
            string result = null, about = topic;
            if (rng.NextDouble() < PraiseShare && comments.Wants(AutopilotComments.Praise, computerClock))
            {
                result = PlayMod("mechjeb." + AutopilotComments.Praise, new ModData());
                if (result != null) topic = AutopilotComments.Praise;
            }
            if (result == null) result = PlayMod("mechjeb." + topic, new ModData());
            if (result == null) return;
            comments.Said(topic, computerClock);
            saidTopic = about; saidSince = since; saidCounts = true;
            Log.Info("MechJeb comment on " + topic + ": " + result);
            NoteMod("mechjeb." + topic + ": " + result);
        }

        string saidTopic;      // the comment that is being made now, null when it can not come back anymore
        float saidSince;
        bool saidCounts;       // the check of a stage does not count for the maximum

        /// <summary>Whoever reads the numbers of a burn or a landing goes first, and so does the liftoff.</summary>
        bool CommentHeld
        {
            get { return commentTopic != "stage" && (!host.probeMode && (CriticalNow || Somber) || host.stress.stress >= Tu.burstBand || landing.Busy || burnRead.Hold || dockRead.Hold || entryRead.Hold); }
        }

        /// <summary>The crew is about to say something about MechJeb, so small talk waits for it.</summary>
        bool CommentWaits { get { return !host.probeMode && commentTopic != null && !CommentHeld; } }

        static bool AboutMechJeb(string ev) { return ev != null && ev.StartsWith("mechjeb.", StringComparison.Ordinal); }

        /// <summary>A chat about MechJeb was made but could not start. It does not count, and it gets its turn again when it is not
        /// too late.</summary>
        void CommentLost()
        {
            if (saidTopic == null) return;
            if (saidCounts) comments.Unsaid();
            if (commentTopic == null) { commentTopic = saidTopic; commentAt = saidSince; }
            saidTopic = null;
        }

        /// <summary>A probe and Mission Control about MechJeb (probe_autopilot, the topic is the event). The beep of MechJeb at the
        /// start of the scene already played.</summary>
        bool ProbeAutopilot(string topic)
        {
            if (!host.settings.radioEnabled || !ProbeLink || ProbeAsleep) return false;
            // MechJeb is the only core: there is no other probe to check it, so Mission Control answers
            if (host.ProbeIsComputer) topic = MechJebRules.AloneTopic;
            PhraseScene sc = PickProbe(ProbeRules.AutopilotEvent, x => x.Topic == topic && x.Lines.Exists(l => !MechJebRules.IsBeep(l.ClipKey))
                                       && (topic == MechJebRules.AloneTopic || ProbeRules.SceneFits(ProbeRules.ShapeOf(x), false, true)), topic);
            if (sc == null) return false;
            computerSaidIt = true;
            try { return EnqueueProbeScene(sc, topic == MechJebRules.AloneTopic ? ResponseDelay(host.stress.stress) : 0.3f); }
            finally { computerSaidIt = false; }
        }

        bool computerSaidIt;   // EnqueueProbeScene leaves out the beep of MechJeb
    }
}
