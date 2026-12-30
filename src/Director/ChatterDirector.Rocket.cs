// The crew of a rocket at the launch: a checklist among themselves, the go or no go round with Mission Control and the
// calls on the way up. LaunchCalls decides when. With one kerbal aboard Mission Control and the pilot make the calls.
// Also the critical phases of any flight, where nobody makes small talk.
using System;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float PadTalkMaxWait = 40f;    // s a step on the pad waits for free air
        readonly LaunchCalls launchCalls = new LaunchCalls();
        int padStep;             // 0 nothing to do, 1 the checklist, 2 the round with Mission Control
        float padStepAt;
        bool padTalk;            // a checklist or a round may still be playing
        LaunchCall waitingLaunch;
        float waitingLaunchAt;
        bool wasCritical;

        static bool IsRocket(Vessel v)
        {
            try
            {
                return v.ReferenceTransform != null && Vector3.Dot(v.ReferenceTransform.up, (Vector3)v.upAxis) > 0.7f
                       && v.FindPartModulesImplementing<ModuleEngines>().Count > 0;
            }
            catch (Exception) { return false; }
        }

        void RocketChecklistSoon(Vessel v)
        {
            if (!host.settings.launchCalls || !IsRocket(v)) return;
            padStep = 1;
            padStepAt = clock + U(1f, 2.5f);
        }

        void ResetRocket()
        {
            launchCalls.Reset();
            padStep = 0;
            padTalk = false;
            waitingLaunch = LaunchCall.None;
        }

        /// <summary>The rocket left in the middle of the checklist. The line on the air ends, the rest is too late.</summary>
        void StopPadTalk()
        {
            padStep = 0;
            listAgainAt = -1f;
            if (!padTalk) return;
            padTalk = false;
            if (TakeoffAirFree) return;
            if (HasChatItems()) DropChat("liftoff");
            if (HasRadioItems() && !AlarmOnAir) PreemptChatter();
        }

        /// <summary>From LaunchTick, once per frame.</summary>
        void RocketTick(bool onPad, float dt)
        {
            FlightSample s = host.sample;
            if (!s.valid || !host.settings.launchCalls || AftermathOn) { padStep = 0; if (!s.plane) listAgainAt = -1f; waitingLaunch = LaunchCall.None; return; }
            if (onPad && s.plane) { launchCalls.Reset(); return; }
            LaunchCall call = launchCalls.Update(new LaunchInput
            {
                onPad = onPad, height = s.h, alt = s.alt, atmDepth = s.atmDepth, vs = s.vs, mach = s.mach, q = s.qKPa,
            }, dt);
            if (onPad) { PadTick(); return; }
            if (call != LaunchCall.None) { waitingLaunch = call; waitingLaunchAt = clock; }
            if (waitingLaunch == LaunchCall.None) return;
            if (clock - waitingLaunchAt > LaunchCalls.MaxWait(waitingLaunch))
            {
                Log.Info("Launch call " + waitingLaunch + " dropped: no free air");
                waitingLaunch = LaunchCall.None;
                return;
            }
            holdoff = Math.Max(holdoff, 0.5f);
            if (!TakeoffAirFree || CommentWaits || runtimeChatPending) return;
            string ev = LaunchCalls.Event(waitingLaunch);
            waitingLaunch = LaunchCall.None;
            // forced: a launch is tense, and that would end a normal chat
            if (!CrewScene(ev, true) && LaunchAirFree) PlayLaunchScene(ev, 0f);
        }

        void PadTick()
        {
            if (padStep == 0)
            {
                if (padTalk && TakeoffAirFree) padTalk = false;
                if (host.countdown == null || !host.countdown.Running) ListAgainTick("rocket_ready");
                else if (listAgainAt >= 0f) listAgainAt = Math.Max(listAgainAt, clock + 5f);
                return;
            }
            holdoff = Math.Max(holdoff, 0.5f);
            if (host.countdown != null && host.countdown.Running) { padStepAt = clock + 2f; return; }
            if (!TakeoffAirFree) { padStepAt = Math.Max(padStepAt, clock + 1f); return; }
            if (clock < padStepAt) return;
            if (padStep == 1)
            {
                padStep = 2;
                padStepAt = clock + 1.5f;
                ReadList("rocket_ready", false);
                return;
            }
            if (!LaunchAirFree) { if (clock - padStepAt > PadTalkMaxWait) padStep = 0; return; }
            padStep = 0;
            padTalk = true;
            PlayLaunchScene("rocket_poll", 0f);
            ListAgainSoon(true);
        }

        /// <summary>The takeoff, the last part of a landing, a maneuver burn and the first seconds of a launch. The crew has work to do, so
        /// only calls about the flight are made.</summary>
        bool CriticalNow
        {
            get
            {
                FlightSample s = host.sample;
                if (ReadoutHold || burnNear) return true;
                if (host.probeMode || !s.valid || s.eva) return false;
                if (s.plane) return planeRadio.Critical || takeoffCalls.Rolling;
                return launchCalls.Leaving || (!s.landed && s.vs < -3 && s.h < 2000 && s.h < -s.vs * 15);
            }
        }

        /// <summary>Every frame. No new small talk in a critical phase, and a chat that runs into one stops after its
        /// line.</summary>
        void CriticalTick()
        {
            bool now = CriticalNow;
            if (now) holdoff = Math.Max(holdoff, 0.5f);
            if (now && !wasCritical && HasChatItems())
            {
                bool action = ScienceInBurn;   // the player asked for that one
                for (int i = 0; i < count; i++) action |= IsActionEntry(queue[(head + i) % Capacity].entry);
                if (!action) { DropChat("critical phase"); Log.Info("Critical phase: the crew stops chatting"); }
            }
            wasCritical = now;
        }
    }
}
