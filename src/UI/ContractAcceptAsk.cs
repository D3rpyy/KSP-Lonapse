// Asks for the player's own lines when a contract is accepted in Mission Control: one when it is finished, one when it fails. The answer goes to the same store as
// the Contracts tab (LonapseContractLines, saved with the game), and Mission Control says it when the contract is
// finished in flight. A tick saves the lines for every contract instead. Contracts that accept themselves (tutorials, some mods) are not asked about. Settings.askContractLine
// turns the question off, the Contracts tab turns it on again.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public sealed class ContractAcceptAsk : MonoBehaviour
    {
        /// <summary>Contracts accepted while a question is open wait their turn.</summary>
        private readonly Queue<Contracts.Contract> waiting = new Queue<Contracts.Contract>();
        private PopupDialog open;
        private string typed = "", typedFailed = "";
        /// <summary>Save the typed lines as the lines for every contract, not for this one.</summary>
        private bool forEvery;
        /// <summary>Why Save did not save, shown under the values.</summary>
        private string problem = "";

        private void Start()
        {
            try { GameEvents.Contract.onAccepted.Add(OnAccepted); }
            catch (Exception e) { Log.Exception("ContractAcceptAsk.Start", e); }
        }

        private void OnDestroy()
        {
            try { GameEvents.Contract.onAccepted.Remove(OnAccepted); } catch (Exception) { }
            try { if (open != null) open.Dismiss(); } catch (Exception) { }
            open = null;
            waiting.Clear();
        }

        private void OnAccepted(Contracts.Contract c)
        {
            try
            {
                if (c == null || c.AutoAccept || HighLogic.LoadedScene != GameScenes.SPACECENTER) return;
                if (LonapseContractLines.Current == null) return;
                Settings s = SpaceCenterTalk.Live();
                if (s.loadFailed || !s.askContractLine) return;
                waiting.Enqueue(c);
            }
            catch (Exception e) { Log.Exception("ContractAcceptAsk.OnAccepted", e); }
        }

        private void Update()
        {
            if (open != null || waiting.Count == 0) return;
            Contracts.Contract c = waiting.Dequeue();
            try
            {
                if (c.ContractState == Contracts.Contract.State.Active) Ask(c);
            }
            catch (Exception e) { Log.Exception("ContractAcceptAsk.Ask", e); }
        }

        private void Ask(Contracts.Contract c)
        {
            LonapseContractLines store = LonapseContractLines.Current;
            if (store == null) return;
            Guid g = c.ContractGuid;
            typed = store.Get(g);
            typedFailed = store.Get(g, true);
            problem = "";
            forEvery = false;
            bool pack = RuntimeLines.RegisteredContract(PhraseClips.runtimeTemplates, ContractIdentity.PackKeys(c)) != null;
            bool every = store.GetEvery().Length > 0 || store.GetEvery(true).Length > 0;
            string intro = "<size=17><b>" + Esc(c.Title ?? "This contract") + "</b></size>\n"
                         + Green("What should Mission Control say? Type it in English, Lonapse makes the loñapsE. "
                                 + (every && (!pack || store.EveryFirst) ? "Leave a line empty for your lines for every contract."
                                         : pack ? "Leave a line empty to keep the lines this contract already has."
                                         : "Leave a line empty for the usual lines."));
            var dialog = new MultiOptionDialog("LonapseContractLine", intro, "Lonapse", HighLogic.UISkin, 470f,
                new DialogGUISpace(4f),
                new DialogGUILabel("<b>When it's finished</b>", true),
                new DialogGUITextInput(typed, Grey("Great work, that's <funds> funds for the program!"), false, 200,
                    t => { typed = t ?? ""; return typed; }, 28f),
                new DialogGUISpace(4f),
                new DialogGUILabel("<b>If it fails</b>  " + Grey("optional"), true),
                new DialogGUITextInput(typedFailed, Grey("That one cost us <funds> funds."), false, 200,
                    t => { typedFailed = t ?? ""; return typedFailed; }, 28f),
                new DialogGUISpace(4f),
                new DialogGUIToggle(false, "Use these lines for every contract that has no line of its own",
                    on => { forEvery = on; problem = ""; }, 440f, 24f),
                new DialogGUISpace(6f),
                new DialogGUILabel(Values(c), true),
                new DialogGUILabel(() => problem, true),
                new DialogGUISpace(6f),
                new DialogGUIHorizontalLayout(
                    new DialogGUIButton("Don't ask again", StopAsking, 130f, 28f, true),
                    new DialogGUIFlexibleSpace(),
                    new DialogGUIButton("Skip", () => { open = null; }, 90f, 28f, true),
                    new DialogGUIButton("Save", () => Save(c, g), 90f, 28f, false)));
            open = PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), dialog, false, HighLogic.UISkin);
            Log.Info("Contract line asked for " + c.Title);
        }

        /// <summary>The values a line can use, with what this contract pays and what failing costs.</summary>
        static string Values(Contracts.Contract c)
        {
            double fundsLost = Math.Abs(c.FundsFailure), repLost = Math.Abs(c.ReputationFailure);
            string text = Green("You can put these values in a line:") + "\n";
            text += Row("funds", c.FundsCompletion >= 1 ? c.FundsCompletion.ToString("N0") + " funds" : null,
                        fundsLost >= 1 ? fundsLost.ToString("N0") : null);
            text += Row("science", c.ScienceCompletion >= 0.05 ? c.ScienceCompletion.ToString("0.#") + " science" : null, null);
            text += Row("rep", c.ReputationCompletion >= 0.5 ? c.ReputationCompletion.ToString("0.#") + " reputation" : null,
                        repLost >= 0.5 ? repLost.ToString("0.#") : null);
            text += Row("vessel", "the name of your vessel", null);
            text += Row("body", "where your vessel is, like the Mun", null);
            text += Row("day", "the day of the game", null);
            text += Row("contracts", "how many contracts you have running", null);
            text += Row("funds_total", "all the funds you have", null);
            return text.TrimEnd('\n');
        }

        /// <summary>One value: what it says when the contract is finished, and when it fails.</summary>
        static string Row(string name, string done, string failed)
        {
            string line = "   " + Tag(name) + "  ";
            if (done == null && failed == null) return line + Grey("not for this contract") + "\n";
            line += done ?? Grey("nothing when it's finished");
            if (name == "funds" || name == "rep") line += failed != null ? Grey(", if it fails " + failed + " lost") : Grey(", nothing lost if it fails");
            return line + "\n";
        }

        static string Tag(string name) { return "<b><noparse><" + name + "></noparse></b>"; }
        static string Grey(string text) { return "<color=#8c8c8c>" + text + "</color>"; }
        static string Green(string text) { return "<color=#8fdc8f>" + text + "</color>"; }
        /// <summary>A contract title as plain text in the rich text of the dialog.</summary>
        static string Esc(string text) { return "<noparse>" + text.Replace("</noparse>", "") + "</noparse>"; }

        private void Save(Contracts.Contract c, Guid g)
        {
            try
            {
                if (forEvery) { SaveEvery(); return; }
                string bad = ContractLines.Problem(typed, false, c.FundsCompletion, c.ScienceCompletion, c.ReputationCompletion);
                if (bad != null) { problem = Red("When it's finished: " + bad); return; }
                bad = ContractLines.Problem(typedFailed, true, c.FundsFailure, 0, c.ReputationFailure);
                if (bad != null) { problem = Red("If it fails: " + bad); return; }
                Close();
                LonapseContractLines store = LonapseContractLines.Current;
                if (store == null) return;
                store.Set(g, typed, typedFailed);
                if (!string.IsNullOrWhiteSpace(typed) || !string.IsNullOrWhiteSpace(typedFailed))
                    ScreenMessages.PostScreenMessage("Lonapse: Mission Control has your lines for " + c.Title + ".", 4f);
            }
            catch (Exception e) { Log.Exception("ContractAcceptAsk.Save", e); Close(); }
        }

        /// <summary>Saves the typed lines as the lines for every contract. An empty line keeps the one saved before, so a
        /// tick with only a failed line does not wipe the finished line.</summary>
        private void SaveEvery()
        {
            string bad = ContractLines.ProblemForEvery(typed, false);
            if (bad != null) { problem = Red("When it's finished: " + bad); return; }
            bad = ContractLines.ProblemForEvery(typedFailed, true);
            if (bad != null) { problem = Red("If it fails: " + bad); return; }
            Close();
            LonapseContractLines store = LonapseContractLines.Current;
            if (store == null) return;
            string done = string.IsNullOrWhiteSpace(typed) ? store.GetEvery() : typed;
            string failed = string.IsNullOrWhiteSpace(typedFailed) ? store.GetEvery(true) : typedFailed;
            store.SetEvery(done, failed);
            if (!string.IsNullOrWhiteSpace(typed) || !string.IsNullOrWhiteSpace(typedFailed))
                ScreenMessages.PostScreenMessage("Lonapse: Mission Control has your lines for every contract.", 4f);
        }

        static string Red(string text) { return "<color=#ff8a7a><noparse>" + text + "</noparse></color>"; }

        private void Close()
        {
            try { if (open != null) open.Dismiss(); } catch (Exception) { }
            open = null;
        }

        private void StopAsking()
        {
            open = null;
            waiting.Clear();
            try
            {
                Settings s = SpaceCenterTalk.Live();
                if (s.loadFailed) return;
                s.askContractLine = false;
                s.Save();
                ScreenMessages.PostScreenMessage("Lonapse: no more questions. Turn them on again in the Contracts tab of the Lonapse settings.", 5f);
            }
            catch (Exception e) { Log.Exception("ContractAcceptAsk.StopAsking", e); }
        }
    }
}
