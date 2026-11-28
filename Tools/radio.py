"""Two seamless radio loops made from scratch (plain Python, no samples): City FM (pop) and Chill Wave (lo-fi)."""
import sys, wave, math, random, array

SR = 22050
out = sys.argv[1]
rnd = random.Random(7)
TAU = 2 * math.pi

def note(n):
    return 440.0 * 2 ** ((n - 69) / 12)

def tone(freq, dur, kind='sine', a=0.01, r=0.3, vib=0.0, gain=1.0):
    n = int(dur * SR)
    outl = [0.0] * n
    w0 = TAU * freq / SR
    for i in range(n):
        t = i / SR
        ph = w0 * i + vib * math.sin(TAU * 5 * t)
        if kind == 'sine':
            w = math.sin(ph)
        elif kind == 'saw':
            w = (math.sin(ph) + math.sin(2 * ph) / 2 + math.sin(3 * ph) / 3 + math.sin(4 * ph) / 4 + math.sin(5 * ph) / 5) * 0.6
        elif kind == 'square':
            w = (math.sin(ph) + math.sin(3 * ph) / 3 + math.sin(5 * ph) / 5 + math.sin(7 * ph) / 7) * 0.8
        else:  # epiano
            w = math.sin(ph) + 0.35 * math.sin(2 * ph) * math.exp(-t * 6) + 0.15 * math.sin(3 * ph) * math.exp(-t * 9)
        e = min(1.0, t / a) * math.exp(-t / r)
        outl[i] = w * e * gain
    return outl

def kick(dur=0.35, gain=1.0):
    n = int(dur * SR); x = [0.0] * n; ph = 0.0
    for i in range(n):
        t = i / SR
        ph += TAU * (50 + 90 * math.exp(-t * 30)) / SR
        x[i] = math.sin(ph) * math.exp(-t * 9) * gain
    return x

def snare(dur=0.2, gain=1.0):
    n = int(dur * SR)
    return [((rnd.gauss(0, 1) * 0.6) + math.sin(TAU * 190 * i / SR) * 0.4) * math.exp(-i / SR * 18) * gain for i in range(n)]

def hat(dur=0.06, gain=1.0):
    n = int(dur * SR); prev = 0.0; x = [0.0] * n
    for i in range(n):
        v = rnd.gauss(0, 1)
        x[i] = (v - prev) * math.exp(-i / SR * 60) * 0.35 * gain
        prev = v
    return x

def place(buf, x, at):
    L = len(buf); i0 = int(at * SR) % L
    for k, v in enumerate(x):
        buf[(i0 + k) % L] += v   # wraps round: the loop is seamless

def city_fm():
    bpm = 112; beat = 60 / bpm; bars = 16
    buf = [0.0] * int(bars * 4 * beat * SR)
    prog = [(48, [60, 64, 67]), (43, [59, 62, 67]), (45, [57, 60, 64]), (41, [57, 60, 65])]  # C G Am F
    melody = [72, 74, 76, 79, 76, 74, 72, 74, 76, 76, 74, 72, 71, 72, 74, 72]
    k_ = kick(gain=0.55); s_ = snare(gain=0.35); h_ = hat()
    for bar in range(bars):
        root, chord = prog[bar % 4]
        t0 = bar * 4 * beat
        bass = tone(note(root), beat * 0.9, 'saw', 0.005, 0.25, gain=0.2)
        for b in range(4):
            place(buf, bass, t0 + b * beat)
            place(buf, k_, t0 + b * beat)
            if b % 2 == 1: place(buf, s_, t0 + b * beat)
            for h in range(2): place(buf, h_, t0 + (b + h * 0.5) * beat)
        for c in chord:
            place(buf, tone(note(c), 4 * beat, 'square', 0.05, 1.6, gain=0.045), t0)
        if bar >= 4:
            for k in range(4):
                m = melody[(bar * 4 + k) % len(melody)]
                place(buf, tone(note(m), beat * 0.85, 'sine', 0.01, 0.35, vib=0.02, gain=0.16), t0 + k * beat)
    return buf

def chill_wave():
    bpm = 78; beat = 60 / bpm; bars = 12
    buf = [0.0] * int(bars * 4 * beat * SR)
    prog = [(45, [57, 60, 64, 67]), (50, [57, 60, 62, 65]), (43, [55, 59, 62, 65]), (48, [55, 59, 60, 64])]  # Am7 Dm7 G7 Cmaj7
    k1 = kick(0.3, 0.45); k2 = kick(0.3, 0.35); sn = snare(0.25, 0.18); hh = hat()
    for bar in range(bars):
        root, chord = prog[bar % 4]
        t0 = bar * 4 * beat
        for i, c in enumerate(chord):
            place(buf, tone(note(c), 3.6 * beat, 'epiano', 0.01 + i * 0.012, 1.8, gain=0.09), t0 + i * 0.02)
        place(buf, tone(note(root - 12), 2 * beat, 'sine', 0.02, 0.9, gain=0.28), t0)
        place(buf, tone(note(root - 12), 1.5 * beat, 'sine', 0.02, 0.6, gain=0.22), t0 + 2.5 * beat)
        place(buf, k1, t0); place(buf, k2, t0 + 2.5 * beat)
        place(buf, sn, t0 + beat); place(buf, sn, t0 + 3 * beat)
        for h in range(8): place(buf, [v * (0.6 if h % 2 else 0.9) for v in hh], t0 + h * 0.5 * beat + (0.03 if h % 2 else 0))
    # warm low-pass, then vinyl crackle and hiss
    s = 0.0
    for i in range(len(buf)):
        s += 0.35 * (buf[i] - s)
        buf[i] = s + (rnd.gauss(0, 0.25) if rnd.random() > 0.9993 else 0.0) + rnd.gauss(0, 0.004)
    return buf

def save(name, x):
    peak = max(abs(v) for v in x) + 1e-9
    pcm = array.array('h', (int(v / peak * 0.8 * 32767) for v in x))
    with wave.open(f"{out}/{name}.wav", "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
    print(name, f"{len(x) / SR:.1f} s")

save("radio_city_fm", city_fm())
save("radio_chill_wave", chill_wave())
