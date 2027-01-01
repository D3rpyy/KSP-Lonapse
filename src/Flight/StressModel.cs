// Stress 0..1 from flight state. Pure C# (no Unity), so the offline tests can drive it.
using System;

namespace Lonapse
{
    public class StressModel
    {
        public const int Spin = 0, GForce = 1, Q = 2, Ground = 3, Heat = 4, Plasma = 5, Fuel = 6, Impulse = 7, Rover = 8, Eva = 9, Count = 10;
        public static readonly string[] Names = { "spin", "gforce", "q", "ground", "heat", "plasma", "fuel", "impulse", "rover", "eva" };

        // loss of control: spin component at or above this for LossOfControlTime seconds is a real failure
        public const double HeliSpin = 1.5;   // 90 degrees per second feels like 130 in a plane, a guess
        public const float LossOfControlSpin = 0.9f, LossOfControlTime = 2f;

        public readonly float[] comp = new float[Count];     // raw component values 0..1
        public readonly float[] weight = new float[Count];   // weights from tuning
        private readonly float[] fastComp = new float[Count]; // impulse and ground only, for the fast attack

        public float raw;          // combined, unsmoothed
        public float stress;       // smoothed
        public float gF;           // low-passed g
        public float gStrain;      // smoothed
        public float plasma;       // smoothed plasma index p
        public float plasmaRaw;
        public double qv;          // q (kPa) * srfSpeed
        public float impulse;
        public float warmupLeft;
        private float evaSettleLeft;  // EVA: seconds after a ragdoll in which spin and G still count as nothing
        public float motionQuietLeft; // docking: spin, G and impulse ignored, new impulses dropped
        public float belowTimer;   // how long raw has been below stress
        public float steadyEase;   // plane: 0..1, how far the crew got used to steady fast flight
        public float lossOfControlTime; // seconds the spin component has been at or above LossOfControlSpin

        /// <summary>Something outside can really kill the crew, or did a moment ago. Only then a kerbal may panic. Pressure, plasma,
        /// staging and a low tank are part of a normal flight, and together they still are.</summary>
        public bool realDanger;
        private float dangerLeft;
        public const float DangerHold = 3f;     // s the fear stays after the danger
        public const float HitHold = 6f;        // s a lost part or a hard dock counts
        public const float CrushingG = 0.5f, WildDrive = 0.7f, SuitDanger = 0.5f;   // components that count as danger

        // CommNet blackout thresholds (set by the addon from PhysicsGlobals, these are the Physics.cfg defaults)
        public double qvMin = 500, qvMax = 2500, tempForBlackout = 1100, densityForBlackout = 5e-5;

        public Tuning tu;

        public StressModel(Tuning tuning)
        {
            tu = tuning ?? new Tuning();
            ResetAll();
        }

        public void ResetAll()
        {
            for (int i = 0; i < Count; i++) comp[i] = 0f;
            raw = stress = gF = gStrain = plasma = plasmaRaw = impulse = belowTimer = motionQuietLeft = 0f;
            lossOfControlTime = fuelFear = 0f;
            evaSettleLeft = 0f;
            steadyEase = 0f;
            realDanger = false;
            dangerLeft = 0f;
            qv = 0;
            warmupLeft = tu.warmup;
        }

        /// <summary>After vessel change, go off rails or scene start: G readings are bogus for a while.</summary>
        public void StartWarmup()
        {
            warmupLeft = tu.warmup;
            gF = 0f;
        }

        /// <summary>Docking contact: ignore motion components for the given real seconds (extends, never shortens).</summary>
        public void QuietMotion(float seconds)
        {
            if (seconds > motionQuietLeft) motionQuietLeft = seconds;
        }

        /// <summary>Parts broke during the couple: stop ignoring motion right away.</summary>
        public void EndQuietMotion()
        {
            motionQuietLeft = 0f;
        }

