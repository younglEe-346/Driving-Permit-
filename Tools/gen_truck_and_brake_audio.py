"""Truck engine and brake sounds, synthesised from how the real things make sound
(pure Python, no packages):

    python Tools/gen_truck_and_brake_audio.py            all clips
    python Tools/gen_truck_and_brake_audio.py truck      only the truck engine clips
    python Tools/gen_truck_and_brake_audio.py brakes     only the brake clips

Writes, into Assets/Audio:

Truck (6-cylinder diesel, 4-stroke: 3 firings per turn, so 40 Hz at 800 rpm)
  truck_idle.wav / truck_load.wav            recorded at  800 rpm (off / on the throttle)
  truck_idle_high.wav / truck_load_high.wav  recorded at 1600 rpm
      CarAudio cross-fades the two pairs by rpm, so no clip is pitched more than about 30 %:
      pitching one clip from 650 to 2100 rpm is what made the old truck sound like a toy.
      Each firing is a pressure pulse (short raised cosine, sharper under load) through the
      exhaust: a muffler boom (~55 Hz), the pipe (~125 / 260 Hz) and a little higher ring. Each
      cylinder is slightly different (amplitude and timing), so the six firings make the slow
      "lope" of a big diesel. The diesel knock (combustion "clatter") is a short click on the
      block (1.6 / 3 kHz), louder at idle-ish and under load. Under load an intake roar is added.
  truck_turbo.wav       turbo whistle (3.2 kHz), CarAudio pitches it with the boost

Brakes
  brake_squeal.wav      pads singing on a disc: 2.9 kHz tone with harmonics, wobble (stick-slip)
  abs_buzz.wav          hydraulic ABS: pump motor grind + valve ticks, 15 pulses per second
  abs_air.wav           air ABS (truck): modulator valves venting, about 7 chuffs per second
  air_release.wav       brake valve exhaust when the truck's brake pedal comes up ("tsss")
  air_park.wav          truck parking brake set ("chk-PSSHHT")
  air_unpark.wav        truck parking brake released (spring brakes charging, soft hiss)
  handbrake_ratchet.wav car handbrake pulled (ratchet clicks, then the lever stops)
  handbrake_release.wav car handbrake released (button click, lever down)

Loops repeat exactly (every pulse that runs past the end is wrapped to the start, filters are
run for two loop lengths first and only the third is kept), so they never click.
Engine clips are levelled by loudness (RMS), not peak, so the four truck clips match.
"""
import math
import os
import random
import struct
import sys
import wave

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Audio")
SR_LOW = 22050      # engine rumble: nothing useful above 8 kHz
SR_HIGH = 44100     # hiss, squeal, clicks: keep the top end


# ---------------------------------------------------------------- output

def soft_limit(x, knee=0.7):
    """Leaves everything under the knee alone and rounds the few peaks above it off below 0.95."""
    a = abs(x)
    if a <= knee:
        return x
    return math.copysign(knee + 0.25 * math.tanh((a - knee) / 0.25), x)


def write_wav(name, samples, sr, peak=None, rms=None):
    """Levels to a target RMS (rare peaks rounded off by soft_limit) or to a peak, writes 16-bit mono."""
    p = max(abs(s) for s in samples) or 1.0
    if rms is not None:
        r = math.sqrt(sum(s * s for s in samples) / len(samples)) or 1.0
        k = rms / r
        samples = [soft_limit(s * k) for s in samples]
        k = 1.0
    else:
        k = (peak or 0.85) / p
    frames = bytearray()
    for s in samples:
        frames += struct.pack("<h", int(max(-1.0, min(1.0, s * k)) * 32767))
    path = os.path.normpath(os.path.join(OUT, name))
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(sr)
        w.writeframes(bytes(frames))
    print(f"wrote {name:24s} {len(samples) / sr:5.2f} s  {sr} Hz")


# ---------------------------------------------------------------- building blocks

