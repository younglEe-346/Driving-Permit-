"""Generates the car's looping sound clips (pure Python, no packages needed).

    python Tools/gen_car_audio.py

Writes, into Assets/Audio:
  engine_idle.wav   2 s loop, a 4-cylinder engine at 1500 rpm, soft (no throttle)
  engine_load.wav   2 s loop, same engine at 1500 rpm, harsher (throttle pressed)
  tyre_skid.wav     2 s loop, tyre screech (sideways slide): noise through tyre-like resonances
  tyre_scrub.wav    2 s loop, rubber scrub (locked or spinning wheel): low gritty noise
  truck_idle.wav / truck_load.wav   2.4 s loops, 6-cylinder diesel at 1000 rpm (rumble + clatter)
  bike_idle.wav / bike_load.wav     2 s loops, 270-degree twin at 3000 rpm (uneven "potato" beat)

    python Tools/gen_car_audio.py vehicles     writes only the truck and bike clips

Both engine clips are "recorded" at 1500 rpm: CarAudio sets pitch = rpm / 1500.
Every tone repeats a whole number of times in the clip, and the noise is cross-faded
end-to-start, so the loops have no click. 22050 Hz mono 16-bit: about 90 KB per clip.
These are placeholders: swap in real recordings (same names) whenever you like.
"""
import math
import os
import random
import struct
import wave

SR = 22050
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Audio")


def write_wav(name, samples, level=0.85):
    peak = max(abs(s) for s in samples) or 1.0
    k = level / peak
    frames = b"".join(struct.pack("<h", int(max(-1.0, min(1.0, s * k)) * 32767)) for s in samples)
    path = os.path.normpath(os.path.join(OUT, name))
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(frames)
    print("wrote", path, len(samples) / SR, "s")


def loop_noise(n, rng, cutoff_hz, highpass=False):
    """Filtered noise of n samples whose end flows into its start (equal-power cross-fade)."""
    fade = n // 8
    a = math.exp(-2.0 * math.pi * cutoff_hz / SR)
    raw, y = [], 0.0
    for _ in range(n + fade):
        x = rng.uniform(-1.0, 1.0)
        y = (1.0 - a) * x + a * y          # one-pole low-pass
        raw.append(x - y if highpass else y)
    out = raw[:n]
    for i in range(fade):
        t = i / fade
        out[i] = raw[i] * math.sqrt(t) + raw[n + i] * math.sqrt(1.0 - t)
    return out


def engine(seconds, brightness_hz, grit, noise_amount, seed):
    """Sum of harmonics of 25 Hz (half the firing rate of a 4-cylinder at 1500 rpm)."""
    rng = random.Random(seed)
    n = int(SR * seconds)
    base = 25.0
    parts = []
    for k in range(1, 41):
        f = base * k
        amp = (1.6 if k % 2 == 0 else 0.45) / (k ** 0.85) * math.exp(-f / brightness_hz)
        parts.append((2.0 * math.pi * f / SR, amp, rng.uniform(0.0, 2.0 * math.pi)))
    noise = loop_noise(n, rng, 700.0)
    firing = 2.0 * math.pi * 50.0 / SR
    out = []
    for i in range(n):
        s = 0.0
        for w, amp, ph in parts:
            s += amp * math.sin(w * i + ph)
        s += noise_amount * noise[i] * (0.6 + 0.4 * math.sin(firing * i))
        out.append(math.tanh(grit * s) / max(grit, 1e-6) if grit > 0 else s)
    return out


class Biquad:
    """RBJ band-pass (0 dB peak). Coefficients can be retuned while running (no clicks)."""

    def __init__(self):
        self.x1 = self.x2 = self.y1 = self.y2 = 0.0
        self.tune(1000.0, 5.0)

    def tune(self, f, q):
        w = 2.0 * math.pi * f / SR
        alpha = math.sin(w) / (2.0 * q)
        a0 = 1.0 + alpha
        self.b0, self.b2 = alpha / a0, -alpha / a0
        self.a1, self.a2 = -2.0 * math.cos(w) / a0, (1.0 - alpha) / a0

    def __call__(self, x):
        y = self.b0 * x + self.b2 * self.x2 - self.a1 * self.y1 - self.a2 * self.y2
        self.x2, self.x1 = self.x1, x
        self.y2, self.y1 = self.y1, y
        return y


def wander(n, rng, rate_hz, smooth_hz):
    """Smooth random curve in -1..1: new random target rate_hz times a second, low-passed."""
    a = math.exp(-2.0 * math.pi * smooth_hz / SR)
    step = max(1, int(SR / rate_hz))
    out, target, y = [], 0.0, 0.0
    for i in range(n):
        if i % step == 0:
            target = rng.uniform(-1.0, 1.0)
        y = (1.0 - a) * target + a * y
        out.append(y)
    return out


def crossfade_loop(raw, n):
    """raw has n + fade samples: fold the tail onto the head so the loop is seamless."""
    fade = len(raw) - n
    out = raw[:n]
    for i in range(fade):
        t = i / fade
        out[i] = raw[i] * math.sqrt(t) + raw[n + i] * math.sqrt(1.0 - t)
    return out


