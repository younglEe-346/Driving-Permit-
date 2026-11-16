"""Generates the car's looping sound clips (pure Python, no packages needed).

    python Tools/gen_car_audio.py

Writes, into Assets/Audio:
  engine_idle.wav   2 s loop, a 4-cylinder engine at 1500 rpm, soft (no throttle)
  engine_load.wav   2 s loop, same engine at 1500 rpm, harsher (throttle pressed)
  tyre_squeal.wav   1 s loop, tyre squeal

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


def squeal(seconds, seed):
    rng = random.Random(seed)
    n = int(SR * seconds)
    f0, dev, vib = 1100.0, 35.0, 6.0          # whole numbers of cycles per second: loops cleanly
    hiss = loop_noise(n, rng, 2500.0, highpass=True)
    out = []
    for i in range(n):
        t = i / SR
        phase = 2.0 * math.pi * f0 * t - (dev / vib) * math.cos(2.0 * math.pi * vib * t)
        flutter = 1.0 + 0.15 * math.sin(2.0 * math.pi * 11.0 * t)
        s = math.sin(phase) + 0.3 * math.sin(2.0 * phase + 0.7) + 0.12 * math.sin(3.0 * phase + 1.9)
        out.append(math.tanh(1.4 * (s * flutter + 0.35 * hiss[i])))
    return out


if __name__ == "__main__":
    write_wav("engine_idle.wav", engine(2.0, brightness_hz=380.0, grit=0.0, noise_amount=0.25, seed=1))
    write_wav("engine_load.wav", engine(2.0, brightness_hz=900.0, grit=1.8, noise_amount=0.45, seed=2))
    write_wav("tyre_squeal.wav", squeal(1.0, seed=3), level=0.7)
