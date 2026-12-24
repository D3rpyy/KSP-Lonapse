// Which lines fit when only one kerbal is there. "We carry on" sounds odd from somebody who floats alone in space.
// Only the English counts, that is what the player reads and hears. The Spanish is played backwards.
// Pure text rules, so the offline tests can check them against the tables.
using System.Text.RegularExpressions;

namespace Lonapse
{
    public static class LoneWords
    {
        const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        static readonly Regex We = new Regex(@"\b(we|us|our|ours|ourselves|they|them|their|theirs|themselves|everyone|everybody|both of us|each other|one another)\b", Opt);
        static readonly Regex You = new Regex(@"\b(you two|you three|you both|both of you|all of you|you guys|guys|yourselves|each other|one another|your crew|crewmates?)\b", Opt);

        /// <summary>The scene is written for one kerbal, so "we" is the ship or Mission Control there.</summary>
        public static bool ForOne(string scene, string trigger, string when)
        {
            return ReadWords.ForOne(scene) || (trigger ?? "").EndsWith("_alone", System.StringComparison.Ordinal) || (" " + when + " ").Contains(" crew=1 ");
        }

        /// <summary>No word of this line is about or for more than one kerbal. role is crew, partner or mc.</summary>
        public static bool Fits(string role, string english)
        {
            if (role == "mc") return !You.IsMatch(english ?? "");
            return role != "crew" && role != "partner" || !We.IsMatch(english ?? "");
        }
    }

    /// <summary>Most small talk was written for a spaceship. In a rover "this ship flies itself" makes no sense, and nobody in
    /// an open command seat can look out of a window. Only the English counts here too.</summary>
    public static class RoverWords
    {
        const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        static readonly Regex Ship = new Regex(@"(?<!\{)\b(ships?|spaceships?|spacecraft|starship|rockets?|capsule|vessel|craft|pod|fly|flies|flew|flying|flown|flight|autopilot|orbit\w*|engines?|thrust\w*|throttle"
            + @"|staging|stages?|boosters?|altitude|up here|down there|float\w*|weightless\w*|hull|parachutes?|chutes?|docking|undock\w*|liftoff|hover\w*)\b", Opt);
        static readonly Regex Cabin = new Regex(@"(?<!\{)\b(cabin|windows?|hatch|airlock|bunks?|galley|ceiling|doors?|indoors|in here|fridge|toilet|bathroom|kitchen|coffee machine|curtains?|air vents?|drawers?)\b", Opt);

        /// <summary>Talk that can be left out. A call about the flight itself always stays.</summary>
        public static bool SmallTalk(string trigger)
        {
            switch (trigger)
            {
                case "chat": case "reply": case "report": case "warp": case "sunrise": case "eva": case "science_talk":
                case "flight.chatter": case "flight.relief": case "flight.scare_over": case "flight.touchdown":
                case "flight.land_party": case "flight.land_body": return true;
            }
            return false;
        }

        public static bool FitsRover(string english) { return !Ship.IsMatch(english ?? ""); }
        public static bool FitsOpenSeat(string english) { return !Cabin.IsMatch(english ?? ""); }
    }
}
