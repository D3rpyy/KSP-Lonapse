// The Contracts tab: the player's own lines for when a contract is finished or fails.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public partial class SettingsWindow
    {
        // ------------------------------------------------ contracts

        private const string ContractField = "lonapse_contract_";
        /// <summary>The text in each contract's two fields (finished, fails), by ContractGuid, until it is saved.</summary>
        private readonly Dictionary<Guid, string[]> contractDrafts = new Dictionary<Guid, string[]>();
        /// <summary>Why the last Save of a contract did not save, by ContractGuid.</summary>
        private readonly Dictionary<Guid, string> contractProblems = new Dictionary<Guid, string>();
        /// <summary>The active contracts, read on the Layout event so Layout and Repaint draw the same controls.</summary>
        private readonly List<Contracts.Contract> shownContracts = new List<Contracts.Contract>();
        private float contractsPruned = -1f;
        /// <summary>The text in the two fields for every contract until it is saved, null when nothing changed.</summary>
        private string[] everyDraft;
        private string everyProblem;

        /// <summary>The player's own line per active contract: Mission Control says it when the contract is finished.</summary>
        private void DrawContracts(Settings s)
        {
            LonapseContractLines store = LonapseContractLines.Current;
            if (Event.current.type == EventType.Layout)
            {
                shownContracts.Clear();
                if (Contracts.ContractSystem.Instance != null)
                    foreach (Contracts.Contract c in Contracts.ContractSystem.Instance.Contracts)
                        if (c != null && c.ContractState == Contracts.Contract.State.Active) shownContracts.Add(c);
                // lines of contracts that ended outside a flight (or were cancelled) are forgotten, now and then. Not with
                // an empty list: the contracts of a game that is still loading would take every line with them
                if (store != null && shownContracts.Count > 0 && Time.realtimeSinceStartup - contractsPruned > 10f)
                {
                    contractsPruned = Time.realtimeSinceStartup;
                    var active = new List<Guid>();
                    foreach (Contracts.Contract c in shownContracts) active.Add(c.ContractGuid);
                    store.Prune(active);
                }
            }
            Card("Your own lines for contracts");
            Hint(If("contracts", store != null) ? "Mission Control says your line when a contract is finished or fails. A line you leave empty uses the normal lines."
                                                : "Not available in this game.");
            Switch(ref s.askContractLine, "Ask for a line when I accept a contract", "The question comes up in the Mission Control building.");
            EndCard();
            if (!If("contracts", store != null) || store == null) return;
            DrawEveryContract(store);
            Card("Lines for one contract");
            Hint("Type what Mission Control says when a contract is finished or fails, in English. Lonapse makes the loñapsE itself. "
                 + "<funds>, <science> and <rep> say the funds, science and reputation it pays, in a failed line what it costs. "
                 + "<vessel> is your vessel. These lines are saved with this game and go when their contract ends.");
            if (shownContracts.Count == 0) Hint("No active contracts.");
            EndCard();
            bool hasEvery = store.GetEvery().Length > 0 || store.GetEvery(true).Length > 0;
            foreach (Contracts.Contract c in shownContracts)
            {
                Guid g = c.ContractGuid;
                string[] saved = { store.Get(g), store.Get(g, true) };
                string[] draft;
                if (!contractDrafts.TryGetValue(g, out draft)) draft = (string[])saved.Clone();
                Card(c.Title ?? c.GetType().Name);
                string[] typed = new string[2];
                for (int k = 0; k < 2; k++)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(k == 0 ? "Finished" : "Fails", GUILayout.Width(60f));
                    GUI.SetNextControlName(ContractField + g.ToString("N") + k);
                    typed[k] = GUILayout.TextField(draft[k] ?? "", 200);
                    GUILayout.EndHorizontal();
                }
                if (typed[0] != draft[0] || typed[1] != draft[1]) contractDrafts[g] = typed;
                bool changed = typed[0] != saved[0] || typed[1] != saved[1];
                GUILayout.BeginHorizontal();
                GUI.enabled = changed;
                if (GUILayout.Button("Save"))
                {
                    string bad = ContractLines.Problem(typed[0], false, c.FundsCompletion, c.ScienceCompletion, c.ReputationCompletion);
                    if (bad != null) bad = "Finished: " + bad;
                    else
                    {
                        bad = ContractLines.Problem(typed[1], true, c.FundsFailure, 0, c.ReputationFailure);
                        if (bad != null) bad = "Fails: " + bad;
                    }
                    if (bad != null) contractProblems[g] = bad;
                    else
                    {
                        contractProblems.Remove(g);
                        store.Set(g, typed[0], typed[1]);
                        contractDrafts.Remove(g);
                        GUI.FocusControl(null);
                    }
                }
                GUI.enabled = !changed && saved[0].Length > 0;
                if (GUILayout.Button("Test"))
                {
                    host.director.RuntimeContract(true, c.FundsCompletion, c.ScienceCompletion, c.ReputationCompletion, ContractIdentity.Keys(c));
                    try { ScreenMessages.PostScreenMessage("Lonapse: Mission Control says the line of " + c.Title, 3f); } catch (Exception) { }
                }
                GUI.enabled = !changed && saved[1].Length > 0;
                if (GUILayout.Button("Test fail"))
                {
                    host.director.RuntimeContract(false, Math.Abs(c.FundsFailure), 0, Math.Abs(c.ReputationFailure), ContractIdentity.Keys(c));
                    try { ScreenMessages.PostScreenMessage("Lonapse: Mission Control says the failed line of " + c.Title + " (only a test)", 3f); } catch (Exception) { }
                }
                GUI.enabled = saved[0].Length > 0 || saved[1].Length > 0;
                if (GUILayout.Button("Clear"))
                {
                    contractProblems.Remove(g);
                    store.Set(g, "", "");
                    contractDrafts.Remove(g);
                    GUI.FocusControl(null);
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                string pack = RuntimeLines.RegisteredContract(PhraseClips.runtimeTemplates, ContractIdentity.PackKeys(c));
                string problem;
                if (contractProblems.TryGetValue(g, out problem)) GUILayout.Label(problem, problemStyle);
                if (saved[0].Length > 0 || saved[1].Length > 0)
                    Hint(pack != null ? "Saved. Your lines play instead of the lines this contract already has."
                         : hasEvery ? "Saved. These play instead of your lines for every contract." : "Saved.");
                else if (pack != null)
                    Hint(hasEvery && store.EveryFirst ? "This contract has lines from a contract pack or mod. Your lines for every contract play instead."
                         : "This contract has lines from a contract pack or mod.");
                else if (hasEvery) Hint("Your lines for every contract play here.");
                EndCard();
            }
        }

        /// <summary>The player's two lines for every contract. A line the player gave one contract plays instead, and
        /// unless the player lets these beat them, the lines of contract packs and mods. Saved with this game, they stay
        /// when contracts end.</summary>
        private void DrawEveryContract(LonapseContractLines store)
        {
            Card("Lines for every contract");
            Hint("Mission Control says these when any contract is finished or fails. A line you give one contract below plays instead. "
                 + "<funds>, <science> and <rep> say what the contract pays, in a failed line what it costs. A contract that doesn't pay it says 0. "
                 + "The lines are saved with this game.");
            string[] saved = { store.GetEvery(), store.GetEvery(true) };
            string[] draft = everyDraft ?? (string[])saved.Clone();
            string[] typed = new string[2];
            for (int k = 0; k < 2; k++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(k == 0 ? "Finished" : "Fails", GUILayout.Width(60f));
                GUI.SetNextControlName(ContractField + "every" + k);
                typed[k] = GUILayout.TextField(draft[k] ?? "", 200);
                GUILayout.EndHorizontal();
            }
            if (typed[0] != draft[0] || typed[1] != draft[1]) everyDraft = typed;
            bool changed = typed[0] != saved[0] || typed[1] != saved[1];
            GUILayout.BeginHorizontal();
            GUI.enabled = changed;
            if (GUILayout.Button("Save"))
            {
                string bad = ContractLines.ProblemForEvery(typed[0], false);
                if (bad != null) bad = "Finished: " + bad;
                else
                {
                    bad = ContractLines.ProblemForEvery(typed[1], true);
                    if (bad != null) bad = "Fails: " + bad;
                }
                everyProblem = bad;
                if (bad == null)
                {
                    store.SetEvery(typed[0], typed[1]);
                    everyDraft = null;
                    GUI.FocusControl(null);
                }
            }
            // a test with made up rewards, so a line with <funds>, <science> or <rep> can be heard too
            var keys = new List<string> { ContractLines.EveryContract };
            GUI.enabled = !changed && saved[0].Length > 0;
            if (GUILayout.Button("Test"))
            {
                host.director.RuntimeContract(true, ExampleFunds, ExampleScience, ExampleRep, keys);
                try { ScreenMessages.PostScreenMessage("Lonapse: Mission Control says your line for every contract, with made up rewards", 3f); } catch (Exception) { }
            }
            GUI.enabled = !changed && saved[1].Length > 0;
            if (GUILayout.Button("Test fail"))
            {
                host.director.RuntimeContract(false, ExampleFunds, 0, ExampleRep, keys);
                try { ScreenMessages.PostScreenMessage("Lonapse: Mission Control says your failed line for every contract, with made up costs", 3f); } catch (Exception) { }
            }
            GUI.enabled = saved[0].Length > 0 || saved[1].Length > 0;
            if (GUILayout.Button("Clear"))
            {
                everyProblem = null;
                store.SetEvery("", "");
                everyDraft = null;
                GUI.FocusControl(null);
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (everyProblem != null) GUILayout.Label(everyProblem, problemStyle);
            store.EveryFirst = Toggle(store.EveryFirst, "Also play these instead of the lines of contract packs and mods");
            EndCard();
        }

        private const double ExampleFunds = 25000, ExampleScience = 10, ExampleRep = 8;
    }
}
