"""The short video: a trailer with a story (hook, the exam, fail, pass, the town, chase, "can you pass?").
Cut hard on the beat of its own score, a few big words instead of narration and subtitles.
usage: python trailer.py  -> DrivingPermit_Demo_Short.mp4 and DrivingPermit_WhatsApp.mp4"""
import os, hashlib
from PIL import Image, ImageDraw, ImageFilter
import engine as E
import trailer_music
from share import two_pass

E.WORK = os.path.join(E.WORK, "trailer")          # keeps the long film's work files untouched
BAR = trailer_music.BAR
W, H = E.W, E.H
FLASH = "fade=t=in:st=0:d=0.2:color=white"


def words(big, small="", y=800, size=112, color=E.WHITE):
    """Big centred words with a soft dark glow behind, so they read over any picture."""
    img = E.canvas()
    f, fs = E.font(size), E.font(44, "SemiBold")
    width = max(E.tw(big, f), E.tw(small, fs))
    glow = E.canvas()
    ImageDraw.Draw(glow).rounded_rectangle([W // 2 - width // 2 - 60, y - size // 2 - 30,
                                            W // 2 + width // 2 + 60, y + size // 2 + (104 if small else 44)], 60, fill=(4, 8, 14, 185))
    img.alpha_composite(glow.filter(ImageFilter.GaussianBlur(38)))
    d = ImageDraw.Draw(img)
    d.text((W // 2 + 4, y + 6), big, font=f, fill=(0, 0, 0, 190), anchor="mm")
    d.text((W // 2, y), big, font=f, fill=color, anchor="mm")
    d.rectangle([W // 2 - 70, y + size // 2 + 14, W // 2 + 70, y + size // 2 + 22], fill=E.ACCENT)
    if small:
        d.text((W // 2, y + size // 2 + 62), small, font=fs, fill=E.WHITE, anchor="mm")
    return E.save(img, f"words{big}{small}{y}{size}{color}")


class Clip(E.Shot):
    """take from time t for a number of bars. Only the trailer's own words go on top."""
    def __init__(self, take, t, bars, text=None, at=0.12, flash=False, zoom=(1.0, 1.07, 0.5, 0.5), sound=0.0, stamp=None, grade=None):
        g = ",".join(x for x in (grade, FLASH if flash else None) if x) or None
        super().__init__(take, t, t + bars * BAR, zoom=zoom, labels=False, mute=sound == 0, volume=sound, grade=g)
        self.bars, self.words, self.words_at, self.stamp = bars, text, at, stamp

    def overlays(self, a, b):
        out = []
        if self.words:
            out.append((self.words_at, b - a, words(*self.words[:2], **(self.words[2] if len(self.words) > 2 else {})), "up"))
        if self.stamp:
            out.append((0.45, b - a, E.stamp_png(self.stamp[0], self.stamp[1], None, 170), "up"))
        return out


class Black:
    """Words on a dark screen."""
    def __init__(self, bars, big, small="", size=150, color=E.WHITE):
        self.bars, self.args = bars, (big, small, 520, size, color)

    def span(self):
        return 0.0, self.bars * BAR

    def render(self, out):
        d = self.bars * BAR
        E.run(["ffmpeg", "-y", "-f", "lavfi", "-t", f"{d:.3f}", "-i", f"color=c=0x05080e:s={W}x{H}:r=60",
               "-framerate", "60", "-loop", "1", "-t", f"{d:.3f}", "-i", words(*self.args),
               "-f", "lavfi", "-t", f"{d:.3f}", "-i", "anullsrc=r=48000:cl=stereo",
               "-filter_complex", "[1:v]format=rgba,fade=t=in:st=0.05:d=0.3:alpha=1[w];[0:v][w]overlay=0:0,format=yuv420p[v]",
               "-map", "[v]", "-map", "2:a", "-t", f"{d:.3f}", "-r", "60", "-c:v", "libx264", "-preset", "veryfast",
               "-crf", "15", "-c:a", "pcm_s16le", out])
        return E.length(out)

    def signature(self):
        return repr(("black", self.bars, self.args))


class Logo(Clip):
    """The closing title over the night island."""
    def overlays(self, a, b):
        img = E.canvas()
        img.alpha_composite(Image.new("RGBA", (W, H), (4, 8, 14, 120)))
        d = ImageDraw.Draw(img)
        d.text((W // 2, 390), "DRIVING PERMIT", font=E.font(176), fill=E.WHITE, anchor="mm")
        d.rectangle([W // 2 - 90, 502, W // 2 + 90, 511], fill=E.ACCENT)
        d.text((W // 2, 584), "Learn the rules. Take the exam. Play it now.", font=E.font(52, "SemiBold"), fill=E.WHITE, anchor="mm")
        pill = [W // 2 - 200, 668, W // 2 + 200, 764]
        d.rounded_rectangle(pill, 48, fill=E.ACCENT + (255,))
        d.text((W // 2, 716), "TAKE THE EXAM", font=E.font(44), fill=(20, 20, 20), anchor="mm")
        d.text((W // 2, 900), "Soulaimane Lbah  ·  ENSAM  ·  Unity 6", font=E.font(36, "SemiBold"), fill=(236, 241, 248), anchor="mm")
        return [(0.1, b - a, E.save(img, "logo"), "up")]


def story():
    """[(mark or None, shot)] in order."""
    big = {"y": 540, "size": 190}
    split = E.Split([("vehicles", 5.0, "Car", None, 0.5), ("vehicles", 15.5, "Truck", None, 0.55), ("vehicles", 24.0, "Motorcycle", None)],
                    BAR, "", "", reveal=0.1)
    return [
        # ---- hook
        (None, Clip("weather", 19.0, 0.5, sound=0.4, flash=True, grade="eq=gamma=1.45:contrast=1.03:saturation=1.08")),
        (None, Clip("events", 31.0, 0.5, flash=True)),
        (None, Clip("police", 17.0, 0.5, sound=0.4, flash=True)),
        (None, Clip("vehicles", 39.0, 0.5, sound=0.3, flash=True)),
        ("title", Clip("intro", 6.5, 2, ("DRIVING PERMIT", "One island. One examiner. Your licence.", {"y": 520, "size": 170}), at=0.2, flash=True, zoom=None)),
        # ---- the exam
        (None, Clip("menu", 4.0, 1, ("CHOOSE YOUR DRIVE", "Driving exam  ·  Free drive  ·  Missions", {"y": 962, "size": 64}), zoom=(1.0, 1.05, 0.5, 0.35))),
        (None, Clip("exam", 5.8, 1, ("BELT. INDICATOR. LOOK.", "Your exam starts now", {"y": 560, "size": 92}), zoom=None)),
        (None, Clip("exam", 18.3, 1, ("FOLLOW THE ROUTE",))),
        (None, Clip("exam", 35.6, 1, ("THE ROUNDABOUT",))),
        (None, Clip("exam", 75.8, 1, ("FULL STOP",))),
        (None, Clip("rules", 67.3, 1, ("RED LIGHT", "", {"color": (255, 96, 96), "size": 150}), at=0.5, stamp=("SERIOUS FAULT", "serious"))),
        ("failed", Clip("rules", 133.0, 2, ("ONE MISTAKE IS ENOUGH", "", {"y": 950, "size": 78}), at=1.2, flash=True, zoom=(1.12, 1.0, 0.2, 0.15))),
        ("retry", Black(0.5, "TRY AGAIN.")),
        (None, Clip("exam", 120.0, 1.5, ("REVERSE. DON'T TOUCH A CONE.", "", {"y": 300, "size": 76}))),
        ("passed", Clip("exam", 138.0, 1.5, ("YOU GOT YOUR PERMIT", "", {"y": 940, "size": 88, "color": (120, 235, 150)}), at=0.5, flash=True, zoom=(1.2, 1.0, 0.25, 0.2))),
        # ---- the town
        ("town", Clip("town", 30.6, 1, ("NOW THE TOWN IS YOURS", "", big | {"size": 120}), flash=True)),
        (None, Clip("menu", 34.6, 0.5, ("5 MISSIONS", "", {"y": 985, "size": 76}), zoom=(1.0, 1.04, 0.5, 0.3))),
        (None, Clip("menu", 46.0, 1, ("BEAT THE CLOCK",), sound=0.3)),
        (None, Clip("menu", 57.0, 0.5, zoom=(1.0, 1.1, 0.25, 0.2))),
        (None, Clip("vehicles", 5.0, 0.5, ("CAR", "", big), sound=0.35, flash=True)),
        (None, Clip("vehicles", 15.5, 0.5, ("TRUCK", "", big), sound=0.35, flash=True)),
        (None, Clip("vehicles", 24.0, 0.5, ("MOTORCYCLE", "", big), sound=0.35, flash=True)),
        (None, split),
        (None, Clip("town", 16.5, 0.5, ("LIVING TRAFFIC",), at=0.05)),
        (None, Clip("town", 11.0, 0.5, ("LIVING TRAFFIC",), at=0.0)),
        (None, Clip("island", 13.0, 0.5, ("A WHOLE ISLAND",), at=0.05)),
        (None, Clip("island", 25.0, 0.5, ("A WHOLE ISLAND",), at=0.0)),
        (None, Clip("town", 32.4, 1.5, ("DAY AND NIGHT",), zoom=None)),
        (None, Clip("weather", 9.5, 1, ("RAIN. WIPERS. LESS GRIP.", "", {"y": 560, "size": 88}), sound=0.35, zoom=None)),
        (None, Clip("events", 13.5, 0.5, ("AMBULANCE",), sound=0.35)),
        (None, Clip("events", 33.0, 0.5, ("A CHILD!",), at=0.05)),
        (None, Clip("events", 42.0, 0.5, ("FLAT TYRE",), at=0.05)),
        (None, Clip("events", 52.6, 0.5, ("CRASH",), at=0.05, sound=0.45, flash=True)),
        # ---- the chase
        ("climax", Clip("police", 4.4, 0.5, ("TOO FAST?",), sound=0.4, flash=True)),
        (None, Clip("police", 9.5, 0.5, sound=0.4)),
        (None, Clip("police", 13.5, 0.5, ("THEY COME FOR YOU",), sound=0.4)),
        (None, Clip("police", 20.5, 0.5, sound=0.4)),
        (None, Clip("police", 29.0, 1, ("BUSTED", "", big | {"color": (255, 96, 96)}), sound=0.35, flash=True)),
        # ---- the end
        ("button", Black(1.5, "CAN YOU PASS?")),
        ("logo", Logo("outro", 21.0, 3.5, flash=True)),
    ]


def main():
    marks, files, bar, whoosh = {}, [], 0.0, []
    for mark, shot in story():
        d = shot.span()[1] - shot.span()[0]
        want = getattr(shot, "bars", getattr(shot, "seconds", 0) / BAR)
        assert abs(d - want * BAR) < 0.05, f"take too short for {getattr(shot, 'take', shot)} at bar {bar}"
        if mark:
            marks[mark] = bar
            whoosh.append(bar)
        elif getattr(shot, "words", None) and shot.words[0] in ("CAR", "TRUCK", "MOTORCYCLE"):
            whoosh.append(bar)
        files.append(E.build_shot(shot))
        bar += want
        print(f"  {bar:5.1f} bars  {os.path.basename(files[-1])}  {getattr(shot, 'take', type(shot).__name__)}", flush=True)
    marks["whoosh"] = whoosh
    lst = os.path.join(E.WORK, "cut.txt")
    open(lst, "w").write("".join(f"file '{f.replace(os.sep, '/')}'\n" for f in files))
    film, music = os.path.join(E.WORK, "trailer_cut.mov"), os.path.join(E.WORK, "trailer_music.wav")
    E.run(["ffmpeg", "-y", "-f", "concat", "-safe", "0", "-i", lst, "-c", "copy", film])
    total = E.length(film)
    trailer_music.make(music, marks, bar)
    master = os.path.join(E.WORK, "trailer_master.mov")
    E.run(["ffmpeg", "-y", "-i", film, "-i", music, "-filter_complex",
           f"[0:a]volume=0.55[g];[g][1:a]amix=inputs=2:normalize=0:duration=first,loudnorm=I=-15:TP=-2.5:LRA=14,aresample=48000,alimiter=limit=0.7:level=disabled[a];"
           f"[0:v]fade=t=out:st={total - 0.8:.3f}:d=0.8[v]", "-map", "[v]", "-map", "[a]", "-t", f"{total:.3f}",
           "-c:v", "libx264", "-preset", "fast", "-crf", "15", "-c:a", "pcm_s16le", master])
    short = os.path.join(E.D, "DrivingPermit_Demo_Short.mp4")
    E.run(["ffmpeg", "-y", "-i", master, "-vf", "fps=30", "-c:v", "libx264", "-preset", "slow", "-crf", "24", "-pix_fmt", "yuv420p",
           "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", short])
    print(f"done {short}  {total:.1f} s  {os.path.getsize(short) / 1e6:.1f} MB", flush=True)
    two_pass(master, os.path.join(E.D, "DrivingPermit_WhatsApp.mp4"), 15.4, total, "scale=1280:720:flags=lanczos,fps=30", 96)


if __name__ == "__main__":
    main()