        /// <param name="critical">true for part deaths: never dropped by the docking quiet window</param>
        public void AddImpulse(float x, bool critical = false)
        {
            if (x <= 0f || float.IsNaN(x)) return;
            if (motionQuietLeft > 0f && !critical) return; // gentle couple/dock jolts are not stress
            impulse = DcMath.Clamp01(impulse + x);
            if (critical) dangerLeft = Math.Max(dangerLeft, HitHold);
        }

        /// <summary>A danger has to get clearly smaller before it is over, like in DangerWatch.</summary>
        void WatchDanger(ref FlightSample s, float dt)
        {
            float k = realDanger ? DangerWatch.OffShare : 1f;
            bool now = comp[GForce] >= CrushingG * k || comp[Rover] >= WildDrive * k || comp[Eva] >= SuitDanger * k
                || weight[Spin] >= 0.5f * tu.wSpin && comp[Spin] >= DangerWatch.SpinOn * k   // a kerbal who tumbles on a jetpack is fine
                || DangerWatch.Worst(new DangerInput { ground = comp[Ground], heat = comp[Heat], engineOut = s.engineOut && !s.landed,
                                                       vs = s.vs, fuelFear = s.landed ? 0f : fuelFear }, realDanger) != null;
            dangerLeft = now ? Math.Max(dangerLeft, DangerHold) : Math.Max(0f, dangerLeft - dt);
            realDanger = dangerLeft > 0f;
        }

        /// <summary>Probabilistic OR: 1 - prod(1 - w_i * c_i).</summary>
        public static float Combine(float[] c, float[] w)
        {
            double prod = 1.0;
            for (int i = 0; i < c.Length && i < w.Length; i++)
            {
                double x = DcMath.Clamp01(w[i]) * DcMath.Clamp01(c[i]);
                prod *= 1.0 - x;
            }
            return DcMath.Clamp01((float)(1.0 - prod));
        }

        // During reentry, spin, G, pressure, heat and plasma often describe the same atmospheric pass.
        // Take the strongest of them so a controlled descent does not panic just because they overlap.
        public static float CombineReentry(float[] c, float[] w)
        {
            float atmospheric = 0f;
            double other = 1.0;
            for (int i = 0; i < c.Length && i < w.Length; i++)
            {
                float x = DcMath.Clamp01(w[i]) * DcMath.Clamp01(c[i]);
                if (i == Spin || i == GForce || i == Q || i == Heat || i == Plasma)
                    atmospheric = Math.Max(atmospheric, x);
                else
                    other *= 1.0 - x;
            }
            return DcMath.Clamp01((float)(1.0 - (1.0 - atmospheric) * other));
        }

        /// <summary>Rotation that counts for a plane. A roll around the nose is normal flying, so it counts for
        /// rollFactor only. Pitch and yaw, a flat spin or a tumble, count in full.</summary>
        public static double PlaneSpin(double omega, double rollRate, float rollFactor)
        {
            double roll = Math.Min(Math.Abs(rollRate), omega);
            double rest = omega * omega - roll * roll;
            double part = roll * rollFactor;
            return Math.Sqrt(Math.Max(0.0, rest) + part * part);
        }

        public static float GroundComponent(bool landed, double vs, double h, Tuning tu)
        {
            if (landed || vs >= 0 || h >= tu.groundMaxH) return 0f;
            double tti = h / Math.Max(-vs, 0.1);
            return DcMath.Ramp(-vs, tu.groundVsLo, tu.groundVsHi) * (float)Math.Sqrt(DcMath.Ramp(tu.groundTti - tti, 0, tu.groundTtiSpan));
        }

