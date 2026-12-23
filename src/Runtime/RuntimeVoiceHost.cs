// Loads the Piper voices once, when a save opens (the Space Center), and keeps them for the whole game session.
// Loading a model takes all cores for a moment. At the flight start that cut the audio, at the Space Center nobody
// hears it. The flight addon uses RuntimeVoice.Shared and finds the voices running.
using System;
using UnityEngine;

namespace Lonapse
{
    [KSPAddon(KSPAddon.Startup.SpaceCentre, true)]
    public sealed class RuntimeVoiceHost : MonoBehaviour
    {
        /// <summary>Every voice a flight can need (RuntimeDelivery.Kinds), so a flight never loads a model: that takes
        /// all cores for a moment and the audio cuts out.</summary>
        public static readonly string[] SessionKinds = RuntimeDelivery.Kinds;

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            Log.SetMainThread();
        }

        private void Start()
        {
            try
            {
                // the language first, so the voices of the right language load
                try { RuntimeSpeech.English = RuntimeVoice.EnglishActive(LanguageSetting()); }
                catch (Exception e) { Log.Exception("RuntimeVoiceHost language", e); }
                string why = RuntimeVoice.Missing("mc");
                if (why != null) { Log.Info("Runtime voice: no voices loaded at the save start (" + why + ")"); return; }
                RuntimeVoice v = RuntimeVoice.Shared;
                foreach (string kind in SessionKinds) v.Warm(kind);
                Log.Info("Runtime voice: loading " + SessionKinds.Length + " Piper voices for this game session");
            }
            catch (Exception e) { Log.Exception("RuntimeVoiceHost.Start", e); }
        }

        /// <summary>The englishVoice setting, after the first sight of Lonapse - English Voices switched it on.</summary>
        bool LanguageSetting()
        {
            ProbeLinesetNodes.Load();   // before the settings, as in a flight
            Settings s = Settings.Load();
            if (s.loadFailed) return Settings.ReadFlag("englishVoice");
            if (NoticeEnglishPack(s)) Invoke("ShowEnglishNote", EnglishNoteDelay);
            return s.englishVoice;
        }

        /// <summary>Seconds after the Space Center loaded, as the welcome note: the scene comes first.</summary>
        const float EnglishNoteDelay = 3f;

        /// <summary>Switches English mode on the first time the pack is there (Settings.NoticeEnglishPack) and saves.
        /// The Space Center does it before the voices load, a flight addon too in case it starts first.</summary>
        internal static bool NoticeEnglishPack(Settings s)
        {
            if (!s.NoticeEnglishPack(RuntimeVoice.EnglishPackInstalled)) return false;
            s.Save();
            Log.Info("Lonapse - English Voices found for the first time: English mode switched on");
            return true;
        }

        private void ShowEnglishNote()
        {
            try
            {
                ScreenMessages.PostScreenMessage("Lonapse: English Voices found, your kerbals now speak English. "
                    + "Switch back to loñapsE under General in the Lonapse settings during a flight.", 12f);
            }
            catch (Exception e) { Log.Exception("RuntimeVoiceHost.ShowEnglishNote", e); }
        }

        private void Update()
        {
            long begin = FrameWatch.Begin();
            try { FrameTick(); }
            finally { FrameWatch.End(begin); }
        }

        private void FrameTick()
        {
            Log.Flush();
            try { RuntimeVoice.Shared.Tick(); }
            catch (Exception e) { Log.Exception("RuntimeVoiceHost.Tick", e); }
        }

        private void OnApplicationQuit()
        {
            try { RuntimeVoice.DisposeShared(); } catch (Exception) { }
        }
    }
}