def skid(seconds, seed):
    """Tyre screech. A real one is rubber stick-slip: broadband bursts ringing the tread and
    carcass at a few resonances (about 0.8-2.5 kHz) that wander as the load changes.
    So: chattering noise -> four tuned band-passes whose pitch drifts a few percent."""
    rng = random.Random(seed)
    n = int(SR * seconds)
    total = n + n // 6
    chatter = wander(total, rng, 38.0, 60.0)        # stick-slip bursts
    drift = wander(total, rng, 3.0, 2.0)             # slow pitch wander
    swell = wander(total, rng, 1.5, 1.0)             # slow loudness wander
    bands = [(820.0, 9.0, 1.0), (1180.0, 11.0, 0.85), (1690.0, 9.0, 0.5), (2550.0, 6.0, 0.22)]
    filters = [Biquad() for _ in bands]
    hp = Biquad()
    hp.tune(3800.0, 0.7)
    raw = []
    for i in range(total):
        if i % 32 == 0:
            k = 1.0 + 0.035 * drift[i]
            for f, (fc, q, _) in zip(filters, bands):
                f.tune(fc * k, q)
        x = rng.uniform(-1.0, 1.0) * (0.55 + 0.45 * abs(chatter[i]) * 2.0)
        s = sum(g * f(x) for f, (_, _, g) in zip(filters, bands))
        s = s * 3.2 + 0.06 * hp(x)
        raw.append(math.tanh(1.3 * s * (0.85 + 0.15 * swell[i])))
    return crossfade_loop(raw, n)


def scrub(seconds, seed):
    """Locked or spinning tyre dragged over asphalt: dull, gritty, mostly below 600 Hz."""
    rng = random.Random(seed)
    n = int(SR * seconds)
    total = n + n // 6
    grain = wander(total, rng, 90.0, 140.0)          # asphalt texture
    body = Biquad()
    body.tune(220.0, 1.2)
    mid = Biquad()
    mid.tune(520.0, 2.0)
    a = math.exp(-2.0 * math.pi * 450.0 / SR)
    lp = 0.0
    raw = []
    for i in range(total):
        x = rng.uniform(-1.0, 1.0)
        lp = (1.0 - a) * x + a * lp
        g = 0.45 + 0.55 * abs(grain[i]) * 1.8
        s = (1.6 * body(x) + 0.9 * mid(x) + 0.5 * lp) * g
        raw.append(math.tanh(1.5 * s))
    return crossfade_loop(raw, n)


def diesel(seconds, brightness_hz, clatter, seed):
    """6-cylinder diesel at 1000 rpm: harmonics of 8.33 Hz (one 4-stroke cycle) with the firing
    order (50 Hz) strongest, plus the diesel "clatter": short bright noise bursts at each firing."""
    rng = random.Random(seed)
    n = int(SR * seconds)
    cycle = 1000.0 / 60.0 / 2.0            # 8.33 Hz: whole number of cycles in 2.4 s
    parts = []
    for k in range(1, 72):
        f = cycle * k
        amp = (1.5 if k % 6 == 0 else 0.35 if k % 3 == 0 else 0.12) / (k ** 0.7) * math.exp(-f / brightness_hz)
        parts.append((2.0 * math.pi * f / SR, amp, rng.uniform(0.0, 2.0 * math.pi)))
    hiss = loop_noise(n, rng, 3000.0, highpass=True)
    period = SR / (cycle * 6.0)            # samples between firings (50 Hz)
    out = []
    for i in range(n):
        s = 0.0
        for w, amp, ph in parts:
            s += amp * math.sin(w * i + ph)
        t_fire = (i % period) / SR          # seconds since the last firing
        s += clatter * hiss[i] * math.exp(-t_fire / 0.0025)
        out.append(math.tanh(1.3 * s))
    return out


def twin(seconds, brightness_hz, grit, seed):
    """Twin-cylinder bike at 3000 rpm, 270-degree crank: two exhaust pulses per 4-stroke cycle
    (25 Hz), 270 and 450 degrees apart, so the beat is uneven. Each pulse rings a pipe resonance."""
    rng = random.Random(seed)
    n = int(SR * seconds)
    cycle = 3000.0 / 60.0 / 2.0            # 25 Hz
    period = SR / cycle
    offsets = (0.0, 0.375 * period)         # 270 / 720
    noise = loop_noise(n, rng, 2500.0)
    pipe = 2.0 * math.pi * 190.0 / SR
    body = 2.0 * math.pi * 95.0 / SR
    decay = 0.012 if brightness_hz < 1000 else 0.009
    out = []
    for i in range(n):
        s = 0.0
        for off in offsets:
            t = ((i - off) % period) / SR
            env = math.exp(-t / decay)
            s += env * (math.sin(pipe * (i - off)) + 0.7 * math.sin(body * (i - off)) + 0.5 * noise[i])
        s += 0.15 * math.sin(2.0 * math.pi * cycle * 2 * i / SR)
        out.append(math.tanh(grit * s) / max(grit, 1e-6) if grit > 0 else s)
    return out


if __name__ == "__main__":
    import sys
    if len(sys.argv) > 1 and sys.argv[1] == "vehicles":
        write_wav("truck_idle.wav", diesel(2.4, brightness_hz=260.0, clatter=0.35, seed=11))
        write_wav("truck_load.wav", diesel(2.4, brightness_hz=520.0, clatter=0.9, seed=12))
        write_wav("bike_idle.wav", twin(2.0, brightness_hz=800.0, grit=1.0, seed=13))
        write_wav("bike_load.wav", twin(2.0, brightness_hz=2000.0, grit=2.4, seed=14))
        sys.exit(0)
    write_wav("engine_idle.wav", engine(2.0, brightness_hz=380.0, grit=0.0, noise_amount=0.25, seed=1))
    write_wav("engine_load.wav", engine(2.0, brightness_hz=900.0, grit=1.8, noise_amount=0.45, seed=2))
    write_wav("tyre_skid.wav", skid(2.0, seed=3), level=0.75)
    write_wav("tyre_scrub.wav", scrub(2.0, seed=4), level=0.75)
