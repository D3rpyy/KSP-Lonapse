// Tells when something pushes a plane. Pure C#, no Unity or KSP, so the offline tests can drive it.
namespace Lonapse
{
    /// <summary>
    /// A plane can fly on something that is no engine for KSP, such as a Breaking Ground propeller or the engine of a mod. Its name
    /// does not matter: a glider always loses height or speed, so a plane that keeps both is pushed.
    /// </summary>
    public sealed class PushWatch
    {
        public const double Window = 2;         // s between two looks, shorter is too noisy
        public const double GlideLoss = 0.02;   // of the weight. A glide ratio of 50, better than any plane in KSP
        public const double LowestSpeed = 20, LowestLoad = 0.5, LowestQ = 0.5;   // m/s, of the gravity, kPa

        double time, startEnergy, path;
        bool open;

        /// <summary>Something pushed it in the last look.</summary>
        public bool Pushes { get; private set; }

        public void Reset() { Pushes = open = false; }

        /// <param name="flies">a plane in the air, without a parachute</param>
        /// <param name="load">what the crew feels, in times the gravity. Without lift there is hardly any drag to see</param>
        public void Update(bool flies, double alt, double speed, double gravity, double qKPa, double load, double dt)
        {
            if (!(dt > 0)) return;
            if (!flies || !(speed >= LowestSpeed) || !(load >= LowestLoad) || !(qKPa >= LowestQ) || !(gravity > 0)) { Reset(); return; }
            // height and speed together, as meters of height
            double energy = alt + speed * speed / (2 * gravity);
            if (!open) { open = true; time = path = 0; startEnergy = energy; return; }
            time += dt;
            path += speed * dt;
            if (time < Window) return;
            Pushes = energy - startEnergy > -GlideLoss * path;
            time = path = 0;
            startEnergy = energy;
        }
    }
}
