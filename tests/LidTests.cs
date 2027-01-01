// The eyelids: the poses, the blinks, the reactions and the shape on the face.
using System;
using Lonapse;

static class LidTests
{
    static LidInput Calm { get { return new LidInput { tenseAt = 0.3f, panicAt = 0.7f }; } }

    static LidState Settle(LidInput i, float seconds)
    {
        var s = new LidState(5);
        for (float t = 0; t < seconds; t += 0.02f) s.Update(i, 0.02f);
        return s;
    }

    static int Blinks(LidInput i, float seconds)
    {
        var s = new LidState(7);
        int n = 0;
        bool was = false;
        for (float t = 0; t < seconds; t += 0.02f)
        {
            s.Update(i, 0.02f);
            if (s.Blinking && !was) n++;
            was = s.Blinking;
        }
        return n;
    }

    static LidMesh Make(EyeShape e) { return new LidMesh(e, HeadSkin.Stock(e.female, false, true)); }
    static LidPose At(LidInput i) { return LidState.Target(i, EyeReaction.None, 0f, 0f); }
    static string Text(LidPose p) { return p.up.ToString("0.00") + " " + p.low.ToString("0.00") + " " + p.slant.ToString("0.00"); }
    static bool Shut(LidMesh m, LidPose p) { return m.Opening(p.up, p.low, p.slant) <= 0f; }

