// When a kerbal outside talks about work on the ship. Pure code.
namespace Lonapse
{
    /// <summary>Somebody who just came out of the hatch does no maintenance yet. That takes a while beside the ship, and
    /// after one talk about it there are other things to say first. All the limits are guesses.</summary>
    public sealed class HullWatch
    {
        public const double Outside = 15;   // s since the hatch
        public const float Beside = 15f;    // s next to the ship
        public const float Away = 6f;       // s, a few steps back is still beside it
        public const float Gap = 180f;      // s between two talks

        float beside, away, saidAt = -1000f;

        /// <summary>Another kerbal. The time since the last talk stays, going in and out again does not skip it.</summary>
        public void Reset() { beside = away = 0f; }

        public void Update(bool near, float dt)
        {
            if (near) { beside += dt; away = 0f; }
            else if ((away += dt) >= Away) beside = 0f;
        }

        /// <summary>own: the kerbal of Update. Of the others only the time outside is known.</summary>
        public bool Ready(bool own, double outside, float clock)
        {
            return outside >= Outside && (!own || beside >= Beside) && clock - saidAt >= Gap;
        }

        public void Said(float clock) { saidAt = clock; }
    }
}