        /// <summary>0 when the engines stop the fall with room to spare, 1 when they can not anymore. Without a working engine or
        /// without the fuel for it the ground stays as scary as it is.</summary>
        public static float StopDanger(double vs, double h, double accel, double gravity, double deltaV)
        {
            double sink = -vs, brake = accel - gravity;
            if (double.IsNaN(brake) || !(gravity > 0) || brake <= 0.2) return 1f;
            if (sink <= 0) return 0f;
            if (!double.IsNaN(deltaV) && deltaV < 1.1 * sink * accel / brake) return 1f;
            double need = sink * sink / (2 * brake) + sink;   // and a second to react
            return DcMath.Ramp(need / Math.Max(h, 1), 0.5, 0.95);
        }

        /// <summary>No fuel left in any stage and falling, 0 to 1 (FuelWatch). The crew is at least this scared. Set by the
        /// director.</summary>
        public float fuelFear;

        /// <summary>What full thrust can do for this ship, m/s2, and the speed its fuel can take away, m/s. NaN when unknown.</summary>
        public double stopAccel = double.NaN, stopSpeed = double.NaN;

        /// <summary>Danger from the ground for a plane. A rocket that falls at the ground hits it, a plane can pull up. So
        /// what counts is how much of the height it needs for that, by the same rule as the pull up warning.</summary>
        public static float PlaneGround(double vs, double h, double gravity)
        {
            if (vs >= 0) return 0f;
            double need = PlaneWarnings.PullUpHeight(-vs, gravity > 0 ? gravity : 9.81);
            return DcMath.Ramp(-vs, 10, 35) * DcMath.Ramp(need / Math.Max(h, 1), 0.6, 1.4);
        }

        /// <summary>
        /// Rover stress: the largest of three ramps. Rough ground at speed, air time, and tilt.
        /// Speed and roughness must both be high for the terrain term, so a flat road at low speed gives 0.
        /// </summary>
        public static float RoverComponent(float speed, float roughness, float airTime, float tiltDeg, Tuning tu)
        {
            float terrain = DcMath.Ramp(speed, tu.roverSpeedLo, tu.roverSpeedHi) * DcMath.Ramp(roughness, tu.roverRoughLo, tu.roverRoughHi);
            float air = DcMath.Ramp(airTime, tu.roverAirTimeLo, tu.roverAirTimeHi);
            float tilt = DcMath.Ramp(tiltDeg, tu.roverTiltLo, tu.roverTiltHi);
            return DcMath.Clamp01(Math.Max(terrain, Math.Max(air, tilt)));
        }

        /// <summary>
        /// Docking impulse: 0 at or below soft, impulseMax at or above hard, linear in between.
        /// The caller adds it as a critical impulse, so the docking quiet window does not hide it.
        /// </summary>
        public static float DockImpulse(float relSpeed, float soft, float hard, float impulseMax)
        {
            if (hard < soft) { float t = soft; soft = hard; hard = t; }
            return Math.Max(0f, impulseMax) * DcMath.Ramp(relSpeed, soft, hard);
        }

        /// <summary>
        /// EVA stress: 0..1, for real EVA dangers only. Normal jetpack spin is handled by the spin weight.
        /// (a) jetpack propellant below lowProp while thrusting. (b) EC below lowEC and no crewed vessel within farDist.
        /// crewDist is in metres. Pass +infinity when no other crewed vessel exists.
        /// </summary>
        public static float EvaComponent(double propFrac, bool thrusting, double ecFrac, double crewDist,
                                         float lowProp, float lowEC, float farDist)
        {
            float prop = thrusting ? DcMath.Ramp(lowProp - propFrac, 0, lowProp) : 0f;
            float ec = (ecFrac < lowEC && crewDist > farDist) ? DcMath.Ramp(lowEC - ecFrac, 0, lowEC) : 0f;
            return DcMath.Clamp01(Math.Max(prop, ec));
        }

        /// <summary>
        /// True when the flight has a real failure: overheating, loss of control, or an engine flameout.
        /// Only a real failure lifts the launch cap.
        /// </summary>
        public static bool RealFailure(bool tooHot, bool engineOut, float lossOfControlTime)
        {
            return tooHot || engineOut || lossOfControlTime >= LossOfControlTime;
        }

