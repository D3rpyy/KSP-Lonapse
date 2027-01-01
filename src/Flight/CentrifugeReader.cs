// Reads what in the ship turns and how much gravity that gives the crew.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Lonapse
{
    /// <summary>
    /// The list of parts does not matter: a cabin that turns makes gravity, whatever turns it. Only a ready-made centrifuge turns
    /// nothing but its model, so that one is read by name (Station Parts Expansion Redux).
    /// </summary>
    public sealed class CentrifugeReader
    {
        const float Step = 0.25f;           // s between two looks
        const float RingRate = 0.05f;       // rad/s that a cabin turns against the ship

        public readonly CentrifugeWatch watch = new CentrifugeWatch();
        public readonly Queue<SpinMoment> Moments = new Queue<SpinMoment>();

        Vessel vessel;
        const double TellAfter = 40;        // s of a spin with gravity that does not count

        float time;
        double doubt;       // s, -1 when the log has it
        bool hit;

        /// <summary>Somebody sits where the gravity is. In the hub the crew sees the ring turn but still floats.</summary>
        public bool Felt { get { return felt; } }
        bool felt = true;

        /// <summary>A part broke off or the ship hit something.</summary>
        public void Hit() { hit = true; }

        /// <summary>The ship turns as a whole to make gravity, so that is no spin to be scared of.</summary>
        public bool Calm { get { return watch.On && watch.Kind == SpinKind.Ship; } }

        /// <summary>Per physics tick.</summary>
        public void Tick(Vessel v, ref FlightSample s, float dt)
        {
            if (!ReferenceEquals(v, vessel)) { vessel = v; watch.Reset(); Moments.Clear(); time = 0; doubt = 0; hit = false; felt = true; }
            time += dt;
            if (time >= Step)
            {
                var i = new SpinInput { ready = s.valid && !s.packed && !s.eva && !s.landed && !(s.atmDensity > 0), hit = hit };
                hit = false;
                try { if (i.ready) Read(v, ref i); }
                catch (Exception e) { i.ready = false; Log.Exception("CentrifugeReader", e); }
                bool was = watch.On;
                SpinMoment m = watch.Update(i, time);
                Doubt(i, time);
                time = 0;
                if (m != SpinMoment.None) Moments.Enqueue(m);
                if (m != SpinMoment.None || watch.On != was)
                    Log.Info("Centrifuge: " + (watch.On ? "on" : "off") + ", " + watch.Kind + ", " + watch.G.ToString("0.00") + " g" + (watch.Hit ? ", after a hit" : "") + (felt ? "" : ", no crew in it")
                             + (m != SpinMoment.None ? ", " + m : ""));
            }
            s.spinCalm = Calm;
        }

        /// <summary>Tells the log once per spin why a spin with enough gravity is no centrifuge.</summary>
        void Doubt(SpinInput i, float dt)
        {
            if (!i.ready || watch.On || !(i.g >= CentrifugeWatch.LeastG)) { doubt = 0; return; }
            if (doubt < 0 || (doubt += dt) < TellAfter) return;
            doubt = -1;
            Log.Info("Centrifuge: not counted, " + i.kind + ", " + i.g.ToString("0.00") + " g, " + Math.Sqrt(i.x * i.x + i.y * i.y + i.z * i.z).ToString("0.00") + " rad/s, "
                     + (watch.Hit ? "it began with a hit" : i.g > CentrifugeWatch.MostG ? "too much gravity" : "not steady, now for " + watch.Held.ToString("0") + " s"));
        }

        void Read(Vessel v, ref SpinInput i)
        {
            Rigidbody control = FlightSampler.ControlBody(v);
            if (control == null) return;
            Vector3 ship = control.angularVelocity;
            bool crewed = v.GetCrewCount() > 0;
            Part core = v.GetReferenceTransformPart();
            if (core == null) core = v.rootPart;
            SpinInput crew = i, empty = i;
            foreach (Part p in v.parts)
            {
                // a probe has no cabin, so there its own core counts
                if (p == null || p.CrewCapacity == 0 && p.protoModuleCrew.Count == 0 && (crewed || !ReferenceEquals(p, core))) continue;
                if (!crewed || p.protoModuleCrew.Count > 0) Cabin(v, p, control, ship, ref crew);
                else Cabin(v, p, control, ship, ref empty);
            }
            i = CentrifugeWatch.Pick(crew, empty, ref felt);
        }

        static void Cabin(Vessel v, Part p, Rigidbody control, Vector3 ship, ref SpinInput i)
        {
            Rigidbody rb = p.Rigidbody;
            if (rb != null)
            {
                Vector3 at = p.partTransform.position, turn = rb.angularVelocity, own = turn - ship;
                bool ring = own.magnitude > RingRate;
                // the speed of the cabin against what stands still: the ship next to a ring, or the middle of a ship that turns as a whole
                Vector3 speed = rb.GetPointVelocity(at) - (ring ? control.GetPointVelocity(at) : (Vector3)v.rb_velocity);
                Take(ref i, ring ? SpinKind.Ring : SpinKind.Ship, Vector3.Cross(turn, speed).magnitude / 9.80665, ring ? control.transform.InverseTransformDirection(own) : ship,
                     ring ? Vector3.zero : Vector3.ProjectOnPlane(ship, at - (Vector3)v.CoMD));
            }
            foreach (PartModule m in p.Modules)
            {
                if (m == null || m.GetType().Name != "ModuleDeployableCentrifuge") continue;
                double rate = Math.Abs(Number(m, "CurrentSpinRate")) * Math.PI / 180;
                Take(ref i, SpinKind.Part, rate * rate * Number(m, "Radius") / 9.80665, new Vector3((float)rate, 0, 0), Vector3.zero);
            }
        }

        /// <summary>The cabin with the most gravity counts.</summary>
        static void Take(ref SpinInput i, SpinKind kind, double g, Vector3 spin, Vector3 noRoll)
        {
            if (!(g > i.g)) return;
            i.kind = kind; i.g = g;
            i.x = spin.x; i.y = spin.y; i.z = spin.z;
            i.ax = noRoll.x; i.ay = noRoll.y; i.az = noRoll.z;
        }

        static double Number(PartModule m, string field)
        {
            FieldInfo f = m.GetType().GetField(field);
            object o = f != null ? f.GetValue(m) : null;
            return o is float ? DcMath.Finite((double)(float)o) : 0;
        }
    }
}