    public static void Run(Action<bool, string, string> check)
    {
        check(LidState.BlinkCurve(0f) == 0f && LidState.BlinkCurve(LidState.CloseTime + 0.01f) == 1f && LidState.BlinkCurve(LidState.BlinkTime) == 0f,
              "lids: a blink starts open, shuts and ends open", null);

        // the shape
        int k = 0;
        foreach (EyeShape e in new[] { EyeShapes.Male[0], EyeShapes.Male[1], EyeShapes.Female[0], EyeShapes.Female[1] })
        {
            string who = (e.female ? "woman" : "man") + " " + k++ % 2;
            var m = Make(e);
            bool shut = true;
            for (float sl = -1f; sl <= 1f; sl += 0.25f) shut &= m.Opening(1f, 1f, sl) <= 0f;
            check(shut, "lids: shut lids meet with every slant, " + who, m.Opening(1f, 1f, 1f).ToString("0.0"));
            LidInput im = Calm; im.scream = Scream.Impact; im.screamW = 1f;
            check(Shut(m, At(im)), "lids: squeezed eyes are shut too, " + who, m.Opening(0.8f, 1.25f, 0.5f).ToString("0.0"));
            check(m.Opening(0f, 0f, 0f) > 100f, "lids: open lids are out of the way, " + who, m.Opening(0f, 0f, 0f).ToString("0"));

            // nothing broken in the mesh, the normals are unit length and a shut lid stays outside the pupil
            bool good = true, clear = true;
            for (int n = 0; n < 60; n++)
            {
                m.Set(n % 5 * 0.25f, n % 4 / 3f, n % 7 / 3f - 1f);
                foreach (float x in m.skin) good &= Math.Abs(x) < 2.5f;
                foreach (float x in m.lash) good &= Math.Abs(x) < 2.5f;
                for (int a = 0; a < m.skinN.Length; a += 3)
                    good &= Math.Abs(m.skinN[a] * m.skinN[a] + m.skinN[a + 1] * m.skinN[a + 1] + m.skinN[a + 2] * m.skinN[a + 2] - 1) < 0.01;
            }
            m.Set(1f, 1f, 0f);
            float reach = 9f;
            foreach (int a in m.skinTri)
            {
                float x = m.skin[a * 3], y = m.skin[a * 3 + 1], z = m.skin[a * 3 + 2], r = (float)Math.Sqrt(x * x + y * y + z * z);
                if (z / r > 0.92f && LidMesh.OnLid(a)) reach = Math.Min(reach, r);
            }
            clear = reach > e.reach - 0.03f;
            check(good, "lids: the mesh is whole in every pose, " + who, null);
            // the edge of an open lid lies against the eyeball all the way round
            var open = Make(e);
            open.Set(0f, 0f, 0f);
            float shelf = 0f;
            for (int c = 0; c <= 20; c++)
                foreach (int start in new[] { LidMesh.LidStart, LidMesh.LidStart + LidMesh.LidSize })
                {
                    int p = (start + 21 + c) * 3;
                    shelf = Math.Max(shelf, (float)Math.Sqrt(open.skin[p] * open.skin[p] + open.skin[p + 1] * open.skin[p + 1] + open.skin[p + 2] * open.skin[p + 2]) - 1f);
                }
            check(shelf < 0.05f, "lids: an open lid lies close to the eye, " + who, shelf.ToString("0.000"));
            check(clear, "lids: the pupil does not stick through, " + who, reach.ToString("0.000"));
            foreach (int a in m.skinTri) good &= a >= 0 && a < m.skin.Length / 3;
            foreach (int a in m.lashTri) good &= a >= 0 && a < m.lash.Length / 3;
            check(good && m.skin.Length / 3 < 65000, "lids: the triangles fit the points, " + who, null);
        }
        // the rim on every head: whole bones, and the outside on the skin
        for (int n = 0; n < 8; n++)
        {
            bool woman = n > 3;
            EyeShape e = (woman ? EyeShapes.Female : EyeShapes.Male)[n % 2];
            HeadSkin on = HeadSkin.Stock(woman, n == 2 || n == 3, n > 5);
            var m = new LidMesh(e, on);
            bool whole = true;
            for (int a = 0; a < m.boneWeight.Length; a += 4)
            {
                float sum = 0f;
                for (int b = 0; b < 4; b++)
                {
                    sum += m.boneWeight[a + b];
                    whole &= m.boneWeight[a + b] >= 0f && m.boneIndex[a + b] >= 0 && m.boneIndex[a + b] < on.bones.Length;
                }
                whole &= Math.Abs(sum - 1f) < 0.001f && (a / 4 < LidMesh.LidStart || m.boneIndex[a] == on.jaw);
            }
            foreach (float x in m.bonePos) whole &= Math.Abs(x) < 0.5f;
            foreach (float x in m.boneNormal) whole &= Math.Abs(x) < 1.001f;
            foreach (float x in m.skinUv) whole &= x > 0f && x < 1f;
            check(whole, "lids: every point hangs on real bones, head " + n, null);
        }

        // the colour: a face with only skin, one with painted eye shadow, and one with a fringe over one eye
        float[] skin = { 0.70f, 0.75f, 0.46f }, shadow = { 0.51f, 0.55f, 0.34f }, hair = { 0.39f, 0.24f, 0.13f };
        for (int n = 0; n < 4; n++)
        {
            var m = Make((n > 1 ? EyeShapes.Female : EyeShapes.Male)[n % 2]);
            int lid = LidMesh.LidStart * 2;
            float fringe = m.skinUv[lid + 1] - 0.02f, shade = m.skinUv[2];
            bool stock = Same(LidSkin.Uv(m, (u, v) => skin), m.skinUv)
                         && Same(LidSkin.Uv(m, (u, v) => u < shade ? shadow : skin), m.skinUv) && Same(LidSkin.Uv(m, null), m.skinUv);
            check(stock, "lids: a face without hair around the eyes keeps its colours, head " + n, null);
            float[] to = LidSkin.Uv(m, (u, v) => v > fringe ? hair : skin);
            bool bare = true, outside = true;
            for (int a = 0; a < to.Length / 2; a++)
            {
                if (a >= LidMesh.LidStart || m.inside[a]) bare &= to[a * 2 + 1] <= fringe;
                else outside &= to[a * 2] == m.skinUv[a * 2] && to[a * 2 + 1] == m.skinUv[a * 2 + 1];
            }
            check(bare && outside, "lids: hair over the eye does not colour the lids, head " + n, bare + " " + outside);
        }

        foreach (EyeShape e in EyeShapes.Female)
        {
            var m = Make(e);
            float gap = 0f, eyeball = 0f;
            int row = LidMesh.LashPoints / 5;
            foreach (float up in new[] { 0f, 0.3f, 0.6f, 1f })
                foreach (float slant in new[] { -1f, 0f, 1f })
                {
                    m.Set(up, 0.2f, slant);
                    for (int c = 0; c < row; c++)
                    {
                        int line = (2 * row + c) * 3, under = (LidMesh.LashPoints + c) * 3, inner = under + row * 3;
                        for (int j = 0; j < 3; j++) gap = Math.Max(gap, Math.Abs(m.lash[line + j] - m.lash[under + j]));
                        eyeball = Math.Max(eyeball, (float)Math.Abs(Math.Sqrt(m.lash[inner] * m.lash[inner] + m.lash[inner + 1] * m.lash[inner + 1] + m.lash[inner + 2] * m.lash[inner + 2]) - 1));
                    }
                }
            check(gap < 0.001f && eyeball < 0.001f, "lids: the lash line of a woman goes around the edge of the lid to the eyeball", gap + " " + eyeball);
        }
        check(Longest(EyeShapes.Female[0]) > 2f * Longest(EyeShapes.Male[0]), "lids: women have longer lashes than men",
              Longest(EyeShapes.Female[0]).ToString("0.00") + " " + Longest(EyeShapes.Male[0]).ToString("0.00"));

        // blinks
        int calm = Blinks(Calm, 120);
        LidInput i = Calm; i.stress = 0.9f;
        int scared = Blinks(i, 120);
        i = Calm; i.somber = true;
        int sad = Blinks(i, 120);
        check(calm >= 18 && calm <= 50 && scared > calm * 1.5 && sad < calm, "lids: fear blinks faster and sorrow slower", calm + " calm, " + scared + " scared, " + sad + " sad");

        i = Calm; i.outCold = true;
        LidState s = Settle(i, 4);
        check(s.Pose(0).up == 1f && s.Pose(1).low == 1f && !s.Blinking, "lids: who passed out has shut eyes and does not blink", null);
        s.React(EyeReaction.Startle);
        s.Update(i, 0.02f);
        check(s.Pose(0).up > 0.95f, "lids: a bang does not open the eyes of who passed out", null);
        s.Update(Calm, 0.02f);
        check(s.Pose(0).up > 0.8f, "lids: the eyes open slowly after that", Text(s.Pose(0)));
        i.scream = Scream.Fall; i.screamW = 1f;
        check(At(i).up == 1f, "lids: passing out wins from a scream", null);

        i = Calm; i.scream = Scream.Fall; i.screamW = 1f; i.gStrain = 1f; i.rest = 1f; i.cue = i.flinch = true;
        s = Settle(i, 10);
        check(s.Pose(0).up == 0f && s.Pose(0).low == 0f && !s.Blinking, "lids: wide open in a fall, without a blink", Text(s.Pose(0)));

        // poses
        i = Calm; i.gStrain = 1f;
        LidPose g = At(i);
        check(g.up > 0.5f && g.low > 1f && g.slant > 0f && !Shut(Make(EyeShapes.Male[0]), g), "lids: high G squeezes both lids and shuts no eyes", Text(g));
        i.gStrain = 0.5f;
        check(At(i).low > 0.75f && At(i).low > At(i).up, "lids: the lower lid comes up early in G", Text(At(i)));
        // a fall outside
        var fall = new LidState(5);
        LidInput tumble = Calm;
        for (int n = 0; n < 50; n++) fall.Update(tumble, 0.02f);
        tumble.down = true;
        float knocked = 0f, between = 1f, soft = 0f, hard = 0f;
        for (int n = 0; n < 400; n++)
        {
            tumble.hit = n == 150 ? 1f : n == 280 ? 6f : 0f;
            fall.Update(tumble, 0.02f);
            float shut = fall.Pose(0).up;
            if (n < 20) knocked = Math.Max(knocked, shut);
            if (n == 140 || n == 270) between = Math.Min(between, shut);
            if (n > 150 && n < 170) soft = Math.Max(soft, shut);
            if (n > 280 && n < 300) hard = Math.Max(hard, shut);
        }
        check(knocked > 0.75f && between > 0.4f && between < 0.65f && soft > between + 0.1f && soft < 0.95f && hard > 0.98f,
              "lids: every bump of a fall shuts the eyes, a hard one all the way", knocked.ToString("0.00") + " " + between.ToString("0.00") + " " + soft.ToString("0.00") + " " + hard.ToString("0.00"));
        tumble = Calm;
        int blinks = 0;
        bool blinked = false;
        for (int n = 0; n < 100; n++)
        {
            fall.Update(tumble, 0.02f);
            if (fall.Blinking && !blinked) blinks++;
            blinked = fall.Blinking;
        }
        check(blinks >= 3 && blinks <= 5, "lids: who gets up blinks a few times", blinks + " in 2 s");
        tumble.down = tumble.outCold = true; tumble.hit = 9f;
        for (int n = 0; n < 200; n++) fall.Update(tumble, 0.02f);
        tumble.down = false;
        fall.Update(tumble, 0.02f);
        check(fall.Pose(0).up > 0.98f && !fall.Blinking, "lids: who passed out does not blink after a fall", null);
        // the head
        float at = 0f, headSpeed = 0f, most = 0f, firstStep = 0f, took = 0f;
        for (int n = 0; n < 300; n++)
        {
            float step = FaceMath.HeadStep(60f - at, ref headSpeed, 0.02f);
            if (n == 0) firstStep = step;
            most = Math.Max(most, step);
            at += step;
            if (at < 57f) took += 0.02f;
        }
        check(firstStep < 0.2f && most <= 1.61f && took > 0.8f && took < 2f && at > 59.5f && at <= 60f, "face: the head turns to another pose without a jump",
              "95% in " + took.ToString("0.00") + " s, ends at " + at.ToString("0.0"));
        // 30 degrees to the side and 20 of leaning, and the lean goes
        double yaw = 15 * Math.PI / 180, lean = 10 * Math.PI / 180;
        float qx = (float)(Math.Sin(yaw) * Math.Sin(lean)), qy = (float)(Math.Sin(yaw) * Math.Cos(lean)), qz = (float)(Math.Cos(yaw) * Math.Sin(lean)), qw = (float)(Math.Cos(yaw) * Math.Cos(lean));
        FaceMath.Level(ref qx, ref qy, ref qz, ref qw, 0f, 0f, 1f, 1f);
        check(Math.Abs(qx) < 0.001f && Math.Abs(qz) < 0.001f && Math.Abs(qy - Math.Sin(yaw)) < 0.001f && Math.Abs(qw - Math.Cos(yaw)) < 0.001f, "face: a scared man looks around without leaning",
              qx.ToString("0.000") + " " + qy.ToString("0.000") + " " + qz.ToString("0.000"));
        // the swing of a man in rest, 6 degrees to both sides in 1.5 s, that KSP repeats without end
        float head = 0f, low = 0f, high = 0f;
        headSpeed = 0f;
        for (int n = 0; n < 1500; n++)
        {
            float pose = 6f * (float)Math.Sin(n * 0.02 * 2 * Math.PI / 1.5), gap = pose - head;
            head += Math.Sign(gap) * FaceMath.HeadStep(Math.Abs(gap), ref headSpeed, 0.02f, FaceMath.DriftPull, FaceMath.DriftTop);
            if (n > 500) { low = Math.Min(low, head); high = Math.Max(high, head); }
        }
        check(high - low < 1f, "face: a head with a feeling does not bob along", (high - low).ToString("0.00") + " degrees");
        // the head of a kerbal with a feeling, for five minutes, and then the feeling goes
        float longest = 0f, widest = 0f, fastest = 0f, left = 0f, small = 0f;
        foreach (string who in new[] { "Jebediah Kerman", "Valentina Kerman", "Bob Kerman" })
        {
            var looks = new HeadLooks(who);
            var down = new HeadLooks(who);
            float stillAt = 0f, still = 0f, before = 0f;
            for (int n = 0; n < 15000; n++)
            {
                looks.Update(true, 1f, 0.02f);
                down.Update(true, 0.6f, 0.02f);
                fastest = Math.Max(fastest, Math.Abs(looks.Yaw - before) / 0.02f);
                before = looks.Yaw;
                widest = Math.Max(widest, Math.Max(Math.Abs(looks.Yaw) / HeadLooks.MaxYaw, Math.Abs(looks.Nod) / HeadLooks.MaxNod));
                small = Math.Max(small, Math.Abs(down.Yaw) / HeadLooks.MaxYaw);
                if (Math.Abs(looks.Yaw - stillAt) > 3f) { stillAt = looks.Yaw; still = 0f; }
                longest = Math.Max(longest, still += 0.02f);
            }
            // Steady lets go in 2 s
            for (int n = 0; n < 100; n++) looks.Update(false, 1f, 0.02f);
            left = Math.Max(left, Math.Abs(looks.Yaw) + Math.Abs(looks.Nod));
            float yawAt = looks.Yaw;
            looks.Update(true, 1f, 0f);
            check(looks.Yaw == yawAt && !looks.Moving, "face: the head keeps still in a pause", who);
        }
        check(longest < HeadLooks.LongWait + 1f, "face: a head with a feeling never stays in one pose for long", longest.ToString("0.0") + " s");
        check(widest <= 1.001f && small <= 0.601f && fastest < 36f, "face: the looks around are small and slow",
              widest.ToString("0.00") + " " + small.ToString("0.00") + " " + fastest.ToString("0") + " degrees/s");
        check(left < 0.1f, "face: the head is back before KSP gets it", left.ToString("0.000") + " degrees");
        i = Calm; i.somber = true;
        LidPose m2 = At(i);
        i = Calm; i.mood = -1f;
        LidPose worry = At(i);
        check(m2.slant < -0.5f && worry.slant < -0.3f, "lids: sorrow and worry pull the outer corners down", Text(m2) + ", " + Text(worry));
        i = Calm; i.mood = 1f;
        LidPose smile = At(i);
        i.stress = 0.9f;
        check(smile.low < 0.15f && At(i).low < 0.05f, "lids: a smile gives no bags under the eyes", Text(smile) + ", " + Text(At(i)));
        i = Calm; i.rest = 0.25f;
        LidInput tough = i; tough.badass = true;
        check(Text(At(i)) == Text(At(tough)), "lids: a badass has the same eyes in rest", Text(At(tough)));
        i.stress = tough.stress = 0.6f; i.mood = tough.mood = -0.8f;
        check(At(tough).up > At(i).up && At(tough).slant > At(i).slant, "lids: a badass looks less scared", Text(At(i)) + ", " + Text(At(tough)));
        i = Calm; i.rest = 0.5f;
        float rest = At(i).up;
        i.stress = 1f;
        check(rest > 0.2f && At(i).up == 0f, "lids: resting lids go up in fear", rest.ToString("0.00"));
        i = Calm; i.glare = 1f;
        check(At(i).up > 0.45f && At(i).low > 0.55f && At(i).low < 0.72f, "lids: the sun gives a squint with both lids", Text(At(i)));
        LidPose sun = At(i);
        i.somber = true; LidPose mourns = At(i);
        i.somber = false; i.emotion = Emotion.Sad; i.emotionW = 1f; LidPose sadSun = At(i);
        i.emotion = Emotion.Angry; LidPose angry = At(i);
        check(sun.slant <= 0f && mourns.slant < -0.6f && sadSun.slant < -0.6f && angry.slant > 0.6f && mourns.low > 0.4f, "lids: a sad kerbal in the sun still looks sad", Text(mourns) + ", " + Text(sadSun) + ", " + Text(angry));

        // reactions
        s = new LidState(2);
        s.React(EyeReaction.Grief);
        s.React(EyeReaction.Joy);
        check(s.Reaction == EyeReaction.Grief, "lids: good news does not cut off bad news", null);
        bool closed = false;
        for (int n = 0; n < 250; n++) { s.Update(Calm, 0.02f); closed |= s.Pose(0).up > 0.95f && !s.Blinking; }
        check(closed && s.Reaction == EyeReaction.None, "lids: bad news shuts the eyes for a moment and passes", null);
        s.React(EyeReaction.Grief);
        check(s.Reaction == EyeReaction.None, "lids: the event and its line are one reaction", null);
        for (int n = 0; n < 500; n++) s.Update(Calm, 0.02f);
        s.React(EyeReaction.Grief);
        check(s.Reaction == EyeReaction.Grief, "lids: later it can come again", null);
        check(EyeReactions.For("crew_lost") == EyeReaction.Grief && EyeReactions.For("land_done") == EyeReaction.Relief && EyeReactions.For("part_lost") == EyeReaction.Startle
              && EyeReactions.For("chatter") == EyeReaction.None && EyeReactions.For(null) == EyeReaction.None, "lids: events have the right reaction", null);

        s = new LidState(4);
        for (int n = 0; n < 6000; n++) s.Update(Calm, 0.1f);
        float drowsy = s.Pose(0).up;
        i = Calm; i.flinch = true;
        s.Update(i, 0.02f);
        for (int n = 0; n < 50; n++) s.Update(Calm, 0.02f);
        check(drowsy > 0.4f && s.Drowsy == 0f && s.Pose(0).up < 0.1f, "lids: ten quiet minutes make drowsy and a jolt wakes up", drowsy.ToString("0.00") + " " + Text(s.Pose(0)));

        s = new LidState(1);
        s.Update(Calm, float.NaN);
        s.Update(Calm, 0f);
        i = Calm; i.stress = i.gStrain = i.rest = i.screamW = i.mood = i.glare = float.NaN;
        LidPose nan = At(i);
        check(nan.up == 0f && nan.low == 0f && nan.slant == 0f, "lids: no number is no pose", Text(nan));
        i = Calm; i.still = true;
        int off = Blinks(i, 120);
        i.stress = 0.9f; i.cue = i.flinch = true;
        off += Blinks(i, 30);
        s = new LidState(7);
        i = Calm; i.still = true; i.emotion = Emotion.Relieved; i.emotionW = 1f;
        float shutMost = 0f;
        s.React(EyeReaction.Relief);
        for (int n = 0; n < 150; n++) { s.Update(i, 0.02f); shutMost = Math.Max(shutMost, s.Pose(0).up); }
        check(off == 0 && shutMost < 0.7f, "lids: with blinking off nobody blinks, also not in fear or relief", off + " blinks, " + shutMost.ToString("0.00"));
        i = Calm; i.still = i.outCold = true;
        for (int n = 0; n < 100; n++) s.Update(i, 0.02f);
        check(s.Pose(0).up > 0.98f, "lids: with blinking off the eyes still shut after passing out", Text(s.Pose(0)));
        i = Calm; i.stupidity = 0.9f;
        s = new LidState(3);
        s.Blink();
        for (int n = 0; n < 3; n++) s.Update(i, 0.02f);
        check(s.Pose(0).up > s.Pose(1).up, "lids: a dim kerbal blinks one eye after the other", Text(s.Pose(0)) + ", " + Text(s.Pose(1)));

        var speed = Make(EyeShapes.Male[0]);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int n = 0; n < 2000; n++) speed.Set(n % 10 / 10f, 0.5f, 0.2f);
        double us = watch.Elapsed.TotalMilliseconds / 2;
        check(us < 1000, "lids: a new pose is quick to work out", us.ToString("0") + " us per eye");
    }

    static bool Same(float[] a, float[] b)
    {
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return a.Length == b.Length;
    }

    /// <summary>How far the lashes stick out from the eye.</summary>
    static float Longest(EyeShape e)
    {
        var m = Make(e);
        m.Set(0.4f, 0f, 0f);
        float most = 0f;
        int row = LidMesh.LashPoints / 5;
        for (int c = 0; c < row; c++)
        {
            int a = (2 * row + c) * 3, b = (4 * row + c) * 3;
            float x = m.lash[a] - m.lash[b], y = m.lash[a + 1] - m.lash[b + 1], z = m.lash[a + 2] - m.lash[b + 2];
            most = Math.Max(most, (float)Math.Sqrt(x * x + y * y + z * z));
        }
        return most;
    }
}
