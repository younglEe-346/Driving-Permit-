"""Calm lo-fi jazz bed for the demo video, made from scratch (numpy, no samples):
Rhodes-style electric piano, walking upright bass, brushes and ride, a few vibraphone phrases, room reverb.
usage: python jazz.py out.wav"""
import sys, wave
import numpy as np

SR = 44100
BPM = 82
BEAT = 60 / BPM
BAR = 4 * BEAT
rng = np.random.default_rng(11)

def hz(n): return 440.0 * 2 ** ((n - 69) / 12)

# ii-V-I-vi in F, then IV-iii-ii-V (one chord a bar); 8-bar phrase, played 8 times
PROG = [("Gm9", 55, [58, 62, 65, 69]), ("C13", 48, [58, 62, 64, 69]), ("Fmaj9", 53, [57, 60, 64, 67]), ("Dm9", 50, [57, 60, 64, 65]),
        ("Bbmaj9", 46, [57, 60, 62, 65]), ("Am7", 45, [55, 60, 64, 67]), ("Gm9", 55, [58, 62, 65, 69]), ("C7b9", 48, [58, 61, 64, 67])]
PHRASES = 8
N = int((len(PROG) * PHRASES * BAR + 3) * SR)
L = np.zeros(N); R = np.zeros(N)

def add(sig, at, pan=0.0, gain=1.0):
    i = int(at * SR)
    if i >= N: return
    s = sig[: N - i] * gain
    L[i:i + len(s)] += s * np.sqrt(0.5 * (1 - pan)); R[i:i + len(s)] += s * np.sqrt(0.5 * (1 + pan))

def rhodes(n, dur, vel=1.0):
    t = np.arange(int((dur + 1.2) * SR)) / SR
    f = hz(n)
    idx = 1.6 * vel * np.exp(-t * 3.5)                                   # bark fades fast: warm sustain
    car = np.sin(2 * np.pi * f * t + idx * np.sin(2 * np.pi * f * t))
    tine = 0.18 * vel * np.sin(2 * np.pi * f * 7.0 * t) * np.exp(-t * 28)
    env = np.minimum(1, t / 0.004) * np.exp(-t * 0.9)
    rel = np.clip(1 - (t - dur) / 0.35, 0, 1)                          # key up
    trem = 1 + 0.12 * np.sin(2 * np.pi * 4.6 * t)
    return (car + tine) * env * rel * trem * vel

def bass(n, dur):
    t = np.arange(int((dur + 0.15) * SR)) / SR
    f = hz(n)
    s = np.sin(2 * np.pi * f * t) + 0.35 * np.sin(4 * np.pi * f * t) * np.exp(-t * 8) + 0.12 * np.sin(6 * np.pi * f * t) * np.exp(-t * 14)
    env = np.minimum(1, t / 0.008) * np.exp(-t * 2.2) * np.clip(1 - (t - dur) / 0.12, 0, 1)
    return s * env

def vibes(n, dur):
    t = np.arange(int((dur + 1.5) * SR)) / SR
    f = hz(n)
    s = np.sin(2 * np.pi * f * t) + 0.25 * np.sin(2 * np.pi * f * 4 * t) * np.exp(-t * 6)
    return s * np.minimum(1, t / 0.003) * np.exp(-t * 1.6) * (1 + 0.25 * np.sin(2 * np.pi * 5.5 * t))

def noise_hit(dur, decay, cut_lo, cut_hi):
    n = int(dur * SR)
    w = rng.standard_normal(n)
    spec = np.fft.rfft(w); fr = np.fft.rfftfreq(n, 1 / SR)
    spec[(fr < cut_lo) | (fr > cut_hi)] = 0
    s = np.fft.irfft(spec, n)
    t = np.arange(n) / SR
    return s / (np.abs(s).max() + 1e-9) * np.exp(-t * decay)

def ride():
    n = int(1.2 * SR); t = np.arange(n) / SR
    metal = sum(np.sin(2 * np.pi * f * t + rng.uniform(0, 6)) for f in (3120, 4470, 5310, 6920, 8150)) / 5
    return (0.6 * metal * np.exp(-t * 4) + 0.5 * noise_hit(1.2, 5, 5000, 14000)) * np.minimum(1, t / 0.001)

