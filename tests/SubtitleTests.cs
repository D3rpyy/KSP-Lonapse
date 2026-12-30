// Offline tests for the subtitles: the slots and the RasterPropMonitor page. Part of Tests.cs, run with tests/run.sh.
using System;
using System.Collections.Generic;
using Lonapse;

public static partial class Tests
{
    static class TestRpmShaderRegistry
    {
        internal static readonly object FontShader = new object();
        private static object LoadInternalShader(string name) { return name == "RPM/FontShader" ? FontShader : null; }
    }

    // Experimental (procedural talk): subtitle slots, filled in game. The spanish (the audio) stays general.
    // visible characters of an RPM row: colour tags removed, "[[]" counts as one "["
    static string RpmVisible(string row)
    {
        var b = new System.Text.StringBuilder();
        for (int i = 0; i < row.Length; i++)
        {
            if (row[i] == '[')
            {
                if (string.CompareOrdinal(row, i, "[[]", 0, 3) == 0) { b.Append('['); i += 2; continue; }
                int close = row.IndexOf(']', i);
                if (close > i && row[i + 1] == '#') { i = close; continue; }
            }
            b.Append(row[i]);
        }
        return b.ToString();
    }

    static RpmLine RpmL(string who, string text, bool live)
    {
        RpmLine l = new RpmLine(); l.who = who; l.text = text; l.live = live; return l;
    }

