"""Upbeat jazz-hop score for the trailer, made from scratch (numpy). The sections follow the story:
make(path, marks, bars) with marks = bar numbers of the story beats (see trailer.py)."""
import wave
import numpy as np

SR = 44100
BPM = 96
BEAT = 60 / BPM
BAR = 4 * BEAT                     # 2.5 s
SW = BEAT * 2 / 3                  # swung eighth

def hz(n): return 440.0 * 2 ** ((n - 69) / 12)

PROG = [(50, [60, 64, 65, 69]), (46, [57, 60, 62, 65]), (53, [57, 60, 64, 67]), (48, [58, 62, 64, 69])]   # Dm9 Bbmaj9 Fmaj9 C13


def make(path, marks, bars):
    rng = np.random.default_rng(5)
    N = int((bars * BAR + 0.5) * SR)
    L, R = np.zeros(N), np.zeros(N)

    def add(sig, at, pan=0.0, gain=1.0):
        i = int(at * SR)
        if i >= N or i < 0:
            return
        s = sig[: N - i] * gain
        L[i:i + len(s)] += s * np.sqrt(0.5 * (1 - pan)); R[i:i + len(s)] += s * np.sqrt(0.5 * (1 + pan))

    def T(dur): return np.arange(int(dur * SR)) / SR

    def rhodes(n, dur, vel=1.0):
        t = T(dur + 0.8); f = hz(n)
        car = np.sin(2 * np.pi * f * t + 1.8 * vel * np.exp(-t * 3.5) * np.sin(2 * np.pi * f * t))
        env = np.minimum(1, t / 0.004) * np.exp(-t * 0.8) * np.clip(1 - (t - dur) / 0.35, 0, 1)
        return car * env * (1 + 0.1 * np.sin(2 * np.pi * 4.6 * t)) * vel

    def bass(n, dur):
        t = T(dur + 0.1); f = hz(n)
        s = np.sin(2 * np.pi * f * t) + 0.4 * np.sin(4 * np.pi * f * t) * np.exp(-t * 8) + 0.15 * np.sin(6 * np.pi * f * t) * np.exp(-t * 14)
        return s * np.minimum(1, t / 0.006) * np.exp(-t * 2.0) * np.clip(1 - (t - dur) / 0.1, 0, 1)

    def vibes(n, dur):
        t = T(dur + 1.2); f = hz(n)
        s = np.sin(2 * np.pi * f * t) + 0.25 * np.sin(8 * np.pi * f * t) * np.exp(-t * 6)
        return s * np.minimum(1, t / 0.003) * np.exp(-t * 2.2)

    def noise(dur, lo, hi):
        n = int(dur * SR)
        spec = np.fft.rfft(rng.standard_normal(n)); fr = np.fft.rfftfreq(n, 1 / SR)
        spec[(fr < lo) | (fr > hi)] = 0
        s = np.fft.irfft(spec, n)
        return s / (np.abs(s).max() + 1e-9)

    def hit(dur, lo, hi, decay):
        return noise(dur, lo, hi) * np.exp(-T(dur)[: int(dur * SR)] * decay)

    t = T(0.45)
    kick = np.sin(2 * np.pi * np.cumsum(50 + 90 * np.exp(-t * 32)) / SR) * np.exp(-t * 8)
    t = T(0.25)
    snare = 0.8 * hit(0.25, 1200, 9000, 22) + 0.5 * np.sin(2 * np.pi * 190 * t) * np.exp(-t * 28)
    hat = hit(0.12, 7000, 16000, 55)
    crash = hit(2.2, 3000, 15000, 2.2)
    t = T(2.0)
    boom = np.sin(2 * np.pi * np.cumsum(34 + 50 * np.exp(-t * 9)) / SR) * np.exp(-t * 2.4) + 0.25 * hit(2.0, 60, 900, 7)

    def riser(at, dur):
        n = int(dur * SR); x = np.linspace(0, 1, n)
        low, high = noise(dur, 300, 2000), noise(dur, 2000, 12000)
        add((low * (1 - x) + high * x) * x ** 2.5, at, 0, 0.30)

    def whoosh(at):                                   # peaks on the cut
        n = int(0.45 * SR); x = np.linspace(0, 1, n)
        add(noise(0.45, 600, 7000) * np.sin(np.pi * x ** 1.6) ** 2, at - 0.3, 0, 0.17)

    def chord(at, root, voicing, dur, gain, vel=0.85):
        for j, n in enumerate(voicing):
            add(rhodes(n, dur, vel), at + j * 0.014, 0.3 - 0.2 * j, gain)
        add(bass(root - 12 if root > 47 else root, min(dur, 1.6)), at, 0, gain * 1.5)

    title, failed, retry, passed, town, climax, button, logo = (marks[k] for k in
        ("title", "failed", "retry", "passed", "town", "climax", "button", "logo"))

    # hook: a held chord, a ticking clock, a riser into the title
    chord(0.0, 50, [60, 64, 65, 69], title * BAR, 0.14, 0.6)
    for k in range(int(title * 4)):
        add(hat, k * BEAT, 0.3, 0.10 + 0.012 * k); add(kick, k * BEAT, 0, 0.20 if k % 2 == 0 else 0.0)
    riser((title - 1) * BAR, BAR)

    def groove(first, last, drive=False):
        b = first
        while b < last - 1e-6:
            t0 = b * BAR
            beats = int(round(min(1.0, last - b) * 4))
            root, voicing = PROG[int(b - first) % 4]
            nxt = PROG[(int(b - first) + 1) % 4][0]
            line = [root, root + 7, root + 10, nxt - 1]
            for k in range(beats):
                at = t0 + k * BEAT
                n = line[k] - 12 if line[k] > 50 else line[k]
                if drive:
                    add(bass(n, BEAT * 0.45), at, 0, 0.30); add(bass(n + 12, BEAT * 0.4), at + BEAT / 2, 0, 0.18)
                    add(kick, at, 0, 0.52)
                    for q in range(4): add(hat, at + q * BEAT / 4, 0.3, 0.13 if q % 2 == 0 else 0.07)
                else:
                    add(bass(n, BEAT * 0.9), at, -0.1, 0.30)
                    if k in (0, 2): add(kick, at, 0, 0.50)
                    if k == 1: add(kick, at + SW, 0, 0.30)
                    add(hat, at, 0.35, 0.11); add(hat, at + SW, 0.35, 0.07)
                if k in (1, 3): add(snare, at, -0.1, 0.27)
            chord_len = BEAT * 1.5
            for j, n in enumerate(voicing):
                add(rhodes(n, chord_len, 0.9), t0 + j * 0.012, 0.3 - 0.2 * j, 0.15)
                if beats > 2: add(rhodes(n, BEAT * 0.5, 0.6), t0 + BEAT + SW + j * 0.01, 0.25, 0.11)
            # the tune: a short vibraphone call, answered higher the next bar
            top = voicing[-1] + 12
            call = [(0.0, top), (SW, top - 2), (BEAT * 2, voicing[1] + 12)] if int(b - first) % 2 == 0 else \
                   [(BEAT, voicing[2] + 12), (BEAT + SW, top), (BEAT * 3, top + 3)]
            for off, n in call:
                if off < beats * BEAT:
                    add(vibes(n + (12 if drive else 0), 0.25), t0 + off, -0.4, 0.12)
            b += 1

    add(boom, title * BAR, 0, 0.75); add(crash, title * BAR, 0.2, 0.22)
    groove(title, failed)
    # failed: everything stops, one low hit and an unresolved chord
    add(boom, failed * BAR, 0, 0.95)
    chord(failed * BAR, 37, [58, 61, 64, 67], (retry - failed) * BAR * 0.8, 0.10, 0.6)
    # try again: heartbeat, then a snare roll and riser
    for k in range(int(round((passed - retry) * 4))):
        add(kick, retry * BAR + k * BEAT, 0, 0.40)
        add(bass(38, BEAT * 0.5), retry * BAR + k * BEAT, 0, 0.22)
    roll = (passed - 1) * BAR
    for k in range(16):
        add(snare, roll + k * BAR / 16, 0, 0.05 + 0.016 * k)
    riser(roll, BAR)
    add(boom, passed * BAR, 0, 0.80); add(crash, passed * BAR, -0.2, 0.30)
    chord(passed * BAR, 53, [57, 60, 64, 69], (town - passed) * BAR, 0.20)
    for k, n in enumerate((69, 72, 76, 79, 81)):
        add(vibes(n, 0.4), passed * BAR + k * BEAT / 3, -0.3, 0.14)
    add(crash, town * BAR, 0.2, 0.2)
    groove(town, climax)
    riser((climax - 1) * BAR, BAR)
    add(boom, climax * BAR, 0, 0.7)
    groove(climax, button, drive=True)
    # button: silence, one hit, two heartbeats
    add(boom, button * BAR, 0, 0.85)
    for k in (2, 2.35, 4, 4.35):
        add(kick, button * BAR + k * BEAT, 0, 0.35)
    riser(logo * BAR - 0.9, 0.9)
    add(boom, logo * BAR, 0, 0.85); add(crash, logo * BAR, 0, 0.3)
    chord(logo * BAR, 53, [57, 60, 64, 67], (bars - logo) * BAR - 1.0, 0.22)
    for k, n in enumerate((72, 76, 79, 81, 84)):
        add(vibes(n, 0.5), logo * BAR + 0.4 + k * BEAT / 2, -0.3, 0.12)
    for b in marks["whoosh"]:
        whoosh(b * BAR)

    # a small room, warmth, fade at the very end
    t = T(1.4)
    for x, seed in ((L, 1), (R, 2)):
        ir = np.random.default_rng(seed).standard_normal(len(t)) * np.exp(-t * 4.0); ir[0] = 0
        m = 1 << int(np.ceil(np.log2(len(x) + len(ir))))
        wet = np.fft.irfft(np.fft.rfft(x, m) * np.fft.rfft(ir, m), m)[: len(x)]
        x += wet * 0.14 * np.abs(x).max() / (np.abs(wet).max() + 1e-9)
    st = np.stack([L, R], 1)
    st = np.tanh(st / np.abs(st).max() * 1.6) / np.tanh(1.6) * 0.9
    fl = int(1.8 * SR); st[-fl:] *= np.linspace(1, 0, fl)[:, None]
    with wave.open(path, "wb") as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes((st * 32767).astype("<i2").tobytes())
