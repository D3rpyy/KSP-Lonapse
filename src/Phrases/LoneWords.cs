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
}
