// What a helicopter that lost rotor blades can still do. Pure C#, no Unity or KSP, so the offline tests can drive it.
namespace Lonapse
{
    /// <summary>How much lift is left is not known, so half of the blades gone only counts as a dead rotor while the ship falls.</summary>
    public sealed class BladeWatch
    {
        public const double Falls = -8, Saved = -3;     // m/s, picked by feel
        public const double FallTime = 1;               // s
        public const float Settle = 1.5f;               // s, blades often break right after each other
        public const float Wait = 20f;                  // s, later it is old news
        public const int MostTalks = 2;                 // per ship. The radio amount does not change it

        double fallsFor;
        int toldLost, seenLost, talks;
        float seenAt;

        /// <summary>At least half of the blades are gone.</summary>
        public bool Half { get; private set; }
        /// <summary>And the rest does not hold the ship.</summary>
        public bool Dead { get; private set; }

        public void Reset() { Half = Dead = false; fallsFor = seenAt = 0; toldLost = seenLost = talks = 0; }

        public void Update(int left, int lost, bool inAir, double vs, double dt)
        {
            Half = lost > 0 && lost >= left;
            if (!Half || !inAir || vs > Saved) { Dead = false; fallsFor = 0; return; }
            fallsFor = vs < Falls ? fallsFor + dt : 0;
            Dead |= fallsFor >= FallTime;
        }

        /// <summary>There is a lost blade that nobody has said anything about yet.</summary>
        public bool TalkDue(int lost, float clock)
        {
            if (lost > seenLost) { seenLost = lost; seenAt = clock; }
            if (seenLost <= toldLost || clock - seenAt < Settle) return false;
            if (talks < MostTalks && clock - seenAt <= Wait) return true;
            toldLost = seenLost;
            return false;
        }

        public void Spoke() { toldLost = seenLost; talks++; }
    }
}