class Biquad:
    """RBJ filters. kind: 'bp' (0 dB peak band-pass), 'lp', 'hp'."""

    def __init__(self, sr, kind, f, q):
        self.sr, self.kind = sr, kind
        self.x1 = self.x2 = self.y1 = self.y2 = 0.0
        self.tune(f, q)

    def tune(self, f, q):
        w = 2.0 * math.pi * min(f, 0.45 * self.sr) / self.sr
        c, alpha = math.cos(w), math.sin(w) / (2.0 * q)
        if self.kind == "bp":
            b0, b1, b2 = alpha, 0.0, -alpha
        elif self.kind == "lp":
            b0, b1, b2 = (1 - c) / 2, 1 - c, (1 - c) / 2
        else:
            b0, b1, b2 = (1 + c) / 2, -(1 + c), (1 + c) / 2
        a0 = 1 + alpha
        self.b0, self.b1, self.b2 = b0 / a0, b1 / a0, b2 / a0
        self.a1, self.a2 = -2 * c / a0, (1 - alpha) / a0

    def __call__(self, x):
        y = self.b0 * x + self.b1 * self.x1 + self.b2 * self.x2 - self.a1 * self.y1 - self.a2 * self.y2
        self.x2, self.x1 = self.x1, x
        self.y2, self.y1 = self.y1, y
        return y


def periodic(n, fn, passes=3):
    """Runs fn(i mod n) -> sample through stateful filters for `passes` loop lengths and keeps the
    last: the filters have reached their steady state, so the kept loop joins itself exactly."""
    out = [0.0] * n
    for i in range(n * passes):
        y = fn(i % n)
        if i >= n * (passes - 1):
            out[i - n * (passes - 1)] = y
    return out


