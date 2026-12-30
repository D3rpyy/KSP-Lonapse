// The Probes tab: what a probe talks about, and the voice of the probe that flies now.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public partial class SettingsWindow
    {
        private void DrawProbes(Settings s)
        {
            Tuning tu = s.tuning;
            Card("General");
            Switch(ref s.probeMode, "Probe mode", "A vessel without crew beeps, has moods and talks with Mission Control. Off: a probe stays silent.");
            Switch(ref s.probePetTalk, "Mission Control talks to the probe", "Mission Control calls the probe now and then on a calm flight.");
            Switch(ref s.probeHail, "The probe calls Mission Control");
            float h = Row("Time between its calls", tu.hailInterval, 60f, 600f, tu.hailInterval / 60f, "0.#' min'", "Average time between two calls from the probe to Mission Control.");
            tu.hailInterval = Mathf.Round(h / 10f) * 10f;
            // saved as how many times longer the radio is quiet, shown as how much they talk. Only a moved slider writes
            float amount = 1f / Mathf.Clamp(tu.probeRateFactor, 0.5f, 4f);
            float na = Row("Talk amount with crew", amount, 0.25f, 2f, Mathf.Round(amount * 100f), "0'%'", "How much is said on the radio with a probe, compared with a crew. 50% is half as much.");
            if (Math.Abs(na - amount) > 1e-4f) tu.probeRateFactor = 1f / (Mathf.Round(na * 20f) / 20f);
            EndCard();

            Card("The probe reacts to");
            Switch(ref s.probeCallouts, "Staging, chutes and throttle");
            Switch(ref s.probePlanTalk, "Maneuver nodes");
            Switch(ref s.probeStressTalk, "Stress", "Spinning, heat, high G and other scares.");
            Switch(ref s.probeMilestones, "Milestones", "Like the first orbit or a new planet.");
            Switch(ref s.probeRover, "Rover driving");
            Switch(ref s.probeTransmit, "Sending science");
            Switch(ref s.probeSayAgain, "A weak signal", "The probe asks \"say again?\" when the signal is weak.");
            EndCard();

            Card("Low power");
            Switch(ref s.probeSleep, "Gets sleepy on low power", "The probe gets drowsy when the batteries run low, and then falls asleep.");
            tu.probeDrowsyFrac = Mathf.Round(Row("Drowsy below", tu.probeDrowsyFrac, 0f, 0.5f, Mathf.Round(tu.probeDrowsyFrac * 100f), "0'%'", "Electric charge left, of full batteries.") * 100f) / 100f;
            tu.probeSleepFrac = Mathf.Round(Row("Asleep below", tu.probeSleepFrac, 0f, 0.2f, Mathf.Round(tu.probeSleepFrac * 100f), "0'%'", "Electric charge left, of full batteries. Never higher than Drowsy.") * 100f) / 100f;
            if (tu.probeSleepFrac > tu.probeDrowsyFrac) tu.probeSleepFrac = tu.probeDrowsyFrac;
            EndCard();

            Card("With crew aboard");
            Switch(ref s.probeCrewChats, "The probe talks with the crew", "On a crewed vessel with a probe core the probe beeps in the cabin and the crew answers. The intercom must be on.");
            tu.probeCrewShare = Mathf.Round(Volume("Share of the chats", tu.probeCrewShare, 1f, "With 2 or more crew: how many of the intercom chats the probe joins.") * 20f) / 20f;
            EndCard();

            Card("Probe voice modifier");
            if (flight != null) DrawProbeVoice(s);
            else Hint("Fly a probe to change its voice. It is about the probe you are flying.");
            // ProbeRules.BeepPitch never goes above 1.25x, so a higher maximum would do nothing
            float shownPitch = Math.Min(tu.probeBeepPitchMax, 1.25f);
            float np = Mathf.Round(Row("Highest pitch, all probes", shownPitch, 1f, 1.25f, shownPitch, "0.0#'x'", "Stressed probes beep higher. This is the highest they go.") * 20f) / 20f;
            if (np != shownPitch) tu.probeBeepPitchMax = np;   // only a moved slider writes, the saved default stays as it is
            EndCard();
        }

        // ------------------------------------------------ probe voice

        private int previewMood;
        private string voiceStatus = "";
        private string newVoiceName = "";
        private const string NameField = "lonapse_voice_name", NewNameField = "lonapse_new_voice";
        private const string TypeLockId = "Lonapse_typing";
        private bool typingLock;

        /// <summary>While a name field has the keyboard or a new hotkey is picked, the game gets no keys (no staging on
        /// space, no hotkeys).</summary>
        private void UpdateTypingLock()
        {
            if (page != Pages.General) capturing = false;   // the Cancel button is out of sight there
            if (page != Pages.Director) pickingKey = null;
            string f = GUI.GetNameOfFocusedControl();
            bool typing = visible && (CapturingKey || f == NameField || f == NewNameField || (f != null && (f.StartsWith(ContractField, StringComparison.Ordinal) || f.StartsWith(DirectorField, StringComparison.Ordinal))));
            if (typing == typingLock) return;
            try
            {
                if (typing) InputLockManager.SetControlLock(ControlTypes.All, TypeLockId);
                else InputLockManager.RemoveControlLock(TypeLockId);
                typingLock = typing;
            }
            catch (Exception e) { Log.Exception("SettingsWindow.TypingLock", e); }
        }

        /// <summary>
        /// Voice of the active probe: pick another voice for its core part, change the sound, try it.
        /// Every control is always drawn (disabled without a probe), so Layout and Repaint see the same controls.
        /// </summary>
        private void DrawProbeVoice(Settings s)
        {
            ProbeVoiceSpec v = flight.probeVoice;
            string part = flight.probeVoicePart;
            bool have = v != null && !string.IsNullOrEmpty(part);
            ProbeVoiceRegistry reg = flight.probeVoices;

            string status = !have ? "No probe core on this vessel."
                : PartTitle(part) + ": voice " + v.Name + " (" + WhyText(flight.probeVoiceWhy, reg.SourceOf(v.Name)) + ")";
            // a pick of the player's own wins over a mod's ModuleLonapse: say what Default would give
            if (have && flight.probeVoiceWhy == ProbeVoicePick.Why.Player && flight.probeDefaultVoice != null)
                status += ". Default: " + flight.probeDefaultVoice + " (" + WhyText(flight.probeDefaultWhy, reg.SourceOf(flight.probeDefaultVoice)) + ")";
            GUILayout.Label(status);
            GUI.enabled = have;
            GUILayout.BeginHorizontal();
            int step = Pick("Voice", have ? v.Name : "-");
            if (step != 0 && have) AssignVoice(s, part, reg.Cycle(v.Name, step));
            bool assigned = have && s.probeParts.ContainsKey(ProbeCores.Normalise(part));
            GUI.enabled = assigned;
            if (GUILayout.Button("Default", GUILayout.Width(64f)) && assigned) AssignVoice(s, part, null);
            GUI.enabled = have;
            GUILayout.EndHorizontal();
            Tip("The voice for every probe core of this part. Default: the voice the part or its mod gives it.");

            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", GUILayout.Width(NameWidth));
            GUI.SetNextControlName(NameField);
            // the raw name, so the field can be cleared while typing. An unknown core shows its part title.
            // A part with a ModuleLonapse displayName keeps that name: the field shows it and cannot change it.
            bool partNamed = have && !string.IsNullOrEmpty(flight.probeModuleName);
            string shownName = !have ? "" : partNamed || flight.probeVoiceWhy == ProbeVoicePick.Why.Generic ? flight.ProbeCoreName : (v.DisplayName ?? "");
            GUI.enabled = have && !partNamed;
            string typedName = GUILayout.TextField(shownName, 32);
            GUI.enabled = have;
            GUILayout.EndHorizontal();
            if (have && !partNamed && typedName != shownName) EditVoice(s).DisplayName = typedName;
            Tip(partNamed ? "The name in the subtitles. This part sets its own name."
                           : "The name in the subtitles. Empty: the name of the part.");

            double hz = have ? v.BaseHz : 940.0;
            // only a moved slider edits: a value off the 10 Hz or 5 % grid (from a CFG) stays as it is until then
            float rh = Row("Pitch", (float)hz, (float)ProbeVoiceSpec.MinHz, (float)ProbeVoiceSpec.MaxHz, Mathf.Round((float)hz), "0' Hz'", "How high the beeps are.");
            if (have && rh != (float)hz) EditVoice(s).BaseHz = Mathf.Round(rh / 10f) * 10f;
            double gl = have ? v.Glide : 0.0;
            float rg = Row("Glide", (float)gl, 0f, 1f, Mathf.Round((float)gl * 100f), "0'%'", "How much one note slides into the next.");
            if (have && rg != (float)gl) EditVoice(s).Glide = Mathf.Round(rg * 20f) / 20f;
            // extras
            double sp = have ? v.Speed : 1.0;
            float rs = Row("Speed", (float)sp, (float)ProbeVoiceSpec.MinSpeed, (float)ProbeVoiceSpec.MaxSpeed, (float)sp, "0.0#'x'", "How fast the notes go.");
            if (have && rs != (float)sp) EditVoice(s).Speed = Mathf.Round(rs * 20f) / 20f;
            double jp = have ? v.Spread : 1.0;
            float rj = Row("Note jumps", (float)jp, (float)ProbeVoiceSpec.MinSpread, (float)ProbeVoiceSpec.MaxSpread, (float)jp, "0.0#'x'", "How far the pitch jumps between notes.");
            if (have && rj != (float)jp) EditVoice(s).Spread = Mathf.Round(rj * 20f) / 20f;
            double vb = have ? v.Vibrato : 0.0;
            float rv = Row("Vibrato", (float)vb, 0f, (float)ProbeVoiceSpec.MaxVibrato, Mathf.Round((float)vb * 100f), "0'%'", "A wobble on every note.");
            if (have && rv != (float)vb) EditVoice(s).Vibrato = Mathf.Round(rv * 20f) / 20f;
            double bz = have ? v.Buzz : 0.0;
            float rb = Row("Grit", (float)bz, 0f, (float)ProbeVoiceSpec.MaxBuzz, Mathf.Round((float)bz * 100f), "0'%'", "A rough, buzzing edge.");
            if (have && rb != (float)bz) EditVoice(s).Buzz = Mathf.Round(rb * 20f) / 20f;
            int wd = Pick("Wave", have ? v.Wave : "-", "The shape of the sound.");
            if (wd != 0 && have) EditVoice(s).Wave = Step(ProbeVoiceSpec.Waves, v.Wave, wd);
            int rd = Pick("Rhythm", have ? v.Rhythm : "-", "The pattern the notes are played in.");
            if (rd != 0 && have) EditVoice(s).Rhythm = Step(ProbeVoiceSpec.Rhythms, v.Rhythm, rd);
            int ld = Pick("Lines of", have ? ProbeCores.DisplayName(v.Lines) + " (" + v.Lines + ")" : "-", "Which probe's lines this one gets in the subtitles.");
            if (ld != 0 && have) EditVoice(s).Lines = Step(ProbeCores.LinesKeys(), v.Lines, ld);
            GUILayout.Label(have && v.Moods.Count > 0 ? "Own moods (from a config): " + string.Join(", ", new List<string>(v.Moods.Keys).ToArray())
                                                      : "Moods: stock patterns", hintStyle);   // always drawn

            GUILayout.BeginHorizontal();
            int md = Pick("Try a mood", ProbeCores.Moods[previewMood % ProbeCores.Moods.Length]);
            if (md != 0) previewMood = ((previewMood + md) % ProbeCores.Moods.Length + ProbeCores.Moods.Length) % ProbeCores.Moods.Length;
            if (GUILayout.Button("Play", GUILayout.Width(60f)) && have && Director != null)
            {
                try { voiceStatus = Director.PreviewProbeVoice(v, ProbeCores.Moods[previewMood % ProbeCores.Moods.Length]); }
                catch (Exception e) { voiceStatus = "error: " + e.Message; Log.Exception("PreviewProbeVoice", e); }
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUI.SetNextControlName(NewNameField);
            newVoiceName = GUILayout.TextField(newVoiceName ?? "", 32);
            if (GUILayout.Button("New voice", GUILayout.Width(80f)) && have)
            {
                string key = VoiceKey(newVoiceName);
                if (key.Length == 0) key = VoiceKey(PartTitle(part));
                if (key.Length == 0 || reg.Get(key) != null) key = reg.FreeName(key.Length == 0 ? "custom" : key + "_");
                ProbeVoiceSpec copy = v.Clone(key);
                string shown = (newVoiceName ?? "").Trim();
                copy.DisplayName = shown.Length > 0 ? shown : PartTitle(part);
                s.probeVoices.Add(copy);
                flight.RebuildProbeVoices();
                AssignVoice(s, part, copy.Name);
                voiceStatus = "Made " + copy.Name + " (\"" + copy.DisplayName + "\") for this part";
                newVoiceName = "";
                GUI.FocusControl(null);
            }
            GUILayout.EndHorizontal();
            Tip("Type a name and press New voice for a copy of this voice that only this part uses. Without a name it is named after the part.");
            GUILayout.BeginHorizontal();
            bool own = have && s.SettingsVoice(v.Name) != null;
            GUI.enabled = own;
            bool onlyMine = own && !reg.IsStockName(v.Name) && !ConfigHas(v.Name);
            if (GUILayout.Button(onlyMine ? "Delete voice" : "Reset voice") && own)
                ResetVoice(s, v.Name);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            Tip("A change to a stock or mod voice is saved in your settings and changes every probe with that voice. New voice makes a copy for this part only. Reset voice brings back the original.");
            GUILayout.Label(string.IsNullOrEmpty(voiceStatus) ? " " : voiceStatus);   // always drawn
        }

        private static string PartTitle(string partName) { return LonapseAddon.PartTitle(partName); }

        /// <summary>Internal voice name from what the player typed: lower case, a-z 0-9 and _, at most 24 characters.</summary>
        private static string VoiceKey(string typed)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in (typed ?? "").Trim().ToLowerInvariant())
            {
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')) sb.Append(ch);
                else if ((ch == ' ' || ch == '_' || ch == '-') && sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
                if (sb.Length >= 24) break;
            }
            return sb.ToString().Trim('_');
        }

        private static string WhyText(ProbeVoicePick.Why why, ProbeVoiceSource src)
        {
            string w;
            switch (why)
            {
                case ProbeVoicePick.Why.Player: w = "your pick"; break;
                case ProbeVoicePick.Why.Module: w = "from the part"; break;
                case ProbeVoicePick.Why.StockPart: w = "stock"; break;
                default: w = "unknown core, generic"; break;
            }
            if (src == ProbeVoiceSource.Settings) w += ", changed";
            else if (src == ProbeVoiceSource.Config) w += ", mod voice";
            return w;
        }

        private bool ConfigHas(string name)
        {
            // a settings voice that replaces a GameData voice is reset, not deleted
            foreach (ProbeVoiceSpec c in flight.ConfigVoices) if (c.Name == name) return true;
            return false;
        }

        /// <summary>The voice of this part (null: back to the default). Saved at once.</summary>
        private void AssignVoice(Settings s, string part, string voice)
        {
            string key = ProbeCores.Normalise(part);
            if (voice == null) s.probeParts.Remove(key);
            else s.probeParts[key] = voice;
            flight.RefreshProbeVoice();
            host.settingsDirty = true;
            pendingSave = true;
            voiceStatus = voice == null ? "Default voice for this part" : "Voice " + voice + " for this part";
        }

        /// <summary>
        /// The settings copy of the active voice, made on the first change. The registry is rebuilt so the probe uses
        /// the copy. The caller changes one value on the copy.
        /// </summary>
        private ProbeVoiceSpec EditVoice(Settings s)
        {
            ProbeVoiceSpec v = flight.probeVoice;
            if (flight.probeVoiceWhy == ProbeVoicePick.Why.Generic && !string.IsNullOrEmpty(flight.probeVoicePart))
            {
                // a core Lonapse does not know shares the generic voice with every other unknown core: the first
                // change gives this part a voice of its own, named after the part, so the others stay as they are
                string title = PartTitle(flight.probeVoicePart);
                string key = VoiceKey(title);
                if (key.Length == 0 || flight.probeVoices.Get(key) != null) key = flight.probeVoices.FreeName(key.Length == 0 ? "custom" : key + "_");
                ProbeVoiceSpec mine = v.Clone(key);
                mine.DisplayName = title;
                s.probeVoices.Add(mine);
                flight.RebuildProbeVoices();
                AssignVoice(s, flight.probeVoicePart, key);
                flight.probeVoice = mine;
                flight.probeVoiceWhy = ProbeVoicePick.Why.Player;
                voiceStatus = "Made " + key + " for this part";
                return mine;
            }
            ProbeVoiceSpec own = s.SettingsVoice(v.Name);
            if (own == null)
            {
                own = v.Clone(v.Name);
                s.probeVoices.Add(own);
                flight.RebuildProbeVoices();
                flight.probeVoice = own;   // the new pick on the next frame gives the same object
            }
            host.settingsDirty = true;
            pendingSave = true;
            return own;
        }

        private void ResetVoice(Settings s, string name)
        {
            s.probeVoices.RemoveAll(x => x.Name == name);
            flight.RebuildProbeVoices();
            if (flight.probeVoices.Get(name) == null)
            {
                // a voice only the settings had: parts that used it go back to their default
                var drop = new List<string>();
                foreach (var kv in s.probeParts) if (kv.Value == name) drop.Add(kv.Key);
                foreach (string k in drop) s.probeParts.Remove(k);
                voiceStatus = "Deleted " + name;
            }
            else voiceStatus = "Reset " + name;
            flight.RefreshProbeVoice();
            host.settingsDirty = true;
            pendingSave = true;
        }
    }
}
