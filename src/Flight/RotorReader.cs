// Finds rotors and propellers, stock and from mods, and tells what they do now.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using Expansions.Serenity;
using UnityEngine;

namespace Lonapse
{
    /// <summary>
    /// Most mods with a rotor or a propeller use the engine of KSP, and Lonapse knows what that can do. Two kinds are no engine
    /// for KSP: a Breaking Ground rotor with blades, and the engine of Firespitter, which Airplane Plus uses for its helicopters
    /// too. Firespitter is read by name, so Lonapse works without it.
    /// </summary>
    public sealed class RotorReader
    {
        const float SameWay = 0.7f;   // about 45 degrees

        /// <summary>An engine of Firespitter. Its thrust interface always says zero, so the fields are read.</summary>
        sealed class SpitterEngine
        {
            public PartModule module;
            public FieldInfo rpm, thrust;
            public Transform axis;      // the rotor pushes along it, up or down
            public bool axisForward, blades, air;

            public float Rpm { get { return Number(rpm); } }
            /// <summary>Blades have no thrust number that means anything, only the other engines do.</summary>
            public bool Pushes { get { return !blades && Number(thrust) > 0.01f; } }
            public Vector3 Axis { get { return axis == null ? module.part.transform.up : axisForward ? axis.forward : axis.up; } }

            float Number(FieldInfo f)
            {
                object o = module != null && f != null ? f.GetValue(module) : null;
                return o is float ? (float)o : 0f;
            }
        }

        readonly List<StockRotor> stock = new List<StockRotor>();
        readonly List<SpitterEngine> spitters = new List<SpitterEngine>();

        readonly List<ModuleEngines> engines = new List<ModuleEngines>();   // rotors of mods that use the engine of KSP
        static readonly Dictionary<string, bool> rotorNames = new Dictionary<string, bool>();
        static readonly Regex RotorWords = new Regex(@"rotor|heli(copter)?s?\b|copter", RegexOptions.IgnoreCase);

        public void Clear() { stock.Clear(); spitters.Clear(); engines.Clear(); }

        /// <summary>To KSP this is an engine like every other, so only its name tells a rotor from the lift engine of a jump jet.</summary>
        static bool IsRotor(Part p)
        {
            AvailablePart a = p.partInfo;
            if (a == null || a.name == null) return false;
            bool rotor;
            if (!rotorNames.TryGetValue(a.name, out rotor))
                rotorNames[a.name] = rotor = RotorWords.IsMatch(a.name + " " + a.title + " " + a.tags);
            return rotor;
        }

        /// <summary>A Breaking Ground rotor with what is attached to it. It is also used for cranes and turntables, but blades give lift.</summary>
        sealed class StockRotor
        {
            public ModuleRoboticServoRotor module;
            public Part part;
            public bool up;
            public readonly List<Part> blades = new List<Part>();
        }

        const int BladeDepth = 3;       // a hub or a plate may sit between the rotor and its blades
        readonly HashSet<Part> wasUp = new HashSet<Part>(), broken = new HashSet<Part>();

        /// <summary>Blades of the rotors that point up: still there, and broken off.</summary>
        public int BladesLeft { get; private set; }
        public int BladesLost { get; private set; }

        /// <summary>For another ship.</summary>
        public void Forget() { Clear(); wasUp.Clear(); broken.Clear(); BladesLeft = BladesLost = 0; }

        static void FindBlades(Part p, int depth, List<Part> into)
        {
            foreach (Part c in p.children)
            {
                if (c == null) continue;
                if (c.FindModuleImplementing<ModuleLiftingSurface>() != null) into.Add(c);
                else if (depth > 1) FindBlades(c, depth - 1, into);
            }
        }

        static bool Under(Part c, Part p)
        {
            for (; c != null; c = c.parent) if (ReferenceEquals(c, p)) return true;
            return false;
        }

        /// <summary>KSP says that this part broke off or was destroyed. True when it was a blade or a hub with blades, and not the whole rotor.
        /// Blades that fold or undock never come by here.</summary>
        public bool Broke(Part p)
        {
            if (p == null) return false;
            if (broken.Contains(p)) return true;
            bool blade = false;
            foreach (StockRotor r in stock)
            {
                if (!r.up) continue;
                bool whole = Under(r.part, p);
                int n = r.blades.RemoveAll(b => whole || Under(b, p));
                BladesLost += n;
                if (n > 0 && !whole) { blade = true; broken.Add(p); }
            }
            return blade;
        }

        /// <summary>How the rotors stand that could carry the ship. up: the way up as the ship sees it, so a helicopter that leans over is
        /// still one. mass times gravity is weight, in kN.</summary>
        public void Stand(Vector3 up, double weight, List<ModuleEngines> all, out bool rotor, out bool tilted, out bool turns, out bool pushed)
        {
            rotor = tilted = turns = false;
            BladesLeft = 0;
            foreach (StockRotor r in stock)
            {
                if (r.module == null || r.part == null) continue;
                r.up = Math.Abs(Vector3.Dot(r.part.transform.up, up)) >= SameWay;
                if (r.blades.Count == 0) continue;
                tilted |= Tilts(r.part, r.up);
                if (!r.up) continue;
                rotor = true;
                BladesLeft += r.blades.Count;
                turns |= On(r.module) && Math.Abs(r.module.normalizedOutput * r.module.rpmLimit) >= RotorWatch.SlowestTurn;
            }
            foreach (SpitterEngine e in spitters)
            {
                if (e.module == null) continue;
                if (!e.blades && !IsRotor(e.module.part)) continue;
                bool stands = Math.Abs(Vector3.Dot(e.Axis, up)) >= SameWay;
                tilted |= Tilts(e.module.part, stands);
                if (!stands) continue;
                rotor = true;
                turns |= e.Rpm >= RotorWatch.SlowestTurn;
            }
            foreach (ModuleEngines e in engines)
            {
                if (e == null || e.thrustTransforms == null || e.thrustTransforms.Count == 0 || e.thrustTransforms[0] == null) continue;
                bool stands = Vector3.Dot(e.thrustTransforms[0].forward, up) <= -SameWay;
                tilted |= Tilts(e.part, stands);
                if (!stands) continue;
                rotor = true;
                turns |= e.EngineIgnited && !e.flameout;
            }
            double other = 0;
            foreach (ModuleEngines e in all) if (e != null && !engines.Contains(e)) other += e.maxThrust;
            pushed = other > OtherEngines * weight;
            tilted &= !rotor;
        }

