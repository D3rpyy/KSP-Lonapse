// The eyelid poses and the blinks.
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

    public static void Run(Action<bool, string, string> check)
    {
        check(LidState.BlinkCurve(0f) == 0f && LidState.BlinkCurve(LidState.CloseTime + 0.01f) == 1f && LidState.BlinkCurve(LidState.BlinkTime) == 0f,
              "lids: a blink starts open, shuts and ends open", null);
        check(LidState.UpAngle(1f) > LidState.LowAngle(1f), "lids: the lids overlap when they are shut", null);
        check(LidState.UpAngle(LidState.SqueezeUp) > LidState.LowAngle(LidState.SqueezeLow), "lids: squeezed eyes are shut too",
              LidState.UpAngle(LidState.SqueezeUp) + " " + LidState.LowAngle(LidState.SqueezeLow));

        int calm = Blinks(Calm, 120);
        LidInput i = Calm; i.stress = 0.9f;
        int scared = Blinks(i, 120);
        i = Calm; i.somber = true;
        int sad = Blinks(i, 120);
        check(calm >= 18 && calm <= 50 && scared > calm * 1.5 && sad < calm, "lids: fear blinks faster and sorrow slower", calm + " calm, " + scared + " scared, " + sad + " sad");

        i = Calm; i.outCold = true;
        LidState s = Settle(i, 4);
        check(s.Up(0) == 1f && s.Low(1) == 1f && !s.Blinking, "lids: who passed out has shut eyes and does not blink", null);
        s.Update(Calm, 0.02f);
        check(s.Up(0) > 0.8f, "lids: the eyes open slowly after that", s.Up(0).ToString("0.00"));
        i.scream = Scream.Fall; i.screamW = 1f;
        float up, low;
        LidState.Target(i, out up, out low);
        check(up == 1f, "lids: passing out wins from a scream", null);

        i = Calm; i.scream = Scream.Fall; i.screamW = 1f; i.gStrain = 1f; i.rest = 1f; i.cue = i.flinch = true;
        s = Settle(i, 10);
        check(s.Up(0) == 0f && s.Low(0) == 0f && !s.Blinking, "lids: wide open in a fall, without a blink", s.Up(0) + " " + s.Low(0));
        i.scream = Scream.Impact;
        s = Settle(i, 1);
        check(LidState.UpAngle(s.Up(0)) > LidState.LowAngle(s.Low(0)), "lids: squeezed shut at the impact", null);

        i = Calm; i.gStrain = 1f;
        LidState.Target(i, out up, out low);
        check(LidState.UpAngle(up) < LidState.LowAngle(low) - 15f && up > 0.6f, "lids: high G gives a squint and no shut eyes", LidState.UpAngle(up) + " " + LidState.LowAngle(low));
        LidState.Target(Calm, out up, out low);
        check(up == 0f && low == 0f, "lids: a calm face is the stock face without resting lids", null);
        i = Calm; i.rest = 0.5f;
        LidState.Target(i, out up, out low);
        i.stress = 1f;
        float up2, low2;
        LidState.Target(i, out up2, out low2);
        check(up > 0.2f && up2 == 0f, "lids: resting lids go up in fear", up + " " + up2);

        s = new LidState(1);
        s.Update(Calm, float.NaN);
        s.Update(Calm, 0f);
        i = Calm; i.stress = float.NaN; i.gStrain = float.NaN; i.rest = float.NaN; i.screamW = float.NaN;
        LidState.Target(i, out up, out low);
        check(up == 0f && low == 0f, "lids: no number is no pose", up + " " + low);
        i = Calm; i.stupidity = 0.9f;
        s = new LidState(3);
        s.Blink();
        for (int k = 0; k < 3; k++) s.Update(i, 0.02f);
        check(s.Up(0) > s.Up(1), "lids: a dim kerbal blinks one eye after the other", s.Up(0) + " " + s.Up(1));
    }
}
