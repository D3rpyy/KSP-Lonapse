#!/usr/bin/env python3
"""Builds the screams, gasps and whimpers of the crew: Sounds/screams/<kind>_<m|f>/screams_<kind>_<m|f>_000.ogg and up.

Piper reads a scream as a word, so these come from CC0 recordings in audio/sfx_sources/screams/ (see CREDITS.md).
The screams are all of men. A recorded woman sounded like a screech, so the women get the same recordings at a higher pitch.
Every scream gives nine versions for each. They get the Kerbal pitch here, like the Piper lines get it in the game. The pitch of
the kerbal and the radio sound come on top while it plays, so the clips themselves are dry.
The fall and the impact are held: one scream that goes on until the game stops it.

Usage: python3 -I audio/build_screams.py [--out DIR]
Writes to audio/build/Sounds/screams by default. Needs an ffmpeg with the rubberband filter.
"""
import argparse
import math
import operator
import random
import shutil
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))   # python3 -I does not put the script folder on the path
import build_clips as bc   # noqa: E402
import build_lonapse as bl   # noqa: E402

SR = bl.SR
SOURCES = HERE / "sfx_sources" / "screams"
# file, semitones up for the men and the women. Chosen by ear, the second recording is a lot lower than the first.
RECORDINGS = [("416536__tonsil5__male_scream_2.wav", {"m": 6.0, "f": 8.0}),
              ("345455__artmasterrich__male_fall_death_01.wav", {"m": 8.0, "f": 10.0})]
# Where a recording can be held, in s after trim(): the scream plays up to the second number and then goes on with pieces from
# between the two. After that the pitch in Hz at some moments, to take the slide out of those pieces. None is a rough scream
# without a clear pitch. So little of that sounds like a loop, so there everything between the two comes back, see mixed().
HOLD = {"416536__tonsil5__male_scream_2.wav": (0.15, 1.33, None),
        "345455__artmasterrich__male_fall_death_01.wav": (0.35, 0.90, [(0.35, 334), (0.45, 315), (0.55, 298), (0.65, 290), (0.90, 276)])}
# The rough scream turns into a screech when it is held at its normal pitch, and at -3 it is no Kerbal anymore. Chosen by ear.
HELD_PITCH = {"416536__tonsil5__male_scream_2.wav": {"m": 0.0, "f": 2.0}}
# Speed and semitones of the copies that mixed() takes its pieces from
TAKES = [(1.0, 0.0), (0.8, -0.8), (0.65, 0.7), (0.5, -0.3), (0.57, 1.2)]
FALL_S, IMPACT_S = 10.0, 3.0   # s in the game. The crash or the rescue ends them earlier
# All of them keep the length they have at 7 semitones, so a higher one does not get shorter.
LENGTH_ST = 7.0
# kind, file, parts in s (None is all of it), then semitones up and the length for the men and the women.
# The men have no recorded gasps, so they get the ones of the woman, lower. The gasp at 3.7 s is left out, it has a word in it.
SMALL = [("gasp", "346213__floydp__women-gasping.wav", [(0.38, 1.25), (2.41, 3.03), (6.16, 7.12), (8.03, 8.71)],
          {"m": (3.0, 1.0), "f": (6.0, 3.0)}),
         ("whimper", "318077__drkvixn91__whimper_gasp_1_male.wav", None, {"m": (3.0, 7.0)}),
         ("whimper", "318078__drkvixn91__whimper_gasp_1_female.wav", None, {"f": (3.0, 3.0)})]
# When each version plays is decided by ScreamRules in src/Kerbals/ScreamRules.cs.
KINDS = {"yelp": ["yelp"], "spin": ["shaky", "crack"], "fall": ["held", "held_falling", "held_rising"],
         "impact": ["impact", "impact_higher", "impact_rising"]}


def rubberband(x, options):
    return bl.ffmpeg_f32(x, "rubberband=" + options)