def wander(n, rng, rate_hz, sr, smooth_hz):
    """Smooth random curve in about -1..1, periodic over n (targets wrap round)."""
    step = max(1, int(sr / rate_hz))
    count = max(1, n // step)
    targets = [rng.uniform(-1.0, 1.0) for _ in range(count)]
    a = math.exp(-2.0 * math.pi * smooth_hz / sr)
    y = 0.0

    def fn(i):
        nonlocal y
        y = (1 - a) * targets[min(i // step, count - 1)] + a * y
        return y
    return periodic(n, fn, passes=2)


def crossfade_loop(raw, n):
    """raw has n + fade samples: fold the tail onto the head (equal power) so the loop is seamless."""
    fade = len(raw) - n
    out = raw[:n]
    for i in range(fade):
        t = i / fade
        out[i] = raw[i] * math.sqrt(t) + raw[n + i] * math.sqrt(1.0 - t)
    return out


def add_click(buf, at, sr, freqs, taus, gains, wrap=True):
    """A struck metal part: damped sines starting at sample `at`."""
    n = len(buf)
    length = int(sr * max(taus) * 6)
    for j in range(length):
        t = j / sr
        s = 0.0
        for f, tau, g in zip(freqs, taus, gains):
            s += g * math.exp(-t / tau) * math.sin(2 * math.pi * f * t)
        k = at + j
        if wrap:
            buf[k % n] += s
        elif k < n:
            buf[k] += s


def envelope_hiss(n, sr, rng, env, bands, sweep=None):
    """Noise through band-passes [(f, q, gain)], loudness env(t); sweep(t) scales the band centres
    (air pressure falling = pitch of the hiss falling)."""
    filters = [Biquad(sr, "bp", f, q) for f, q, _ in bands]
    out = []
    for i in range(n):
        t = i / sr
        if sweep is not None and i % 64 == 0:
            k = sweep(t)
            for flt, (f, q, _) in zip(filters, bands):
                flt.tune(f * k, q)
        x = rng.uniform(-1.0, 1.0)
        s = sum(g * flt(x) for flt, (_, _, g) in zip(filters, bands))
        out.append(s * env(t))
    return out


def fade_out(samples, sr, seconds):
    n = len(samples)
    m = int(sr * seconds)
    for i in range(m):
        samples[n - 1 - i] *= (i / m) ** 2
    return samples


# ---------------------------------------------------------------- truck engine

def diesel6(rpm, load, seed, target_seconds=2.4):
    """One loop of a 6-cylinder 4-stroke diesel at `rpm`, `load` 0 (coasting) .. 1 (pulling)."""
    sr = SR_LOW
    rng = random.Random(seed)
    cycle_hz = rpm / 120.0                       # one 4-stroke cycle = 2 turns
    cycles = max(1, round(target_seconds * cycle_hz))
    n = round(cycles * sr / cycle_hz)
    firings = cycles * 6
    interval = n / firings                        # samples between firings

    cyl_amp = [1.0 + 0.13 * rng.gauss(0, 1) for _ in range(6)]
    cyl_shift = [0.012 * rng.gauss(0, 1) for _ in range(6)]      # timing, fraction of an interval

    pulse = [0.0] * n        # exhaust pressure
    knock = [0.0] * n        # combustion clatter on the block
    width = (0.0026 - 0.001 * load) * sr          # pulse length: sharper when pulling
    knock_level = 0.42 + 0.2 * load
    for k in range(firings):
        c = k % 6
        amp = cyl_amp[c] * (1.0 + (0.03 + 0.05 * load) * rng.gauss(0, 1))
        start = (k + cyl_shift[c]) * interval
        i0 = int(math.floor(start))
        frac = start - i0
        # raised cosine push, then a smaller, longer suction (no DC left in the pipe)
        w = int(width) + 2
        for j in range(w):
            t = (j - frac) / width
            if 0.0 <= t <= 1.0:
                pulse[(i0 + j) % n] += amp * math.sin(math.pi * t) ** 2
        w2 = int(width * 3.0) + 2
        for j in range(w2):
            t = (j - frac) / (width * 3.0)
            if 0.0 <= t <= 1.0:
                pulse[(i0 + int(width) + j) % n] -= amp / 3.0 * math.sin(math.pi * t) ** 2
        # diesel knock: a sharp noise tick, decaying in about a millisecond
        ka = knock_level * amp * (0.7 + 0.6 * rng.random())
        for j in range(int(0.006 * sr)):
            knock[(i0 + j) % n] += ka * rng.uniform(-1, 1) * math.exp(-j / (0.0012 * sr))

    # intake roar under load: noise that breathes with the firings
    intake_noise = [rng.uniform(-1, 1) for _ in range(n)]

    boom = Biquad(sr, "bp", 55.0, 1.8)
    pipe = Biquad(sr, "bp", 125.0, 2.4)
    pipe2 = Biquad(sr, "bp", 262.0, 3.0)
    ring = Biquad(sr, "bp", 540.0, 3.2)
    shell = Biquad(sr, "bp", 910.0, 2.2)          # muffler shell / cab panels rattling
    thump = Biquad(sr, "lp", 380.0, 0.7)
    sub = Biquad(sr, "hp", 34.0, 0.7)             # nothing below the idle firing tone
    block1 = Biquad(sr, "bp", 1600.0, 1.3)
    block2 = Biquad(sr, "bp", 3050.0, 1.6)
    intake = Biquad(sr, "bp", 950.0, 0.8)
    final = Biquad(sr, "lp", 5200.0, 0.7)
    firing_w = 2 * math.pi / interval

    def sample(i):
        p = pulse[i]
        rumble = (0.8 * boom(p) + 0.9 * pipe(p) + 0.75 * pipe2(p) + (0.4 + 0.25 * load) * ring(p)
                  + (0.18 + 0.15 * load) * shell(p) + 0.25 * thump(p))
        clatter = 0.9 * block1(knock[i]) + 0.55 * block2(knock[i])
        breath = 0.6 + 0.4 * math.cos(firing_w * i)
        roar = (0.02 + 0.07 * load) * intake(intake_noise[i]) * breath
        s = rumble + clatter + roar
        return final(sub(math.tanh(1.1 * s) / 1.1))

    return periodic(n, sample)


def turbo_whistle(seed, seconds=2.0):
    sr = SR_HIGH
    rng = random.Random(seed)
    n = int(sr * seconds)
    total = n + n // 5
    wob = wander(total, rng, 5.0, sr, 4.0)
    air = Biquad(sr, "bp", 3200.0, 7.0)
    out, ph = [], 0.0
    for i in range(total):
        f = 3200.0 * (1.0 + 0.006 * wob[i])
        ph += 2 * math.pi * f / sr
        s = math.sin(ph) + 0.08 * math.sin(2 * ph) + 0.9 * air(rng.uniform(-1, 1))
        out.append(s)
    return crossfade_loop(out, n)


# ---------------------------------------------------------------- brakes

def squeal(seed, seconds=1.6):
    """Disc squeal: the pad sticks and slips, the disc rings at one mode (here 2.9 kHz) with a few
    harmonics; loudness flutters and the pitch wobbles a little with the stick-slip."""
    sr = SR_HIGH
    rng = random.Random(seed)
    n = int(sr * seconds)
    total = n + n // 5
    flutter = wander(total, rng, 9.0, sr, 14.0)
    wobble = wander(total, rng, 6.0, sr, 6.0)
    grit = Biquad(sr, "bp", 2900.0, 4.0)
    out, ph = [], 0.0
    for i in range(total):
        f = 2900.0 * (1.0 + 0.0035 * wobble[i])
        ph += 2 * math.pi * f / sr
        tone = math.sin(ph) + 0.17 * math.sin(2 * ph + 0.4) + 0.05 * math.sin(3 * ph + 1.1)
        amp = 0.78 + 0.22 * flutter[i]
        out.append(amp * tone + 0.05 * grit(rng.uniform(-1, 1)))
    return crossfade_loop(out, n)


def abs_hydraulic(seed):
    """Hydraulic ABS: the pump motor grinds and the valves tick, 15 times a second."""
    sr = SR_LOW
    rng = random.Random(seed)
    n = sr                                # 1 s: 15 pulses and a 95 Hz motor fit exactly
    pulses = 15
    period = n / pulses
    buf = [0.0] * n
    motor = 95.0
    for i in range(n):
        t = i / sr
        ph = (i % period) / period
        gate = math.exp(-ph * 3.2) * (1 - math.exp(-ph * 60))        # each pulse: hard on, then easing
        saw = sum(math.sin(2 * math.pi * motor * k * t) / k for k in range(1, 11))
        buf[i] += (0.35 + 0.65 * gate) * 0.55 * saw
    grind = [rng.uniform(-1, 1) for _ in range(n)]
    for p in range(pulses):
        at = int(p * period)
        add_click(buf, at, sr, [1400.0, 2300.0], [0.004, 0.0025], [0.9, 0.5])
        for j in range(int(0.04 * sr)):
            buf[(at + j) % n] += 0.8 * grind[(at + j) % n] * math.exp(-j / (0.012 * sr))
    lp = Biquad(sr, "lp", 2600.0, 0.7)
    return periodic(n, lambda i: lp(buf[i]))


def abs_air(seed):
    """Air ABS: the modulator valves vent in quick chuffs."""
    sr = SR_HIGH
    rng = random.Random(seed)
    n = sr
    times = [0.0, 0.135, 0.29, 0.43, 0.575, 0.72, 0.86]           # about 7 a second, a little uneven
    buf = [0.0] * n
    hiss = [rng.uniform(-1, 1) for _ in range(n)]
    for k, t0 in enumerate(times):
        at = int(t0 * sr)
        add_click(buf, at, sr, [1900.0, 3400.0], [0.003, 0.002], [0.6, 0.35])
        g = 0.8 + 0.2 * rng.random()
        for j in range(int(0.16 * sr)):
            t = j / sr
            env = (1 - math.exp(-t / 0.002)) * math.exp(-t / 0.045)
            buf[(at + j) % n] += g * env * hiss[(at + j) % n]
    b1, b2 = Biquad(sr, "bp", 2800.0, 0.9), Biquad(sr, "bp", 5200.0, 1.2)
    return periodic(n, lambda i: 1.2 * b1(buf[i]) + 0.6 * b2(buf[i]))


def air_release(seed):
    sr = SR_HIGH
    rng = random.Random(seed)
    n = int(0.62 * sr)
    env = lambda t: (1 - math.exp(-t / 0.01)) * math.exp(-t / 0.16)
    out = envelope_hiss(n, sr, rng, env, [(5000.0, 0.9, 1.0), (9000.0, 1.2, 0.35)],
                        sweep=lambda t: 1.0 - 0.4 * min(1.0, t / 0.5))
    add_click(out, 0, sr, [2200.0, 4100.0], [0.003, 0.0018], [0.25, 0.12], wrap=False)
    return fade_out(out, sr, 0.12)


def air_park(seed):
    sr = SR_HIGH
    rng = random.Random(seed)
    n = int(1.55 * sr)
    start = int(0.035 * sr)               # "chk", then the blast

    def env(t):
        t -= start / sr
        if t < 0:
            return 0.0
        attack = 1 - math.exp(-t / 0.006)
        return attack * (0.6 * math.exp(-t / 0.5) + 0.4 * math.exp(-t / 0.08))
    out = envelope_hiss(n, sr, rng, env, [(4200.0, 0.7, 1.0), (8500.0, 1.0, 0.4), (700.0, 0.8, 0.35)],
                        sweep=lambda t: 1.0 - 0.5 * min(1.0, t / 1.3))
    add_click(out, 0, sr, [1800.0, 3600.0, 120.0], [0.005, 0.003, 0.02], [0.7, 0.4, 0.5], wrap=False)
    return fade_out(out, sr, 0.3)


def air_unpark(seed):
    sr = SR_HIGH
    rng = random.Random(seed)
    n = int(0.7 * sr)
    env = lambda t: (1 - math.exp(-t / 0.05)) * math.exp(-t / 0.22)
    out = envelope_hiss(n, sr, rng, env, [(2600.0, 0.8, 1.0), (6000.0, 1.0, 0.3)],
                        sweep=lambda t: 0.9 + 0.2 * min(1.0, t / 0.4))
    add_click(out, 0, sr, [1500.0], [0.004], [0.3], wrap=False)
    return fade_out(out, sr, 0.15)


def ratchet(seed):
    """Car handbrake pulled: the pawl clicks over 8 teeth, faster as the lever comes up, then stops."""
    sr = SR_HIGH
    rng = random.Random(seed)
    n = int(0.5 * sr)
    buf = [0.0] * n
    t = 0.02
    for k in range(8):
        g = 0.55 + 0.05 * k + 0.1 * rng.random()
        at = int(t * sr)
        add_click(buf, at, sr, [2600.0, 4300.0, 6900.0], [0.0025, 0.0015, 0.0008], [g, 0.6 * g, 0.3 * g], wrap=False)
        for j in range(int(0.004 * sr)):
            if at + j < n:
                buf[at + j] += 0.25 * g * rng.uniform(-1, 1) * math.exp(-j / (0.0008 * sr))
        t += 0.038 - 0.0017 * k
    add_click(buf, int((t + 0.01) * sr), sr, [180.0, 900.0], [0.025, 0.006], [0.6, 0.3], wrap=False)
    hp = Biquad(sr, "hp", 90.0, 0.7)
    return fade_out([hp(x) for x in buf], sr, 0.05)


def ratchet_release(seed):
    sr = SR_HIGH
    rng = random.Random(seed)
    n = int(0.3 * sr)
    buf = [0.0] * n
    add_click(buf, int(0.01 * sr), sr, [3100.0, 5200.0], [0.002, 0.0012], [0.6, 0.3], wrap=False)
    add_click(buf, int(0.12 * sr), sr, [160.0, 700.0, 2100.0], [0.03, 0.008, 0.002], [0.8, 0.35, 0.2], wrap=False)
    hp = Biquad(sr, "hp", 70.0, 0.7)
    return fade_out([hp(x) for x in buf], sr, 0.05)


# ---------------------------------------------------------------- main

def truck():
    level = 0.3
    write_wav("truck_idle.wav", diesel6(800, 0.0, seed=21), SR_LOW, rms=level)
    write_wav("truck_load.wav", diesel6(800, 1.0, seed=22), SR_LOW, rms=level)
    write_wav("truck_idle_high.wav", diesel6(1600, 0.0, seed=23), SR_LOW, rms=level)
    write_wav("truck_load_high.wav", diesel6(1600, 1.0, seed=24), SR_LOW, rms=level)
    write_wav("truck_turbo.wav", turbo_whistle(25), SR_HIGH, peak=0.7)


def brakes():
    write_wav("brake_squeal.wav", squeal(31), SR_HIGH, peak=0.7)
    write_wav("abs_buzz.wav", abs_hydraulic(32), SR_LOW, peak=0.8)
    write_wav("abs_air.wav", abs_air(33), SR_HIGH, peak=0.8)
    write_wav("air_release.wav", air_release(34), SR_HIGH, peak=0.85)
    write_wav("air_park.wav", air_park(35), SR_HIGH, peak=0.9)
    write_wav("air_unpark.wav", air_unpark(36), SR_HIGH, peak=0.7)
    write_wav("handbrake_ratchet.wav", ratchet(37), SR_HIGH, peak=0.8)
    write_wav("handbrake_release.wav", ratchet_release(38), SR_HIGH, peak=0.7)


if __name__ == "__main__":
    what = sys.argv[1] if len(sys.argv) > 1 else "all"
    if what in ("all", "truck"):
        truck()
    if what in ("all", "brakes"):
        brakes()
