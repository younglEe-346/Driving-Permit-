"""Where does the game's examiner speak in a take? His lines are known wav files, so they are found by
matching each one against the take's sound (normalised cross-correlation)."""
import glob, os, subprocess
import numpy as np

RATE = 8000
VOICE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "Assets", "Audio", "Voice")


def load(path):
    raw = subprocess.check_output(["ffmpeg", "-v", "error", "-i", path, "-vn", "-ac", "1", "-ar", str(RATE), "-f", "f32le", "-"])
    x = np.frombuffer(raw, np.float32).astype(np.float64)
    n = len(x) + 1                                        # keep the speech band: engines are mostly below it
    spec = np.fft.rfft(x, n * 2)
    f = np.fft.rfftfreq(n * 2, 1 / RATE)
    spec[(f < 500) | (f > 3400)] = 0
    return np.fft.irfft(spec, n * 2)[: len(x)]


_cache = {}
def spans(take_path, threshold=0.34):
    """[(start, end, line, score)] in take seconds."""
    if take_path in _cache:
        return _cache[take_path]
    x = load(take_path)
    energy = np.concatenate([[0.0], np.cumsum(x * x)])
    found = []
    for wav in sorted(glob.glob(os.path.join(VOICE, "voice_*.wav"))):
        c = load(wav)
        if len(c) >= len(x):
            continue
        m = 1 << int(np.ceil(np.log2(len(x) + len(c))))
        corr = np.fft.irfft(np.fft.rfft(x, m) * np.conj(np.fft.rfft(c, m)), m)[: len(x) - len(c)]
        norm = np.sqrt(np.maximum(energy[len(c):-1] - energy[:-len(c) - 1], 1e-9)) * np.linalg.norm(c)
        score = corr / norm[: len(corr)]
        while True:
            i = int(np.argmax(score))
            if score[i] < threshold:
                break
            found.append((i / RATE, (i + len(c)) / RATE, os.path.basename(wav)[6:-4], float(score[i])))
            score[max(0, i - len(c) // 2): i + len(c) // 2] = 0
    found.sort()
    out = []
    for s in found:                                       # the same sound matched by two lines: keep the better
        if out and s[0] - out[-1][0] < 1.0:               # (a later start is a new line cutting the old one off)
            if s[3] > out[-1][3]:
                out[-1] = s
        else:
            out.append(s)
    _cache[take_path] = out
    return out
