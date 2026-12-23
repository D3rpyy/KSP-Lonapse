// What the settings window needs from the addon that shows it. In a flight that is LonapseAddon, at the Space Center
// SpaceCenterTalk. Things that need a ship are not in here, the window asks the flight addon for those.
using System.Collections.Generic;

namespace Lonapse
{
    public interface ISettingsHost
    {
        Settings settings { get; }
        Subtitles subtitles { get; }
        /// <summary>Something changed that is not saved yet.</summary>
        bool settingsDirty { set; }
        string HotkeyText { get; }
        string CountdownKeyText { get; }
        void RefreshKeys();
        void SaveSettings();
        void ResetTuning();
        /// <summary>Mission Control says the line of a contract, for the test buttons.</summary>
        void TryContract(bool completed, double funds, double sci, double rep, IList<string> keys);
    }
}
