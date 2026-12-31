// Tells when a rotor carries the ship. Pure C#, no Unity or KSP, so the offline tests can drive it.
namespace Lonapse
{
    /// <summary>What RotorWatch needs to know in one physics tick.</summary>
    public struct RotorInput
    {
        public bool turns;          // a rotor with its motor on goes round
        public bool down;           // on the ground or in the water
        public bool air;            // there is air around it
        public bool thrust;         // an engine gives thrust now
        public bool chute;          // a parachute is open
        public double felt;         // m/s2 that the crew feels, about the gravity in a hover and 0 in a free fall
        public double gravity, vs;
    }

    /// <summary>
    /// A helicopter has no engine that KSP counts as one, only a rotor with blades. What the blades can lift is not known, so
    /// the ship has to show it: something holds it up in the air while no engine and no parachute does. After that the rotor
    /// counts as a way to stop a fall for as long as it turns.
    /// </summary>
    public sealed class RotorWatch
    {
        public const double SlowestTurn = 50;   // rpm, picked by feel. A slow one is a crane or a radar dish
        public const double LearnTime = 0.5;    // s in the air
        public const double Holds = 0.5;        // of the gravity
        public const double SinkLimit = -3;     // m/s, a ship that comes down faster shows nothing
        public const double StopGrace = 1;      // s, the measured speed is not steady
        /// <summary>The lift at full collective, in times the gravity. A guess, a normal helicopter has some to spare.</summary>
        public const double Lift = 2;

        double heldFor, stoppedFor;

        /// <summary>The rotor carries the ship, or did a moment ago and still turns.</summary>
        public bool Lifts { get; private set; }

        public void Reset() { Lifts = false; heldFor = stoppedFor = 0; }

        public void Update(RotorInput i, double dt)
        {
            if (!(dt > 0)) return;
            stoppedFor = i.turns ? 0 : stoppedFor + dt;
            if (stoppedFor >= StopGrace) { Lifts = false; heldFor = 0; return; }
            if (!i.air) { Lifts = false; heldFor = 0; return; }
            bool held = i.turns && !i.down && !i.thrust && !i.chute && i.vs > SinkLimit && i.felt >= Holds * i.gravity;
            heldFor = held ? heldFor + dt : 0;
            if (heldFor >= LearnTime) Lifts = true;
        }
    }
}
