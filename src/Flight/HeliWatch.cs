// Tells a helicopter from a plane. Pure C#, no Unity or KSP, so the offline tests can drive it.
namespace Lonapse
{
    /// <summary>What HeliWatch needs to know in one physics tick.</summary>
    public struct HeliInput
    {
        public bool may;            // a type that can be one (not a Station or a Base), inside an atmosphere
        public bool onGround;
        public bool rotor;          // a rotor with blades points up
        public bool tilted;         // one that pointed up before does not now, and no other one does
        public bool turns;          // one that points up goes round
        public bool carried;        // and it holds the ship up
        public bool drives;         // it has wheels with a motor and a type that is no aircraft, so a rotor on it can be a small helicopter it carries
        public bool pushed;         // other engines could move the ship too: a rocket or a plane that only has a helicopter aboard
    }

    /// <summary>
    /// The vessel type says nothing: KSP calls a helicopter with a plane cockpit a Plane and the rest a Ship. A rotor that points up
    /// does, also before its motor is on, so the first call to the tower is right. A craft with other strong engines has to
    /// fly on its rotor first, and so has a rover. A rover that flew drives again when the rotor stands still. A tiltrotor is a helicopter until its rotors point forward.
    /// </summary>
    public sealed class HeliWatch
    {
        public const double CarryTime = 2, TiltTime = 2;    // s, picked by feel

        double carriedFor, tiltedFor;
        bool known;

        public bool Heli { get; private set; }

        public void Reset() { Heli = known = false; carriedFor = tiltedFor = 0; }

        public bool Update(HeliInput i, double dt)
        {
            if (!i.may) { Reset(); return false; }
            if (!(dt > 0)) return Heli;
            bool first = !known;
            known = true;
            carriedFor = i.rotor && i.turns && i.carried && !i.onGround ? carriedFor + dt : 0;
            tiltedFor = i.tilted ? tiltedFor + dt : 0;
            if (i.onGround) { if (i.rotor && !i.pushed && !i.drives) Heli = true; else if (i.tilted || (i.drives && !i.turns)) Heli = false; }
            else if (!Heli) Heli = carriedFor >= CarryTime || (first && i.rotor && i.turns && !i.pushed);
            // one that lost its rotor is no plane either, it can not glide
            else if (tiltedFor >= TiltTime) Heli = false;
            return Heli;
        }
    }
}
