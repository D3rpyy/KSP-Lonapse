// How often the talk on EVA is about the suit. Pure code.
namespace Lonapse
{
    /// <summary>The suit is an easy subject outside, so without a limit it is half of the talk. Counted in talks and not in seconds,
    /// so it is the same share at every radio amount.</summary>
    public sealed class SuitTalk
    {
        public const int Others = 3;   // talks about something else in between

        int since = Others;

        public bool Ready { get { return since >= Others; } }
        public void Note(bool suit) { since = suit ? 0 : since + 1; }
    }
}
