"""Demo video narration: Tools/demo/narration.txt -> one wav per line (Microsoft neural voice via
edge-tts, then ffmpeg) and durations.txt (key<TAB>seconds) that DemoDirector reads to time the scenes.

  python Tools/demo/narration.py --out C:/Users/soula/DrivingPermit-Demo/narration [--voice en-US-AvaNeural]
Only lines whose text changed are made again (a small cache file keeps the texts).
"""
import argparse, asyncio, json, os, subprocess, sys, wave

import edge_tts


def read_lines(path):
    out = []
    for raw in open(path, encoding="utf-8"):
        line = raw.strip()
        if not line or line.startswith("#") or "|" not in line:
            continue
        key, text = line.split("|", 1)
        out.append((key.strip(), text.strip()))
    return out


async def speak(text, voice, rate, mp3):
    await edge_tts.Communicate(text, voice, rate=rate).save(mp3)


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", required=True)
    ap.add_argument("--voice", default="en-US-AvaNeural")
    ap.add_argument("--rate", default="-2%")
    ap.add_argument("--script", default=os.path.join(here, "narration.txt"))
    a = ap.parse_args()
    os.makedirs(a.out, exist_ok=True)
    cache_path = os.path.join(a.out, "cache.json")
    cache = json.load(open(cache_path)) if os.path.exists(cache_path) else {}
    durations = []
    for key, text in read_lines(a.script):
        wav = os.path.join(a.out, key + ".wav")
        sig = f"{a.voice}|{a.rate}|{text}"
        if cache.get(key) != sig or not os.path.exists(wav):
            mp3 = os.path.join(a.out, key + ".mp3")
            asyncio.run(speak(text, a.voice, a.rate, mp3))
            subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", mp3, "-ar", "48000", "-ac", "2", wav], check=True)
            os.remove(mp3)
            cache[key] = sig
            print("made", key)
        with wave.open(wav) as w:
            durations.append((key, w.getnframes() / w.getframerate()))
    json.dump(cache, open(cache_path, "w"), indent=1)
    with open(os.path.join(a.out, "durations.txt"), "w", encoding="utf-8") as f:
        for key, d in durations:
            f.write(f"{key}\t{d:.2f}\n")
    print(len(durations), "lines,", round(sum(d for _, d in durations), 1), "s in all")


if __name__ == "__main__":
    sys.exit(main())