        /// <summary>It pointed up before and does not now. A tail rotor never did, so a helicopter that only has that one left is no plane.</summary>
        bool Tilts(Part p, bool up)
        {
            if (up) wasUp.Add(p);
            return !up && wasUp.Contains(p);
        }

        const double OtherEngines = 0.3;    // of the weight

        public void Add(Part p, PartModule m)
        {
            var rotor = m as ModuleRoboticServoRotor;
            if (rotor != null)
            {
                var r = new StockRotor { module = rotor, part = p, up = wasUp.Contains(p) };
                FindBlades(p, BladeDepth, r.blades);
                stock.Add(r);
                return;
            }
            var engine = m as ModuleEngines;
            if (engine != null && IsRotor(p)) engines.Add(engine);
            if (m == null || engine != null) return;
            Type t = m.GetType();
            bool blades = t.Name == "FSengineBladed";
            if (!blades && t.Name != "FSengine") return;
            // a tail rotor only steers, it can not carry a ship that lost its main rotor
            object tail = Value(m, "tailRotor");
            if (tail is bool && (bool)tail) return;
            string name = Value(m, blades ? "baseTransformName" : "thrustTransformName") as string, uses = Value(m, "resources") as string;
            spitters.Add(new SpitterEngine
            {
                module = m, blades = blades, axisForward = !blades, rpm = t.GetField("RPM"), thrust = t.GetField("thrustInfo"),
                axis = string.IsNullOrEmpty(name) ? null : p.FindModelTransform(name), air = uses != null && uses.Contains("IntakeAir"),
            });
        }

        static object Value(PartModule m, string field)
        {
            FieldInfo f = m.GetType().GetField(field);
            return f != null ? f.GetValue(m) : null;
        }

        static bool On(ModuleRoboticServoRotor r)
        {
            // KSP switches the motor off when the power or the fuel is gone
            return r != null && r.part != null && r.servoMotorIsEngaged && !r.servoIsLocked;
        }

        /// <summary>A rotor that KSP does not count as an engine goes round.</summary>
        public bool Turns
        {
            get
            {
                foreach (StockRotor r in stock)
                    if (On(r.module) && Math.Abs(r.module.normalizedOutput * r.module.rpmLimit) >= RotorWatch.SlowestTurn) return true;
                // also without fuel: the blades go on for a while and still carry
                foreach (SpitterEngine e in spitters) if (e.module != null && e.Rpm >= RotorWatch.SlowestTurn) return true;
                return false;
            }
        }

        /// <summary>Wings can hold up a propeller plane while its rotor turns, so the lift alone does not make a helicopter.
        /// Every stock rotor turns around the up axis of its part.</summary>
        public bool Upright(Vessel v)
        {
            Transform t = v.ReferenceTransform;
            if (t == null) return false;
            foreach (StockRotor r in stock) if (On(r.module) && Math.Abs(Vector3.Dot(r.part.transform.up, t.forward)) > SameWay) return true;
            foreach (SpitterEngine e in spitters) if (e.module != null && Math.Abs(Vector3.Dot(e.Axis, t.forward)) > SameWay) return true;
            return false;
        }

        /// <summary>A Firespitter engine gives thrust now. air: it is one that breathes air.</summary>
        public bool Pushes(out bool air)
        {
            bool push = air = false;
            foreach (SpitterEngine e in spitters) if (e.module != null && e.Pushes) { push = true; air |= e.air; }
            return push;
        }

        public bool BreathesAir { get { return spitters.Exists(e => e.air); } }

        /// <summary>The engines of KSP lift the ship by its back, as on a helicopter or a jump jet, and do not push the nose. Without
        /// thrust the engines that are on count, so a helicopter that comes down with the throttle closed is still one.</summary>
        public static bool EnginesLift(Vessel v, List<ModuleEngines> engines)
        {
            Transform t = v.ReferenceTransform;
            if (t == null) return false;
            double lift = 0, all = 0, idleLift = 0, idle = 0;
            foreach (ModuleEngines e in engines)
            {
                if (e == null || !e.EngineIgnited || e.thrustTransforms == null || e.thrustTransforms.Count == 0) continue;
                int down = 0;
                // the exhaust goes along forward, and the forward of a ship is its belly
                foreach (Transform n in e.thrustTransforms) if (n != null && Vector3.Dot(n.forward, t.forward) > SameWay) down++;
                double share = (double)down / e.thrustTransforms.Count;
                if (e.finalThrust > 0f) { all += e.finalThrust; lift += e.finalThrust * share; }
                idle += e.maxThrust;
                idleLift += e.maxThrust * share;
            }
            return all > 0 ? lift > 0.5 * all : idle > 0 && idleLift > 0.5 * idle;
        }
    }
}