    static void RpmPageTests()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        Check(ReferenceEquals(RpmShaderLoader.Load(typeof(TestRpmShaderRegistry)), TestRpmShaderRegistry.FontShader)
              && RpmShaderLoader.Load(typeof(string)) == null,
              "rpm: optional bridge resolves the private bundle shader loader and tolerates absent RPM", null);
        var unicodeGlyphs = new List<RpmUnicodeGlyph>();
        string unicodeMask = RpmUnicodeText.Mask("[#ff8000ff]A[[]Союз 神舟!\n\U00020000X", unicodeGlyphs);
        Check(unicodeMask == "[#ff8000ff]A[[]    " + new string(' ', 5) + "!\n  X"
              && unicodeGlyphs.Count == 7 && unicodeGlyphs[0].column == 2 && unicodeGlyphs[0].color == 0xFF8000FF
              && unicodeGlyphs[4].column == 7 && unicodeGlyphs[4].cells == 2
              && unicodeGlyphs[5].column == 9 && unicodeGlyphs[6].row == 1 && unicodeGlyphs[6].column == 0
              && unicodeGlyphs[6].code == 0x20000 && unicodeGlyphs[6].color == 0xFFFFFFFF,
              "rpm: Unicode overlays preserve colour, escapes, row positions and wide glyph cells", unicodeMask);
        List<string> chineseWrap = RpmPageText.Wrap("神舟天宫\U00020000", 5, 10);
        Check(chineseWrap.Count == 3 && chineseWrap[0] == "神舟" && chineseWrap[1] == "天宫" && chineseWrap[2] == "\U00020000"
              && RpmPageText.Fit("神舟天宫", 5) == "神..." && RpmPageText.Fit("\U00020000\U00020000", 3) == "\U00020000",
              "rpm: Chinese wraps in double-width cells without splitting supplementary characters", string.Join("|", chineseWrap.ToArray()));
        string fontPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(baseDir, "../../GameData/Lonapse/Fonts/unicode.bin"));
        Dictionary<int, byte[]> rpmFont;
        using (var file = System.IO.File.OpenRead(fontPath)) rpmFont = RpmUnicodeFontData.Read(file);
        int missingGlyphs = 0;
        for (int code = 0x3007; code <= 0x3347F; code++)
            if (ChinesePronunciation.Spell(code) != null && !rpmFont.ContainsKey(code)) missingGlyphs++;
        for (int code = 'А'; code <= 'я'; code++) if (!rpmFont.ContainsKey(code)) missingGlyphs++;
        Check(missingGlyphs == 0 && rpmFont.ContainsKey('Ё') && rpmFont.ContainsKey('ё') && rpmFont.ContainsKey('?'),
              "rpm: bundled font covers Russian and every supported Mandarin character", missingGlyphs.ToString());
        string launchPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(baseDir, "../../GameData/Lonapse/Phrases/Crew/launch.tsv"));
        var countdownErrors = new List<string>();
        var launchDoc = DialogueTable.Parse(System.IO.File.ReadAllLines(launchPath), "launch.tsv", countdownErrors);
        bool countdownSpeech = true;
        int countdownLines = 0;
        foreach (var line in launchDoc.Lines) if (line.Event == "countdown")
            foreach (var alternative in line.Alternatives)
            {
                countdownLines++;
                string kind = RuntimeDelivery.KindFor("mc", line.Get("band"), line.Get("severity"), line.Event);
                foreach (bool english in new[] { false, true })
                {
                    string audio = System.IO.Path.Combine(baseDir, "../../GameData/" + LaunchCountdown.AudioUrl(line.Id, english) + ".ogg");
                    countdownSpeech &= kind == null && System.IO.File.Exists(audio)
                                       && System.IO.File.ReadAllBytes(audio).Length > 1000;
                }
            }
        Check(countdownSpeech && countdownLines == 12 && countdownErrors.Count == 0,
              "countdown: all ten numbers, liftoff and abort have loñapsE and English recordings and bypass runtime synthesis", countdownLines.ToString());
        Check(RpmPageText.Escape("a [b] c") == "a [[]b] c", "rpm: an opening bracket is escaped as [[]", RpmPageText.Escape("a [b] c"));
        Check(RpmPageText.Escape("x $&$ y").IndexOf("$&$", StringComparison.Ordinal) < 0
              && RpmPageText.Escape("$&$&$&$").IndexOf("$&$", StringComparison.Ordinal) < 0,
              "rpm: no variable list separator survives", RpmPageText.Escape("$&$&$&$"));
        Check(RpmPageText.Clean("It\u2019s \u201Cgo\u201D \u2013 now\u2026\nok") == "It's \"go\" - now... ok",
              "rpm: typographic quotes, dashes and line breaks become plain ASCII", RpmPageText.Clean("It\u2019s \u201Cgo\u201D \u2013 now\u2026\nok"));
        Check(RpmPageText.Tag(new[] { 1f, 0.5f, 0f }) == "[#ff8000ff]", "rpm: colour tag from RGB", RpmPageText.Tag(new[] { 1f, 0.5f, 0f }));

        List<string> w = RpmPageText.Wrap("Houston, this is a test subtitle. Long lines wrap to two rows and then end in dots.", 20, 10);
        bool fits = w.Count > 1;
        foreach (string r in w) if (r.Length > 20) fits = false;
        Check(fits && string.Join(" ", w.ToArray()) == "Houston, this is a test subtitle. Long lines wrap to two rows and then end in dots.",
              "rpm: wrap keeps every word and stays within the width", string.Join("|", w.ToArray()));
        List<string> lw = RpmPageText.Wrap("Supercalifragilisticexpialidocious", 10, 10);
        Check(lw.Count == 4 && lw[0] == "Supercalif" && lw[3] == "ious", "rpm: a word longer than a row is split", string.Join("|", lw.ToArray()));
        List<string> cut = RpmPageText.Wrap("one two three four five six seven eight nine ten eleven twelve", 10, 2);
        Check(cut.Count == 2 && cut[1].EndsWith("...") && cut[1].Length <= 10, "rpm: too many rows ends in dots on the last row", string.Join("|", cut.ToArray()));

        Check(RpmPageText.Title("Comms", 40).Length == 40 && RpmPageText.Title("Comms", 40).Contains(" Comms "),
              "rpm: title spans the screen width", RpmPageText.Title("Comms", 40));

        string empty = RpmPageText.Build(new RpmLine[0], 0, 40, 20, null, true, true);
        Check(empty.Contains(RpmPageText.EmptyText), "rpm: an empty log says no comms", null);
        Check(RpmPageText.Off(40, null).Contains("Subtitles are off"), "rpm: with subtitles off the page says so", null);

        // eight lines on a 40 x 20 screen: the newest one is at the bottom, the oldest drop off the top
        RpmLine[] log = new RpmLine[8];
        for (int i = 0; i < 8; i++)
            log[i] = RpmL(i % 2 == 0 ? "MC" : "Jebediah Kerman", "Line " + i + " with a few words, so it takes two rows here and there on the screen.", i >= 6);
        string page = RpmPageText.Build(log, 8, 40, 20, null, true, true);
        string[] rows = page.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
        bool width = true;
        foreach (string r in rows) if (RpmVisible(r).Length > 40) width = false;
        Check(rows.Length <= 20 && width, "rpm: the page stays inside 40 x 20", rows.Length + " rows");
        Check(page.Contains("Line 7") && !page.Contains("Line 0") && RpmVisible(rows[rows.Length - 1]).Contains("screen"),
              "rpm: newest line at the bottom, oldest dropped", RpmVisible(rows[rows.Length - 1]));
        Check(page.Contains("Mission Control") && page.Contains("Jebediah Kerman"), "rpm: speaker rows, MC shown as Mission Control", null);
        Check(page.Contains(RpmPageText.Tag(SubtitleLayout.McColor)), "rpm: a live MC line has the amber colour", null);

        string noSpeaker = RpmPageText.Build(log, 8, 40, 20, null, false, true);
        Check(!noSpeaker.Contains("Mission Control"), "rpm: speaker rows follow the speaker name setting", null);

        // a tiny screen still shows the start of the newest line
        string tiny = RpmPageText.Build(log, 8, 16, 3, null, true, true);
        string[] trows = tiny.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
        Check(trows.Length == 3 && RpmVisible(trows[1]).StartsWith("Jebediah"),
              "rpm: a small screen shows the newest speaker first", string.Join("|", trows));
        string padded = RpmPageText.Pad(page, 1);
        string[] prows = padded.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
        Check(prows.Length == rows.Length + 1 && prows[0].Length == 0 && prows[1] == rows[0],
              "rpm: top rows for an overlay come before the title", null);
        string alcor = RpmPageText.Build(log, 8, 40, 18, "================ Comms =================", true, true);
        Check(alcor.Split(new[] { Environment.NewLine }, StringSplitOptions.None).Length <= 18 && alcor.StartsWith("================ Comms"),
              "rpm: the ALCOR area of 40 x 18 with its own title", null);
        RpmLine note = RpmL(null, "SOI change: Kerbin to Mun", true); note.note = true;
        List<string> nb = RpmPageText.Block(note, 40, true, true);
        Check(nb.Count == 1 && RpmVisible(nb[0]) == "* SOI change: Kerbin to Mun", "rpm: a note is one row with a star and no speaker",
              nb.Count > 0 ? RpmVisible(nb[0]) : "none");
        string withFooter = RpmPageText.Build(log, 8, 40, 20, null, true, true, "[ENTER] Start countdown");
        string[] frows = withFooter.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
        Check(frows.Length == 20 && RpmVisible(frows[19]) == "[ENTER] Start countdown" && RpmVisible(frows[18]).Length == 0
              && withFooter.Contains("Line 7"),
              "rpm: the button hint is on the bottom row with a blank row above, the newest line still shows", RpmVisible(frows[19]));
        string emptyFooter = RpmPageText.Build(new RpmLine[0], 0, 40, 20, null, true, true, "[ENTER] Start countdown");
        Check(emptyFooter.Contains(RpmPageText.EmptyText) && emptyFooter.Split(new[] { Environment.NewLine }, StringSplitOptions.None).Length == 20,
              "rpm: an empty log with the hint still fills the screen to the bottom row", null);
        bool hidden;
        RpmPageText.Build(log, 8, 40, 20, null, true, true, null, out hidden);
        bool hiddenTop;
        RpmPageText.Build(log, 2, 40, 20, null, true, true, null, out hiddenTop);
        Check(hidden && !hiddenTop, "rpm: older lines left out above are reported, a log that fits is not (UP stops there)", null);
        RpmLine[] blankOld = { RpmL("MC", "  ", false), RpmL("MC", "Hello", true) };
        bool hiddenBlank;
        RpmPageText.Build(blankOld, 2, 40, 20, null, true, true, null, out hiddenBlank);
        Check(!hiddenBlank, "rpm: a blank old line does not count as something to scroll to", null);
        Check(SubtitleLayout.TelemetryLine(0, 0.874f, true) == "Downlink ping. Link at 87%."
              && SubtitleLayout.TelemetryLine(5, 2f, true) == "Data packet sent. Signal 100%."
              && SubtitleLayout.TelemetryLine(-1, 0.5f, false) == "Housekeeping data sent.",
              "telemetry: the ping line reads the link in percent, without a link only the event", SubtitleLayout.TelemetryLine(0, 0.874f, true));
        Check(RpmPageText.ClampScroll(5, 8) == 5 && RpmPageText.ClampScroll(9, 8) == 7 && RpmPageText.ClampScroll(-2, 8) == 0
              && RpmPageText.ClampScroll(3, 0) == 0, "rpm: scrolling stops at the oldest line and at the newest", null);
        Check(RpmPageText.KeepPlace(2, 3, 32) == 5 && RpmPageText.KeepPlace(0, 3, 32) == 0 && RpmPageText.KeepPlace(30, 5, 32) == 31,
              "rpm: new lines keep a scrolled view in place, the newest view follows them", null);
        Check(RpmPageText.Build(new[] { RpmL("MC", "  ", true) }, 1, 40, 20, null, true, true).Contains(RpmPageText.EmptyText),
              "rpm: a blank line is not shown", null);
    }

    static void RenameTests()
    {
        // a mod or the player can give a core another name, so its own lines never write the stock one out
        string fixedName = ""; int coreRows = 0;
        foreach (string file in System.IO.Directory.GetFiles(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../GameData/Lonapse/Phrases/Probe"), "*.tsv"))
        {
            string[] rows = System.IO.File.ReadAllLines(file), head = rows[0].Split('\t');
            int core = Array.IndexOf(head, "core"), es = Array.IndexOf(head, "spanish"), en = Array.IndexOf(head, "english");
            for (int r = 1; r < rows.Length; r++)
            {
                string[] c = rows[r].Split('\t'); int k = Array.IndexOf(ProbeCores.Keys, c[core]);
                if (k < 0 || ProbeCores.DisplayNames[k] == "Probe") continue;
                coreRows++;
                if (System.Text.RegularExpressions.Regex.IsMatch(c[es] + " " + c[en], @"\b" + ProbeCores.DisplayNames[k] + @"\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) fixedName += c[0] + " ";
            }
        }
        Check(coreRows > 500 && fixedName == "", "probe name: the lines of a core say {probe} and not its stock name (" + coreRows + ")", fixedName);

        Guid ship = Guid.NewGuid(), other = Guid.NewGuid();
        var w = new RenameWatch(); string said = "";
        Action<double, double, Guid, string, int> fly = (a, b, id, name, parts) => { for (double t = a; t < b; t += 0.1) if (w.Update(t, id, name, parts)) said += w.Old + ">" + w.New + " "; };
        fly(0, 10, ship, "Ship", 10); fly(10, 10.8, ship, "Shop", 10); fly(10.8, 20, ship, "Hopper", 10);
        Check(said == "Ship>Hopper ", "rename: one reaction from the first to the last name, also after a typo", said);
        said = ""; fly(20, 21, ship, "Hoppr", 10); fly(21, 30, ship, "Hopper", 10);
        Check(said == "", "rename: back to the old name is no news", said);
        fly(30, 30.5, ship, "Hopper", 25); fly(30.5, 40, ship, "Station", 25); fly(40, 50, ship, "Lander", 8); fly(50, 60, other, "Else", 8);
        Check(said == "", "rename: docking, undocking and another vessel are no rename", said);
        fly(60, 70, other, "Mine", 8);
        Check(said == "Else>Mine ", "rename: a rename after that counts again", said);

        string dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../GameData/Lonapse/Phrases/");
        var files = new List<KeyValuePair<string, IList<string>>>(); var errors = new List<string>();
        files.Add(new KeyValuePair<string, IList<string>>("Crew/events.tsv", System.IO.File.ReadAllLines(dir + "Crew/events.tsv")));
        List<RuntimeTemplate> all = RuntimeLines.ParseAll(files, errors);
        ModEventInfo info = ModEvents.Info(all, "lonapse.renamed");
        int probe = ProbeRuntimeTable.Parse(System.IO.File.ReadAllLines(dir + "Probe/reports.tsv"), "Probe/reports.tsv", errors).Templates.FindAll(t => t.On.Contains("probe.renamed") && t.ProbeLines != null).Count;
        Check(errors.Count == 0 && info.HasChat && info.HasMc && info.Cooldown == 15 && probe == 8, "rename: the crew, Mission Control and a probe have lines",
              info.HasChat + " " + info.HasMc + " " + info.Cooldown + " " + probe + " " + string.Join(", ", errors.ToArray()));
        var nums = new Dictionary<string, double>(); var names = new Dictionary<string, string[]> { { "x_old", new[] { "Uno", "One" } }, { "x_new", new[] { "Dos", "Two" } }, { "other", new[] { "Bob", "Bob" } } };
        string bad = "";
        foreach (RuntimeTemplate t in all)
            if (t.On.Contains("lonapse.renamed") && t.Kind != "meta")
                for (int i = 0; i < t.Versions.Count; i++)
                { string es, en; if (!RuntimeLines.Fill(t, i, nums, names, out es, out en) || en.Contains("{")) bad += t.Id + " "; }
        Check(bad == "", "rename: every line can be filled with the two names", bad);
    }

    static void SpanishSubtitleTests()
    {
        string phrases = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../GameData/Lonapse/Phrases");
        var errors = new List<string>();
        SubtitleWords w = SubtitleWords.Parse(System.IO.File.ReadAllLines(System.IO.Path.Combine(phrases, "subtitles_es.tsv")), errors);
        Check(errors.Count == 0 && w.Count > 900, "spanish: the table of fixed subtitles is clean", string.Join(", ", errors.ToArray()));
        var missing = new SortedSet<string>();
        foreach (string file in System.IO.Directory.GetFiles(phrases, "*.tsv", System.IO.SearchOption.AllDirectories))
        {
            string[] rows = System.IO.File.ReadAllLines(file);
            int en = Array.IndexOf(rows[0].Split('\t'), "english");
            if (en < 0) continue;
            foreach (string row in rows)
            {
                string[] f = row.Split('\t');
                if (row.StartsWith("#") || f.Length <= en || !f[en].StartsWith("[")) continue;
                if (w.Spanish(f[en]) == f[en]) missing.Add(f[en]);
            }
        }
        foreach (string mood in BeepMoods) if (w.Spanish(ProbeRules.BeepSubtitle(mood)) == ProbeRules.BeepSubtitle(mood)) missing.Add(mood);
        foreach (PlaneWarning p in Enum.GetValues(typeof(PlaneWarning)))
            foreach (bool feet in new[] { false, true })
            { string t = PlaneWarnings.Subtitle(p, feet); if (t != null && w.Spanish(t) == t) missing.Add(t); }
        for (int i = 0; i < 4; i++)
            foreach (bool link in new[] { false, true })
            { string t = SubtitleLayout.TelemetryLine(i, 0.85f, link); if (w.Spanish(t) == t) missing.Add(t); }
        Check(missing.Count == 0, "spanish: every beep, warning and ping has Spanish", string.Join(", ", new List<string>(missing).ToArray()));
        Check(w.Spanish("[beeps 500]") == "[pita 500]" && w.Spanish("[beeps like a mod]") == "[beeps like a mod]", "spanish: numbers stay, unknown text stays English", null);

        string yeb = RuntimeSpeech.Respell("Jebediah");
        var e = new PhraseEntry { English = "Gilly, Jebediah.", RuntimeSpanish = "Hola, " + RuntimeSpeech.MarkRaw(yeb) + ", mira " + RuntimeSpeech.MarkRaw(RuntimeLines.BodySpoken("Gilly")) + "." };
        Check(yeb != "Jebediah" && e.SpanishSubtitle == "Hola, Jebediah, mira Gilly.", "spanish: names are written as they are, not as the voice says them", e.SpanishSubtitle);
        Check(RuntimeSpeech.Readable(RuntimeSpeech.MarkRaw(RuntimeLines.BodySpoken("Mun"))) == "la Mun", "spanish: the Mun keeps its article", null);
        Check(new PhraseEntry { English = "[beeps proudly]", Spanish = "" }.SpanishSubtitle == "[beeps proudly]", "spanish: a beep has no Spanish of its own", null);
    }
    static readonly string[] BeepMoods = ProbeCores.Moods;

    static void SubtitleSlotTests()
    {
        SpanishSubtitleTests();
        RenameTests();
        var perr = new List<string>();
        SlotPools pools = SlotPools.Parse(new List<string> {
            "# comment", "pool\tenglish", "thing\thelmet", "thing\tsock", "thing\thelmet", "food\tcheese",
            "day\tmonday", "Bad\tx", "thing\t{X}", "thing\ta | b", "thing\tmy {body}", "line\tWhere is my {thing}?" }, perr);
        Check(pools.Count == 3 && pools.Values("thing").Count == 2 && pools.Values("food")[0] == "cheese",
              "slots: pools parse, a duplicate value is kept once", pools.Count + " pools");
        Check(perr.Count == 5 && !pools.Has("day") && pools.Values("line")[0] == "Where is my {thing}?",
              "slots: reserved names, bad slots, | and {body} in values are rejected, a value may hold a slot", string.Join(" | ", perr.ToArray()));

        // the table: slots only in the english
        const string H = "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tspanish\tenglish";
        var e1 = new List<string>();
        PhraseTable t1 = PhraseTable.Parse(new List<string> { H,
            "s1\tchatter\tchatter\tcalm\tcrew\tss\t1\tboth\t¿Quién ha cogido mis cosas?\tWho took my {thing}?",
            "s2\tchatter\tchatter\tcalm\tcrew\tss\t2\tboth\tYo no.\tNot me, {other}. Ask about the {thing:2} on day {day}." }, e1);
        Check(e1.Count == 0 && t1.Entries.Count == 2, "slots: english slots are accepted", string.Join(" | ", e1.ToArray()));
        var e2 = new List<string>();
        PhraseTable.Parse(new List<string> { H,
            "b1\tchatter\tchatter\tcalm\tcrew\tsb\t1\tboth\tMi {thing}\tMy {thing}",
            "b2\tchatter\tchatter\tcalm\tcrew\tsc\t1\tboth\tHola\tHi {Thing}",
            "b3\tchatter\tchatter\tcalm\tcrew\tsd\t1\tboth\tHola\tHi {thing:0}" }, e2);
        Check(e2.Count == 3, "slots: a slot in the spanish, a capital name or :0 is an error", e2.Count.ToString());

        // Fill
        PhraseScene sc = null;
        foreach (PhraseScene x in t1.Scenes) if (x.Id == "ss") sc = x;
        Check(sc != null && sc.HasSlots, "slots: the scene knows it has slots", null);
        var flight = SubtitleSlots.FlightValues(6 * 3600.0 * 2 + 5, ProbeRules.KerbinDay, "Kerbin", "Lander II", 1234);
        Check(flight["day"] == "3" && flight["alt_km"] == "1.2" && SubtitleSlots.FlightValues(0, ProbeRules.EarthDay, null, "", 25600)["alt_km"] == "26"
              && !SubtitleSlots.FlightValues(0, ProbeRules.EarthDay, null, "", 0).ContainsKey("vessel"),
              "slots: flight values (mission day from 1, km, empty names left out)", flight["day"] + " " + flight["alt_km"]);
        // {probe}: the probe name from the flight values, left out outside probe mode
        var pflight = SubtitleSlots.FlightValues(0, ProbeRules.KerbinDay, "Kerbin", "Lander II", 1234, "QBE");
        var pfilled = SubtitleSlots.Fill(new List<PhraseEntry> { new PhraseEntry { ClipKey = "pr", English = "Hello {probe}, how is {vessel}?" } },
                                         new SlotPools(), pflight, null, null, null);
        Check(pflight["probe"] == "QBE" && pfilled[0].English == "Hello QBE, how is Lander II?"
              && !SubtitleSlots.FlightValues(0, ProbeRules.KerbinDay, "Kerbin", "Lander II", 1234).ContainsKey("probe")
              && Slots.IsName("probe") && Slots.IsFlight("probe") && !Slots.IsRuntimeNumber("probe") && Slots.IsReserved("probe"),
              "slots: {probe} is a flight name slot, filled with the probe name and left out of other flights", pfilled[0].English);
        {
            // the runtime voice says the probe name as a name
            var rtLines = new List<PhraseEntry> { new PhraseEntry { ClipKey = "pr2", Role = "mc", Spanish = "Hola", English = "Hi {probe}.",
                SpanishRt = new List<string> { "Hola, {probe}." } } };
            var spoken = SubtitleSlots.Fill(rtLines, new SlotPools(), pflight, null, null, null, null, true);
            Check(spoken[0].RuntimeSpanish != null && spoken[0].RuntimeSpanish.StartsWith("Hola, ") && spoken[0].RuntimeSpanish.Contains("QBE"),
                  "slots: the runtime Spanish of {probe} is marked as a name", spoken[0].RuntimeSpanish);
        }
        var pp = SlotPools.Parse(new List<string> { "pool\tenglish", "thing\thelmet", "thing\tsock" }, null);
        var un = new List<string>();
        List<PhraseEntry> f = SubtitleSlots.Fill(sc.Lines, pp, flight,
            i => new Dictionary<string, string> { { "self", i % 2 == 0 ? "Jeb" : "Bill" }, { "other", i % 2 == 0 ? "Bill" : "Jeb" } },
            (pool, vals) => vals[0], un);
        Check(f[0].English == "Who took my helmet?" && f[1].English == "Not me, Jeb. Ask about the sock on day 3." && un.Count == 0,
              "slots: Fill gives pool values, {pool:2} another value, person and flight values", f[0].English + " / " + f[1].English);
        Check(f[0].ClipKey == "s1" && f[0].Spanish == sc.Lines[0].Spanish && sc.Lines[0].English == "Who took my {thing}?",
              "slots: Fill copies the row and keeps the clip key, the table row is unchanged", null);
        var cap = new List<PhraseEntry> { new PhraseEntry { ClipKey = "c", English = "{thing} is gone. {thing} again! Hm, {thing}." } };
        Check(SubtitleSlots.Fill(cap, pp, null, null, (pool, vals) => vals[1], null)[0].English == "Sock is gone. Sock again! Hm, sock.",
              "slots: a value at the start of a sentence gets a capital", null);
        var miss = new List<string>();
        var m2 = SubtitleSlots.Fill(new List<PhraseEntry> { new PhraseEntry { ClipKey = "m", English = "Hi {nobody} on {vessel}" } },
                                    pp, new Dictionary<string, string>(), null, null, miss);
        Check(m2[0].English == "Hi ... on ..." && miss.Count == 2, "slots: an unknown slot gives ... and is reported", m2[0].English);
        Check(SubtitleSlots.FirstName("Jebediah Kerman") == "Jebediah" && SubtitleSlots.FirstName("Val") == "Val",
              "slots: first name", null);

        // versions split by | and pool values with slots inside
        var np = SlotPools.Parse(new List<string> { "pool\tenglish", "thing\tsock", "thing\thelmet",
            "lost\t{thing} is gone", "lost\tsomeone took my {thing}", "loop\tagain {loop}" }, null);
        var vl = new List<PhraseEntry> {
            new PhraseEntry { ClipKey = "v1", English = "Who took my {thing}? | Has anyone seen my {thing}?" },
            new PhraseEntry { ClipKey = "v2", English = "{lost}. Ugh. Okay, {lost}." } };
        var picks = new List<string>();
        List<PhraseEntry> vf = SubtitleSlots.Fill(vl, np, null, null, (pool, vals) => { picks.Add(pool); return vals[vals.Count - 1]; }, null);
        Check(vf[0].English == "Has anyone seen my helmet?" && picks[0] == "version:v1",
              "slots: a version is picked per line, with its own memory key", vf[0].English + " / " + picks[0]);
        Check(vf[1].English == "Someone took my helmet. Ugh. Okay, someone took my helmet.",
              "slots: a pool value with a slot inside is filled, same text in the scene, capital at a sentence start", vf[1].English);
        var lu = new List<string>();
        string lf = SubtitleSlots.Fill(new List<PhraseEntry> { new PhraseEntry { ClipKey = "l", English = "{loop}" } },
                                       np, null, null, null, lu)[0].English;
        Check(lf == "..." && lu.Count == 1, "slots: a pool that refers to itself has no usable value", lf);
        var ve = new List<string>();
        PhraseTable.Parse(new List<string> { H,
            "q1\tchatter\tchatter\tcalm\tcrew\tsq\t1\tboth\tHola\tHi | ",
            "q2\tchatter\tchatter\tcalm\tcrew\tsr\t1\tboth\tEn {body}\tOn {body} | At {body}",
            "q3\tchatter\tchatter\tcalm\tcrew\tst\t1\tboth\tHola\tHi | Hello {other}" }, ve);
        Check(ve.Count == 2, "slots: an empty version or {body} with versions is an error", string.Join(" | ", ve.ToArray()));

        // [conditions] on versions: the matching ones when there are any, else the plain ones
        var cl = new List<PhraseEntry> {
            new PhraseEntry { ClipKey = "c1", English = "High up. | [landed] On the ground, dummy. | [landed kerbin] Home, dummy." } };
        Func<ICollection<string>, string> fillC = conds => SubtitleSlots.Fill(cl, null, null, null,
            (pool, vals) => vals[vals.Count - 1], null, conds)[0].English;
        Check(fillC(SubtitleSlots.ConditionsFor("orbit", "kerbin")) == "High up."
              && fillC(SubtitleSlots.ConditionsFor("landed", "mun")) == "On the ground, dummy."
              && fillC(SubtitleSlots.ConditionsFor("landed", "kerbin")) == "Home, dummy."
              && fillC(null) == "High up.",
              "slots: [conditions] pick the matching versions, else the plain ones",
              fillC(SubtitleSlots.ConditionsFor("landed", "mun")));
        var ce = new List<string>();
        PhraseTable.Parse(new List<string> { H,
            "k1\tchatter\tchatter\tcalm\tcrew\tsk\t1\tboth\tHola\t[landed] Hi | [orbit] Ho",
            "k2\tchatter\tchatter\tcalm\tcrew\tsl\t1\tboth\tHola\tHi | [moon] Ho",
            "k3\tchatter\tchatter\tcalm\tcrew\tsm\t1\tboth\tHola\tHi | [landed] Ho" }, ce);
        Check(ce.Count == 2, "slots: versions need a plain one and known conditions", string.Join(" | ", ce.ToArray()));

        // vessel conditions on pool values, and scenes that cannot be filled
        var vp = SlotPools.Parse(new List<string> { "pool\tenglish", "outside\t[solar] solar panel", "outside\t[legs] landing leg",
            "experiment\t[goo] Mystery Goo" }, null);
        var vl2 = new List<PhraseEntry> { new PhraseEntry { ClipKey = "w1", English = "The {outside} wobbles. | Something wobbles." } };
        var onlyLegs = new List<string> { "legs" };
        Check(SubtitleSlots.Fill(vl2, vp, null, null, (pool, vals) => vals[0], null, onlyLegs)[0].English == "The landing leg wobbles."
              || SubtitleSlots.Fill(vl2, vp, null, null, (pool, vals) => vals[0], null, onlyLegs)[0].English == "Something wobbles.",
              "slots: a pool value with [legs] is used only when the vessel has legs", null);
        bool neverSolar = true;
        for (int i = 0; i < 20; i++)
            neverSolar &= SubtitleSlots.Fill(vl2, vp, null, null, (pool, vals) => vals[i % vals.Count], null, onlyLegs)[0].English != "The solar panel wobbles.";
        Check(neverSolar, "slots: a part the vessel does not have is never named", null);
        Check(SubtitleSlots.Fill(vl2, vp, null, null, (pool, vals) => vals[0], null, new List<string>())[0].English == "Something wobbles.",
              "slots: a version whose pool has no usable value is skipped", null);
        var ex = new List<PhraseEntry> { new PhraseEntry { ClipKey = "x1", English = "The {experiment} glows. | The {experiment} hums." } };
        Check(!SubtitleSlots.CanFill(ex, vp, null, null, new List<string>()) && SubtitleSlots.CanFill(ex, vp, null, null, new List<string> { "goo" }),
              "slots: CanFill is false when no version can be filled (no Mystery Goo aboard)", null);
        var px = new List<PhraseEntry> { new PhraseEntry { ClipKey = "p1", English = "Hi {other}. | Hi there {other}." } };
        Check(!SubtitleSlots.CanFill(px, vp, null, null, null)
              && SubtitleSlots.CanFill(px, vp, null, i => new Dictionary<string, string> { { "other", "Bob" } }, null),
              "slots: {other} needs a person, so it only fills in a chat", null);
        var pe = new List<string>();
        SlotPools.Parse(new List<string> { "pool\tenglish", "a\t[moon] x", "a\t[solar]" }, pe);
        Check(pe.Count == 2, "slots: a pool value with an unknown condition or no text is rejected", string.Join(" | ", pe.ToArray()));

        // TakeValue goes through the pool before a value comes back
        SceneMemory mem = new SceneMemory();
        Random rng = new Random(3);
        var vals3 = new List<string> { "a", "b", "c" };
        var seen = new HashSet<string>();
        for (int i = 0; i < 3; i++) seen.Add(mem.TakeValue("p", vals3, rng));
        string fourth = mem.TakeValue("p", vals3, rng);
        Check(seen.Count == 3 && mem.LastSeq("slot:p:" + fourth) > 0 && mem.TakeValue("p", null, rng) == null,
              "slots: TakeValue uses every value once before one comes back", string.Join(" ", new List<string>(seen).ToArray()));
        {
            // subtitle versions: the original sentence ("0") comes after the new versions, then the oldest again
            bool origLast = true;
            for (int seed = 0; seed < 20; seed++)
            {
                var vm = new SceneMemory();
                var vr = new Random(seed);
                var order = new List<string>();
                var idx = new List<string> { "0", "1", "2" };
                for (int i = 0; i < 3; i++) order.Add(vm.TakeValue(SceneMemory.VersionPool + "k", idx, vr));
                if (order[2] != "0" || order[0] == order[1]) origLast = false;
                if (vm.TakeValue(SceneMemory.VersionPool + "k", idx, vr) != order[0]) origLast = false;
            }
            var pm = new SceneMemory();
            var pr = new Random(1);
            bool poolsKeep0 = false;
            for (int seed = 0; seed < 20 && !poolsKeep0; seed++)
                poolsKeep0 = new SceneMemory().TakeValue("p", new List<string> { "0", "1" }, new Random(seed)) == "0";
            var only0 = new List<string> { "0" };
            Check(origLast && poolsKeep0 && pm.TakeValue(SceneMemory.VersionPool + "k", only0, pr) == "0",
                  "versions: the original sentence comes after the new versions (other pools are unchanged)", null);
        }
    }
}