        public void Tick(ref FlightSample s, float dt)
        {
            if (dt <= 0f || float.IsNaN(dt)) return;
            if (dt > 0.5f) dt = 0.5f;

            // EVA: jetpack turns and the bumps and tumbles of walking or ragdolling are not hazards.
            // Spin and G are scaled by evaSpinWeight on EVA. They are ignored while the kerbal is ragdolled,
            // standing or lying on the ground, and for evaSettleTime after a ragdoll (getting up, rolling).
            // Falling toward the ground stays a hazard through the Ground component.
            if (s.eva && s.evaRagdoll) evaSettleLeft = tu.evaSettleTime;
            else if (evaSettleLeft > 0f) evaSettleLeft -= dt;
            bool evaStill = s.eva && (s.evaRagdoll || s.landed || evaSettleLeft > 0f);
            float evaMotion = s.eva ? (evaStill ? 0f : tu.evaSpinWeight) : 1f;
            weight[Spin] = s.eva ? tu.wSpin * evaMotion : tu.wSpin; weight[GForce] = tu.wG * evaMotion; weight[Q] = tu.wQ; weight[Ground] = tu.wGround;
            weight[Heat] = tu.wHeat; weight[Plasma] = tu.wPlasma; weight[Fuel] = tu.wFuel; weight[Impulse] = tu.wImpulse;
            weight[Rover] = tu.wRover; weight[Eva] = tu.wEva;

            if (warmupLeft > 0f) warmupLeft -= dt;
            // On rails or right after load / unpack / vessel switch the physics state jitters (bogus G spikes,
            // wobbling landed or docked vessels, parts settling). Spin, G and impulse are ignored until it settles.
            if (motionQuietLeft > 0f) motionQuietLeft -= dt;
            bool suppressG = s.packed || warmupLeft > 0f || motionQuietLeft > 0f;

            // G low-pass
            if (suppressG) gF = 0f;
            else gF += ((float)s.g - gF) * DcMath.ExpAlpha(dt, tu.gTau);
            gF = DcMath.Finite(gF);

            bool planeAir = s.plane && !s.eva && !s.landed && s.atmDensity > 0;
            // a helicopter does not roll for fun, and it is out of control at a lower speed
            double omega = planeAir && s.heli ? s.omega * HeliSpin : planeAir ? PlaneSpin(s.omega, s.rollRate, tu.planeRollFactor) : s.omega;
            comp[Spin] = suppressG || s.spinCalm ? 0f : DcMath.Smooth(omega, tu.spinLo, tu.spinHi);
            comp[GForce] = suppressG ? 0f : planeAir ? DcMath.Ramp(gF, tu.planeGLo, tu.planeGHi) : DcMath.Ramp(gF, tu.gLo, tu.gHi);
            comp[Q] = DcMath.Ramp(s.qKPa, tu.qLo, tu.qHi);
            comp[Ground] = planeAir ? PlaneGround(s.vs, s.h, s.gravity) : GroundComponent(s.landed, s.vs, s.h, tu) * (s.eva ? 1f : StopDanger(s.vs, s.h, stopAccel, s.gravity, stopSpeed));
            comp[Heat] = s.heatRead ? s.heatFear : DcMath.Ramp(s.heatRatio, tu.heatLo, tu.heatHi);
            // On EVA the jetpack propellant is handled by the Eva component, so Fuel stays 0 there (no double count).
            comp[Fuel] = (!s.eva && s.throttle > tu.fuelThrottle && !s.landed) ? DcMath.Ramp(tu.fuelLow - s.fuelFrac, 0, tu.fuelLow) : 0f;
            if (fuelFear > 0f && !s.eva && !s.landed) { comp[Fuel] = 1f; weight[Fuel] = Math.Max(weight[Fuel], DcMath.Clamp01(fuelFear)); }
            // in flight the air time, the tilt of a turn and the shaking say nothing about how it drives
            comp[Rover] = (s.rover && !s.roverFlies && !s.roverCalm && !suppressG) ? RoverComponent((float)s.srfSpeed, s.roverRough, s.roverAirTime, s.roverTilt, tu) : 0f;
            comp[Eva] = (s.eva && !s.packed)
                ? EvaComponent(s.evaPropFrac, s.evaThrusting, s.evaEcFrac, s.crewDist, tu.evaLowProp, tu.evaLowEC, tu.evaFarDist)
                : 0f;
            lossOfControlTime = comp[Spin] >= LossOfControlSpin ? lossOfControlTime + dt : 0f;

            // plasma index, mirrors CommNet's blackout model
            qv = DcMath.Finite(s.qKPa * s.srfSpeed);
            float p = (s.shockTemp >= tempForBlackout && s.atmDensity >= densityForBlackout) ? DcMath.Ramp(qv, qvMin, qvMax) : 0f;
            if (s.inPlasmaStock) p = 1f;
            plasmaRaw = p;
            plasma += (p - plasma) * DcMath.ExpAlpha(dt, tu.plasmaTau);
            comp[Plasma] = DcMath.Clamp01(plasma);

            impulse *= (float)Math.Exp(-dt / Math.Max(tu.impulseTau, 0.01f));
            // the docking quiet window hides spin/G but not impulses that got through (part deaths)
            bool suppressImpulse = s.packed || warmupLeft > 0f;
            // on EVA nothing hits the kerbal: hops and bumps are no impulse
            comp[Impulse] = (suppressImpulse || s.eva) ? 0f : impulse;

            // A plane stays at high pressure for minutes where a rocket passes through it, also in turns low over the
            // ground, so the pressure counts for little. The crew gets used to the glow while it flies steadily. Heat,
            // spin and the ground keep their full weight.
            bool entry = s.classifiedPhase == FlightPhase.Reentry;
            bool steady = planeAir && !entry && !suppressG && comp[Spin] < 0.05f && gF < tu.gLo;
            if (!planeAir) steadyEase = 0f;
            else steadyEase += ((steady ? 1f : 0f) - steadyEase) * DcMath.ExpAlpha(dt, steady ? tu.planeSteadyTau : 3f);
            float ease = DcMath.Lerp(1f, tu.planeSteadyFactor, steadyEase);
            if (planeAir && !entry) weight[Q] *= tu.planeSteadyFactor;
            weight[Plasma] *= ease;

            // pressure, heat, plasma, G and spin of a plane are one fast flight too, like in a reentry
            raw = entry || planeAir ? CombineReentry(comp, weight) : Combine(comp, weight);
            // sudden events only: impulses and an imminent ground impact
            for (int i = 0; i < fastComp.Length; i++) fastComp[i] = (i == Impulse || i == Ground) ? comp[i] : 0f;
            float rawFast = Combine(fastComp, weight);

            WatchDanger(ref s, dt);

            // slow attack for lasting stress, fast attack for sudden events, peak hold, slow decay
            if (raw > stress)
            {
                belowTimer = 0f;
                stress += (raw - stress) * DcMath.ExpAlpha(dt, tu.attackTau);
                if (rawFast > stress) stress += (rawFast - stress) * DcMath.ExpAlpha(dt, tu.fastAttackTau);
            }
            else
            {
                belowTimer += dt;
                if (belowTimer >= tu.holdTime)
                    stress += (raw - stress) * DcMath.ExpAlpha(dt, tu.decayTau);
            }
            stress = DcMath.Clamp01(stress);

            float gsTarget = suppressG ? 0f : DcMath.Ramp(gF, tu.gStrainLo, tu.gStrainHi);
            float gsTau = gsTarget > gStrain ? tu.gStrainAttack : tu.gStrainDecay;
            gStrain = DcMath.Clamp01(gStrain + (gsTarget - gStrain) * DcMath.ExpAlpha(dt, gsTau));
        }
    }
}