def trim(x):
    """Cuts the quiet ends, 30 dB under the loudest 10 ms."""
    n = SR // 100
    lv = [math.sqrt(sum(v * v for v in x[i:i + n]) / n) for i in range(0, len(x) - n, n)]
    keep = [i for i, v in enumerate(lv) if v > max(lv) * 0.03]
    return x[keep[0] * n:(keep[-1] + 1) * n]


def bend(x, st):
    """Plays x with a moving pitch. st gives the semitones for 0..1 of the clip."""
    n, p, y = len(x), 0.0, []
    for i in range(2 * n):
        if p >= n - 1:
            break
        k = int(p)
        y.append(x[k] + (x[k + 1] - x[k]) * (p - k))
        p += 2 ** (st(min(1.0, i / n)) / 12)
    return y


def fade(x, seconds):
    n, y = min(len(x), int(seconds * SR)), list(x)
    for i in range(n):
        y[len(y) - n + i] *= math.cos(math.pi / 2 * i / n) ** 2
    return y


def shaky(x):
    s = len(x) / SR
    y = bend(x, lambda u: 0.8 * u * math.sin(2 * math.pi * 6.5 * u * s))
    return [v * (1 - 0.45 * i / len(y) * (0.5 + 0.5 * math.sin(2 * math.pi * 7 * i / SR))) for i, v in enumerate(y)]


