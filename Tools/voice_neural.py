"""Makes the examiner clips with Microsoft's neural voices (edge-tts), much more human than the
Windows desktop voice. Needs internet once; the clips are normal wav files the game plays offline.
  pip install edge-tts   (and ffmpeg on the PATH)
  python Tools/voice_neural.py [--out Assets/Audio/Voice] [--en-voice en-GB-SoniaNeural] [--fr-voice fr-FR-DeniseNeural]
The phrases are read from Tools/voice.ps1 so both scripts stay in step."""
import argparse, asyncio, re, subprocess, sys, tempfile, pathlib
import edge_tts

ap = argparse.ArgumentParser()
ap.add_argument("--out", default="Assets/Audio/Voice")
ap.add_argument("--en-voice", default="en-GB-SoniaNeural")
ap.add_argument("--fr-voice", default="fr-FR-DeniseNeural")
ap.add_argument("--rate", default="-4%")
a = ap.parse_args()

src = pathlib.Path(__file__).with_name("voice.ps1").read_text(encoding="utf-8-sig")
blocks = {m.group(1): m.group(2) for m in re.finditer(r"\$(phrases|fr) = \[ordered\]@\{(.*?)\n\}", src, re.S)}
def parse(b): return dict(re.findall(r'"([a-z_]+)"\s*=\s*"([^"]*)"', b))
sets = [("voice_", parse(blocks["phrases"]), a.en_voice), ("voice_fr_", parse(blocks["fr"]), a.fr_voice)]
out = pathlib.Path(a.out); out.mkdir(parents=True, exist_ok=True)

async def one(prefix, key, text, voice):
    with tempfile.TemporaryDirectory() as t:
        mp3 = pathlib.Path(t) / "x.mp3"
        await edge_tts.Communicate(text, voice, rate=a.rate).save(str(mp3))
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", str(mp3), "-ar", "22050", "-ac", "1",
                        "-sample_fmt", "s16", str(out / f"{prefix}{key}.wav")], check=True)

async def main():
    n = 0
    for prefix, phrases, voice in sets:
        for k, text in phrases.items():
            await one(prefix, k, text, voice); n += 1
    print("clips:", n)
asyncio.run(main())