def brush(): return noise_hit(0.35, 9, 1500, 9000) * np.minimum(1, np.arange(int(0.35 * SR)) / SR / 0.02)

def kick():
    t = np.arange(int(0.4 * SR)) / SR
    f = 55 + 60 * np.exp(-t * 30)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 9)

RIDE, BRUSH, KICK = ride(), brush(), kick()
sw = BEAT * 2 / 3                                                       # swung eighth: the "and" lands late

for p in range(PHRASES):
    for b, (name, root, voicing) in enumerate(PROG):
        t0 = (p * len(PROG) + b) * BAR + 1.0
        nxt = PROG[(b + 1) % len(PROG)][1]
        # walking bass: root, chord tone, chord tone, chromatic approach to the next root
        tones = [root, root + rng.choice([3, 4, 7]), root + 7 if rng.random() < .6 else root + 10, nxt + rng.choice([-1, 1])]
        for k, n in enumerate(tones):
            n = n - 12 if n > 52 else n
            add(bass(n, BEAT * 0.92), t0 + k * BEAT, -0.1, 0.30 * (1.0 if k == 0 else 0.85))
        # comping: on 1, or anticipated on the "and" of 4 before, sometimes a second stab on the "and" of 2
        at = t0 if rng.random() < 0.6 else t0 - BEAT + sw
        hold = BEAT * rng.choice([1.5, 2.5, 3.5])
        for j, n in enumerate(voicing):
            add(rhodes(n, hold, 0.8), at + j * 0.012, 0.25 - 0.15 * j, 0.21)
        if rng.random() < 0.45:
            for j, n in enumerate(voicing[1:]):
                add(rhodes(n, BEAT * 0.6, 0.55), t0 + BEAT + sw + j * 0.01, 0.2, 0.12)
        # drums: ride swing pattern, brushes on 2 and 4, a soft kick (the intro phrase is piano and bass only)
        if p > 0:
            for k in range(4):
                add(RIDE, t0 + k * BEAT, 0.35, 0.10 if k % 2 == 0 else 0.08)
                if k % 2 == 1: add(RIDE, t0 + k * BEAT + sw, 0.35, 0.06)
                if k % 2 == 1: add(BRUSH, t0 + k * BEAT, -0.3, 0.10)
            add(KICK, t0, 0, 0.30); add(KICK, t0 + 2 * BEAT, 0, 0.18)
        # vibraphone answers in phrases 2, 4, 6: a few notes from the chord, laid back
        if p in (2, 4, 6) and b % 2 == 0:
            notes = sorted(voicing)[1:] + [voicing[0] + 12]
            for k in range(rng.integers(2, 5)):
                n = int(rng.choice(notes)) + 12
                add(vibes(n, BEAT), t0 + (k * 0.5 + 1) * BEAT + (sw - BEAT / 2 if k % 2 else 0), -0.4, 0.10)

# room reverb (exponential noise tail), soft vinyl hiss, gentle warmth
n_ir = int(2.0 * SR); t = np.arange(n_ir) / SR
for ch, seed in ((0, 1), (1, 2)):
    ir = np.random.default_rng(seed).standard_normal(n_ir) * np.exp(-t * 3.2); ir[0] = 0
    x = (L, R)[ch]
    m = 1 << int(np.ceil(np.log2(len(x) + n_ir)))
    wet = np.fft.irfft(np.fft.rfft(x, m) * np.fft.rfft(ir, m), m)[: len(x)]
    wet *= 0.22 * np.abs(x).max() / (np.abs(wet).max() + 1e-9)
    x += wet
hiss = rng.standard_normal(N) * 0.002
L += hiss; R += np.roll(hiss, 999)
peak = max(np.abs(L).max(), np.abs(R).max())
fade = np.ones(N); fl = int(2 * SR); fade[-fl:] = np.linspace(1, 0, fl); fade[:int(0.5 * SR)] = np.linspace(0, 1, int(0.5 * SR))
st = np.stack([L, R], 1) / peak * 0.85 * fade[:, None]
pcm = (np.tanh(st * 1.1) / np.tanh(1.1) * 32767).astype("<i2")
with wave.open(sys.argv[1], "wb") as w:
    w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
print(sys.argv[1], round(N / SR, 1), "s")