def flat(x, begin=0):
    """The same loudness everywhere from sample begin on, measured over 60 ms."""
    n = int(0.03 * SR)
    level = []
    for i in range(0, len(x) + 2 * n, n):
        near = x[max(0, min(i, len(x) - n) - n):i + n]
        level.append(math.sqrt(sum(v * v for v in near) / len(near)) + 1e-6)
    k = min(begin // n, len(level) - 1)
    mean = sum(level[k:]) / len(level[k:])
    y = []
    for i, v in enumerate(x):
        l = level[i // n] + (level[i // n + 1] - level[i // n]) * (i % n) / n
        u = 1.0 if begin <= 0 else max(0.0, min(1.0, (i - begin) / (0.1 * SR)))
        y.append(v * (1 - u + u * min(4.0, mean / l)))
    return y


def steady(x, hold):
    """The part of x that can be held, with one loudness and one pitch."""
    a, b, pitches = hold
    part = flat(x[int(a * SR):int(b * SR)])
    if pitches:
        def st(u):
            t = a + u * (b - a)
            for (t0, f0), (t1, f1) in zip(pitches, pitches[1:]):
                if t <= t1:
                    break
            return 12 * math.log2(300 / (f0 + (f1 - f0) * (t - t0) / (t1 - t0)))
        # bend() counts over the output, st over the input. The slide is small, so that hardly matters
        part = bend(part, st)
    return part


def mixed(x, hold, seconds, seed):
    """x, and then other parts of the same scream come back, slower or at another pitch, so no piece follows itself."""
    rnd = random.Random(seed)
    a, b = int(hold[0] * SR), int(hold[1] * SR)
    w, small = int(0.09 * SR), SR // 20
    takes = []
    for tempo, st in TAKES:
        t = x[a:b] if tempo == 1 and st == 0 else rubberband(x[a:b], "tempo=%.3f:pitch=%.5f" % (tempo, 2 ** (st / 12)))
        # half of the loudness differences stay, the loud start has to be louder when it comes back
        takes.append([(u + v) / 2 for u, v in zip(t, flat(t))])
    y = list(x[:int(hold[1] * SR) - small])
    joint = len(y)
    used = {}
    prev, place = 0, 1.0   # the take and where in the recording the last piece ended, 0..1
    while len(y) < seconds * SR:
        end = y[-w::4]
        norm = math.sqrt(sum(v * v for v in end)) + 1e-9
        best = None
        for _ in range(70):
            n = rnd.randrange(len(takes))
            t = takes[n]
            if n == prev:
                continue
            q0 = rnd.randrange(200, len(t) - int(0.45 * SR))
            where = q0 / len(t)
            seen = sum(c for (m, z), c in used.items() if abs(z - where) < 0.12 for c in [c if m == n else 0.4 * c])
            near = max(0.0, 0.25 - abs(where - place))
            for q in range(q0 - 180, q0 + 180, 6):
                part = t[q:q + w:4]
                c = sum(map(operator.mul, end, part)) / (norm * math.sqrt(sum(v * v for v in part)) + 1e-9)
                score = c - 0.35 * seen - near
                if best is None or score > best[0]:
                    best = (score, c, n, q)
        _, fit, n, q = best
        t = takes[n]
        stop = min(len(t), q + w + int(rnd.uniform(0.4, 1.3) * SR))
        used[(n, (q + stop) / 2 / len(t))] = used.get((n, (q + stop) / 2 / len(t)), 0) + 1
        used[(n, q / len(t))] = used.get((n, q / len(t)), 0) + 1
        prev, place = n, stop / len(t)
        for i in range(w):
            u = i / w
            # pieces that do not fit get quieter halfway in a straight fade
            up, down = u, 1 - u
            if fit < 0.5:
                up, down = math.sin(math.pi / 2 * u), math.cos(math.pi / 2 * u)
            y[len(y) - w + i] = y[len(y) - w + i] * down + t[q + i] * up
        y += t[q + w:stop]
    y = [(u + v) / 2 for u, v in zip(y, flat(y, joint))]
    # the pitch wanders to a new place every now and then
    s = len(y) / SR
    way = [0.0, 0.0] + [rnd.uniform(-1.3, 1.3) for _ in range(int(s / 0.7) + 3)]

    def st(u):
        k = u * s / 0.7
        i = int(k)
        f = k - i
        return way[i] + (way[i + 1] - way[i]) * f * f * (3 - 2 * f)
    return bend(y, st)


def held(x, hold, seconds, seed):
    """x, but the scream goes on for this long. It jumps back in the steady part, each time to a place where the wave fits."""
    if not hold[2]:
        return mixed(x, hold, seconds, seed)
    rnd = random.Random(seed)
    part = steady(x, hold)
    w = SR // 25   # 40 ms of crossfade
    y = list(x[:int((hold[0] + hold[1]) / 2 * SR)])
    # the end of the recorded start and the steady part get the same loudness
    tail, lv = y[-2 * w:], math.sqrt(sum(v * v for v in part) / len(part))
    k = math.sqrt(sum(v * v for v in tail) / len(tail)) / lv
    part = [v * k for v in part]
    last, joint = [], len(y)
    energy = [0.0]
    for v in part:
        energy.append(energy[-1] + v * v)
    while len(y) < seconds * SR:
        end = y[-w::3]
        best = None
        for q in range(0, len(part) // 2, 2):
            if any(abs(q - o) < SR // 30 for o in last):
                continue
            c = sum(map(operator.mul, end, part[q:q + w:3])) / math.sqrt(energy[q + w] - energy[q] + 1e-9)
            if best is None or c > best[0]:
                best = (c, q)
        q = best[1]
        last = (last + [q])[-3:]
        stop = rnd.randrange(q + (len(part) - q) * 2 // 3, len(part))
        for i in range(w):
            u = i / w
            y[len(y) - w + i] = y[len(y) - w + i] * (1 - u) + part[q + i] * u
        y += part[q + w:stop]
    y = flat(y, joint)
    # a voice is never completely steady
    p = [rnd.uniform(0, 6.28) for _ in range(5)]
    s = len(y) / SR
    y = bend(y, lambda u: min(1, u * s) * (0.45 * math.sin(2.3 * u * s + p[0]) + 0.3 * math.sin(5.1 * u * s + p[1]) + 0.12 * math.sin(35 * u * s + p[2])))
    return [v * (1 + 0.12 * math.sin(3.1 * i / SR + p[3]) + 0.07 * math.sin(8.3 * i / SR + p[4])) for i, v in enumerate(y)]


def version(x, name, hold=None, seed=0, pitch=0.0):
    longer = 2 ** (pitch / 12)   # the pitch makes a clip shorter by this much
    yelp = fade(x[:int(len(x) * 0.38)], 0.09)
    return {
        "original": lambda: x,
        "yelp": lambda: yelp,
        "held": lambda: fade(held(x, hold, FALL_S * longer, seed), 0.5),
        "held_falling": lambda: fade(bend(held(x, hold, FALL_S * longer, seed), lambda u: 1 - 3 * u), 0.5),
        "held_rising": lambda: fade(bend(held(x, hold, FALL_S * longer, seed), lambda u: -1.5 + 4 * u), 0.5),
        "shaky": lambda: shaky(x),
        "crack": lambda: bend(x, lambda u: 4.5 if 0.42 < u < 0.56 else -1.0 if u >= 0.56 else 0.0),
        "impact": lambda: fade(held(x, hold, IMPACT_S * longer, seed), 0.3),
        "impact_higher": lambda: rubberband(fade(held(x, hold, IMPACT_S * longer, seed), 0.3), "pitch=%.5f:formant=preserved" % 2 ** (3 / 12)),
        "impact_rising": lambda: fade(bend(held(x, hold, IMPACT_S * longer, seed), lambda u: -1 + 4 * u), 0.3),
    }[name]()


def render(job):
    x, pitch, length, name, path, hold = job
    y = list(version(x, name, hold, path.name, pitch))
    # a held scream has the right length already, and the stretch makes holes in it
    longer = 0 if name.startswith(("held", "impact")) else length - pitch
    if longer:
        y = rubberband(y, "tempo=%.5f" % 2 ** (longer / 12))
    y = bl.ffmpeg_f32(y, "asetrate=%d,aresample=%d" % (round(SR * 2 ** (pitch / 12)), SR))
    y = bl.shape(y)
    bl.encode_ogg(y, path)
    return "%-52s %-17s %.2f s  %.1f dB" % (path.relative_to(path.parents[1]), name, len(y) / SR, bl.gated_rms_db(y))


def main():
    ap = argparse.ArgumentParser(description="Build the screams of the crew.")
    ap.add_argument("--out", type=Path, default=bc.SOUNDS / "screams", help="default audio/build/Sounds/screams")
    out = ap.parse_args().out
    jobs, count = [], {}
    for file, pitches in RECORDINGS:
        if not (SOURCES / file).is_file():
            bc.die("missing source %s" % (SOURCES / file))
        x = trim(list(bc.ffmpeg_raw(["-i", str(SOURCES / file)])))
        for gender, pitch in pitches.items():
            for kind, names in KINDS.items():
                for name in names:
                    st = HELD_PITCH.get(file, pitches)[gender] if name.startswith(("held", "impact")) else pitch
                    folder = "%s_%s" % (kind, gender)
                    i = count[folder] = count.get(folder, -1) + 1
                    jobs.append((x, st, LENGTH_ST, name, (folder, "screams_%s_%03d.ogg" % (folder, i)), HOLD[file]))
    for kind, file, parts, pitches in SMALL:
        if not (SOURCES / file).is_file():
            bc.die("missing source %s" % (SOURCES / file))
        x = list(bc.ffmpeg_raw(["-i", str(SOURCES / file)]))
        for a, b in parts or [(0, len(x) / SR)]:
            for gender, (pitch, length) in pitches.items():
                folder = "%s_%s" % (kind, gender)
                i = count[folder] = count.get(folder, -1) + 1
                jobs.append((x[int(a * SR):int(b * SR)], pitch, length, "original", (folder, "screams_%s_%03d.ogg" % (folder, i)), None))
    # into a new folder first, so a failed build leaves the old clips alone
    out.parent.mkdir(parents=True, exist_ok=True)
    tmp = Path(tempfile.mkdtemp(prefix="screams.", dir=out.parent))
    try:
        with ThreadPoolExecutor(4) as pool:
            for line in pool.map(render, [(x, st, ln, n, tmp / p[0] / p[1], h) for x, st, ln, n, p, h in jobs]):
                bc.log(line)
        if out.exists():
            shutil.rmtree(out)
        tmp.rename(out)
        out.chmod(0o755)
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    bc.log("Built %d clips in %s" % (len(jobs), out))


if __name__ == "__main__":
    main()
