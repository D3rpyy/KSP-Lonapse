// The airfields with a tower and which of them a plane talks to. Pure C#, no Unity or KSP, so the offline tests can use
// it. AirFieldFinder fills the list. The limits are reasoned starting values, not tuned in the game.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Lonapse
{
    public sealed class AirField
    {
        public string Id;
        public string Name, Spanish;   // as in "Island Tower" and "Torre Isla", null when the voice cannot say it
        public bool Home;              // the space center, its tower is just "Tower"
        public double Lat, Lon;

        /// <summary>Playback pitch of the tower voice: it is one voice, a small step keeps two towers apart.</summary>
        public float Pitch
        {
            get
            {
                if (Home || Id == null) return 1f;
                int h = 0;
                foreach (char c in Id) h = (h * 31 + c) % 9973;
                float[] steps = { 0.93f, 0.96f, 1.04f, 1.07f };
                return steps[h % steps.Length];
            }
        }
    }

    public static class AirFields
    {
        public const double SameHome = 5000, SamePlace = 4000;   // m, closer together is one airfield
        public const double LowIn = 4500, LowOut = 5500;         // m, higher up a plane is only passing a small field
        public const double Closer = 3000;                       // m another tower must be closer before it takes over

        static readonly Regex Runway = new Regex(@"air ?field|air ?port|air ?strip|air ?base|aerodrome|runway", RegexOptions.IgnoreCase);
        static readonly Regex Tail = new Regex(@"\s+(international|intl|regional|municipal|air ?field|air ?port|air ?strip|air ?base|aerodrome|runway|launch ?site|tower|rwy|[0-9]{1,2}[LRC]?([/-][0-9]{1,2}[LRC]?)?)\.?$", RegexOptions.IgnoreCase);

        /// <summary>The name of a launch site says that planes land there.</summary>
        public static bool HasRunway(string name) { return name != null && Runway.IsMatch(name.Replace('_', ' ')); }

        /// <summary>The short name for on the radio: "Black Krags Airfield" gives "Black Krags".</summary>
        public static string ShortName(string name)
        {
            if (name == null) return null;
            string s = Regex.Replace(Regex.Replace(name.Replace('_', ' '), @"\([^)]*\)|\[[^\]]*\]", " "), @"\s+", " ").Trim(' ', '-');
            for (string t = Tail.Replace(s, ""); t != s && t.Length > 0; t = Tail.Replace(s, "")) s = t.Trim(' ', '-');
            return s.Length > 0 && s.Split(' ').Length <= 4 ? s : null;
        }

        /// <summary>Adds a field, unless there already is one at that place.</summary>
        public static bool Add(List<AirField> fields, AirField f, double radius)
        {
            if (double.IsNaN(f.Lat) || double.IsNaN(f.Lon) || (f.Lat == 0 && f.Lon == 0)) return false;
            foreach (AirField o in fields)
                if (o.Id == f.Id || PlaneRadio.GroundDistance(o.Lat, o.Lon, f.Lat, f.Lon, radius) < (o.Home ? SameHome : SamePlace)) return false;
            fields.Add(f);
            return true;
        }

        /// <summary>The airfield a plane deals with: the closest one, and for small fields only low down. The current one
        /// stays until another is clearly closer. Null when there is none.</summary>
        public static AirField Pick(List<AirField> fields, double lat, double lon, double height, bool onGround, double radius, AirField current)
        {
            AirField best = null;
            double bestDist = double.PositiveInfinity, now = double.PositiveInfinity;
            foreach (AirField f in fields)
            {
                bool same = current != null && f.Id == current.Id;
                if (!f.Home && !onGround && height > (same ? LowOut : LowIn)) continue;
                double d = PlaneRadio.GroundDistance(lat, lon, f.Lat, f.Lon, radius);
                if (same) now = d;
                if (d < bestDist) { bestDist = d; best = f; }
            }
            return !onGround && now < bestDist + Closer ? current : best;
        }

        public const double StripSize = 2500;   // m, a Kerbal Konstructs runway can be a strip of grass this far around its center

        /// <summary>The plane stands near an airfield but not on it. landedAt is KSP's name of the structure below, empty on
        /// open ground. terrain: the wheels are on the planet itself and not on something that was built.</summary>
        public static bool Outside(AirField f, string landedAt, bool terrain, double dist)
        {
            if (f == null || double.IsNaN(dist)) return false;
            if (landedAt != null && (landedAt.IndexOf("runway", StringComparison.OrdinalIgnoreCase) >= 0 || landedAt == f.Id)) return false;
            if (!terrain) return dist > PlaneRadio.FieldRange;   // another base
            return f.Id == null || !f.Id.StartsWith("kk:", StringComparison.Ordinal) || dist > StripSize;
        }

        static readonly Regex English = new Regex(@"\bTower\b"), Spanish = new Regex(@"\bTorre\b");

        public static bool NamesTower(string english, string spanish)
        {
            return english != null && spanish != null && English.IsMatch(english) && Spanish.IsMatch(spanish);
        }

        /// <summary>Puts the name of the airfield in the first call to its tower.</summary>
        public static string NameEnglish(string text, string name) { return English.Replace(text, m => name + " Tower", 1); }
        public static string NameSpanish(string text, string name) { return Spanish.Replace(text, m => "Torre " + name, 1); }

        /// <summary>The events that say which tower it is. Later on just "Tower" is enough.</summary>
        public static bool SaysName(string ev)
        {
            return ev == "tower_ready" || ev == "tower_checkin" || ev == "tower_approach" || ev == "tower_handoff" || ev == "control_handoff" || ev == "tower_transfer";
        }
    }
}
