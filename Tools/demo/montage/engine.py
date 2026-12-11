"""Montage engine for the demo video.

A film is a list of chapters, a chapter a list of shots, a shot a time range of one take (anchored on
the take's timeline cues, never on hand-typed seconds where a cue exists). All titles, badges and
verdict stamps are drawn here (the game films clean). Inside a chapter shots dissolve; chapters go
through black. One voice track, one music bed and the subtitles are laid on the whole film at the end.
"""
import os, re, subprocess, hashlib, json, wave
import numpy as np
import speech
from PIL import Image, ImageDraw, ImageFont, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
# takes, voice, music and the finished film live outside the project (too big for git)
D = os.path.abspath(os.environ.get("DEMO_DIR") or os.path.join(REPO, "..", "DrivingPermit-Demo"))
TAKES, NARR, WORK = os.path.join(D, "takes"), os.path.join(D, "narration"), os.path.join(D, "work")
MUSIC = os.path.join(D, "music_jazz.wav")
FONTS = REPO.replace("\\", "/") + "/Assets/Fonts/Barlow/"
W, H, FPS = 1920, 1080, 60
DISSOLVE = 0.4
ACCENT, WHITE, GREY = (255, 199, 51), (255, 255, 255), (196, 208, 222)
COLORS = {"good": (34, 150, 84), "minor": (214, 137, 16), "serious": (196, 52, 52), "info": (45, 108, 180)}

TEXT = {}
for _l in open(REPO + "/Tools/demo/narration.txt", encoding="utf-8"):
    if "|" in _l and not _l.startswith("#"):
        k, v = _l.rstrip("\n").split("|", 1); TEXT[k] = v
DUR = {}
for _l in open(os.path.join(NARR, "durations.txt")):
    k, v = _l.split("\t"); DUR[k] = float(v)


def run(args):
    p = subprocess.run(args, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
    if p.returncode:
        raise SystemExit("ffmpeg failed:\n" + " ".join(args[:12]) + " ...\n" + p.stderr.decode(errors="replace")[-2500:])


def length(f):
    return float(subprocess.check_output(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", f]))


def has_audio(f):
    return bool(subprocess.check_output(["ffprobe", "-v", "error", "-select_streams", "a", "-show_entries", "stream=index", "-of", "csv=p=0", f]).strip())


def take_file(take):
    return os.path.join(TAKES, take + ".mp4")


_cues = {}
def cues(take):
    if take not in _cues:
        out = []
        for line in open(os.path.join(TAKES, take + ".timeline.txt"), encoding="utf-8"):
            p = line.rstrip("\n").split("\t")
            out.append((float(p[0]), p[1], p[2] if len(p) > 2 else ""))
        _cues[take] = out
    return _cues[take]


def at(take, ref):
    """A time in a take. ref: seconds | "end" | "kind:payload prefix" | (ref, offset)."""
    if isinstance(ref, (int, float)):
        return float(ref)
    if isinstance(ref, tuple):
        return at(take, ref[0]) + ref[1]
    if ref == "end":
        return length(take_file(take)) - 0.02
    kind, _, prefix = ref.partition(":")
    for t, k, v in cues(take):
        if kind == "cue" and (k + " " + v).startswith(prefix):
            return t
        if k == kind and v.startswith(prefix):
            return t
    raise SystemExit(f"no cue '{ref}' in take {take}")


# ------------------------------------------------------------------ drawing

def font(size, weight="Bold"):
    return ImageFont.truetype(FONTS + f"Barlow-{weight}.ttf", size)


def tw(text, f):
    return int(f.getlength(text))


def canvas():
    return Image.new("RGBA", (W, H), (0, 0, 0, 0))


def panel(img, box, radius=18, fill=(9, 14, 22, 222)):
    """A dark glass panel with a soft shadow."""
    shadow = canvas()
    ImageDraw.Draw(shadow).rounded_rectangle([box[0], box[1] + 8, box[2], box[3] + 8], radius, fill=(0, 0, 0, 120))
    img.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(14)))
    layer = canvas()
    ImageDraw.Draw(layer).rounded_rectangle(box, radius, fill=fill)
    img.alpha_composite(layer)


def save(img, key):
    os.makedirs(os.path.join(WORK, "gfx"), exist_ok=True)
    path = os.path.join(WORK, "gfx", hashlib.md5(key.encode()).hexdigest()[:12] + ".png")
    img.save(path)
    return path


def label_png(title, line, y=34, cx=None):
    """The 'what you are looking at' title at the top centre. Testing points get a numbered badge."""
    img = canvas()
    m = re.match(r"Testing point (\d)(?:\s*·\s*(.*))?$", title)
    ft, fl = font(42), font(28, "SemiBold")
    head = (m.group(2) or title) if m else title
    badge = 112 if m else 0
    width = max(tw(head, ft), tw(line, fl)) + 64 + badge
    if m:
        width = max(width, 620)
    x = (W - width) // 2 if cx is None else max(40, cx - width // 2)
    h = 118 if line else 84
    if m:
        h += 18
    panel(img, [x, y, x + width, y + h])
    d = ImageDraw.Draw(img)
    if m:
        n = int(m.group(1))
        d.rounded_rectangle([x + 18, y + 20, x + 18 + 84, y + 104], 14, fill=ACCENT + (255,))
        d.text((x + 60, y + 36), "TEST", font=font(20), fill=(20, 20, 20), anchor="mm")
        d.text((x + 60, y + 76), str(n), font=font(52), fill=(20, 20, 20), anchor="mm")
        for i in range(8):                                    # eight pips: how far through the testing points
            px = x + 30 + i * ((width - 60) / 8)
            d.rounded_rectangle([px, y + h - 14, px + (width - 60) / 8 - 8, y + h - 8], 3,
                                fill=ACCENT + (255,) if i < n else (255, 255, 255, 55))
    else:
        d.rounded_rectangle([x, y + 16, x + 7, y + h - 16], 3, fill=ACCENT + (255,))
    tx = x + 32 + badge
    d.text((tx, y + 14), head, font=ft, fill=ACCENT)
    if line:
        d.text((tx, y + 68), line, font=fl, fill=WHITE)
    return save(img, f"label{title}{line}{y}{cx}")


def card_png(number, title, line):
    """Full-screen chapter card over the moving scene."""
    img = canvas()
    veil = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    vd = ImageDraw.Draw(veil)
    for x in range(W):                                        # darker on the left, where the words are
        vd.line([(x, 0), (x, H)], fill=(5, 9, 16, int(232 - 130 * min(1.0, max(0.0, (x - 620) / 900)))))
    img.alpha_composite(veil)
    d = ImageDraw.Draw(img)
    x = 150
    if number:
        d.text((x - 6, 270), number, font=font(190), fill=ACCENT)
    d.rectangle([x, 512, x + 150, 521], fill=ACCENT)
    size = 116
    while tw(title, font(size)) > W - 2 * x:
        size -= 4
    d.text((x - 4, 548), title, font=font(size), fill=WHITE)
    d.text((x, 700), line, font=font(40, "SemiBold"), fill=GREY)
    return save(img, f"card{number}{title}{line}")


def title_png(kicker, title, line, foot=""):
    """The opening and closing title, centred."""
    img = canvas()
    img.alpha_composite(Image.new("RGBA", (W, H), (5, 9, 16, 140)))
    d = ImageDraw.Draw(img)
    d.text((W // 2, 360), kicker, font=font(36, "SemiBold"), fill=ACCENT, anchor="mm")
    d.text((W // 2, 488), title, font=font(170), fill=WHITE, anchor="mm")
    d.rectangle([W // 2 - 90, 596, W // 2 + 90, 605], fill=ACCENT)
    d.text((W // 2, 668), line, font=font(44, "SemiBold"), fill=WHITE, anchor="mm")
    if foot:
        d.text((W // 2, 746), foot, font=font(36, "SemiBold"), fill=(236, 241, 248), anchor="mm")
    return save(img, f"title{kicker}{title}{line}{foot}")


def stamp_png(text, kind, x=None, y=190):
    """A verdict: green tick, amber warning or red cross."""
    img = canvas()
    f = font(46)
    width = tw(text, f) + 140
    x0 = (W - width) // 2 if x is None else x - width // 2
    panel(img, [x0, y, x0 + width, y + 92], 46, COLORS[kind] + (240,))
    d = ImageDraw.Draw(img)
    cx, cy = x0 + 56, y + 46
    d.ellipse([cx - 28, cy - 28, cx + 28, cy + 28], fill=WHITE)
    c = COLORS[kind]
    if kind == "good":
        d.line([(cx - 14, cy + 1), (cx - 3, cy + 12), (cx + 16, cy - 11)], fill=c, width=8, joint="curve")
    elif kind == "serious":
        d.line([(cx - 12, cy - 12), (cx + 12, cy + 12)], fill=c, width=8)
        d.line([(cx + 12, cy - 12), (cx - 12, cy + 12)], fill=c, width=8)
    else:
        d.line([(cx, cy - 15), (cx, cy + 4)], fill=c, width=8)
        d.ellipse([cx - 5, cy + 10, cx + 5, cy + 20], fill=c)
    d.text((x0 + 104, cy), text, font=f, fill=WHITE, anchor="lm")
    return save(img, f"stamp{text}{kind}{x}{y}")


def chip_png(text, x, y, size=44):
    """A small caption pill centred on (x, y): used on split screens."""
    img = canvas()
    f = font(size)
    width = tw(text, f) + 56
    panel(img, [x - width // 2, y, x + width // 2, y + size + 34], 20)
    ImageDraw.Draw(img).text((x, y + (size + 34) // 2), text, font=f, fill=WHITE, anchor="mm")
    return save(img, f"chip{text}{x}{y}{size}")


def words(big, small="", y=800, size=112, color=WHITE):
    """Big centred words with a soft dark glow behind, so they read over any picture."""
    img = canvas()
    f, fs = font(size), font(44, "SemiBold")
    width = max(tw(big, f), tw(small, fs))
    glow = canvas()
    ImageDraw.Draw(glow).rounded_rectangle([W // 2 - width // 2 - 60, y - size // 2 - 30,
                                            W // 2 + width // 2 + 60, y + size // 2 + (104 if small else 44)], 60, fill=(4, 8, 14, 185))
    img.alpha_composite(glow.filter(ImageFilter.GaussianBlur(38)))
    d = ImageDraw.Draw(img)
    d.text((W // 2 + 4, y + 6), big, font=f, fill=(0, 0, 0, 190), anchor="mm")
    d.text((W // 2, y), big, font=f, fill=color, anchor="mm")
    d.rectangle([W // 2 - 70, y + size // 2 + 14, W // 2 + 70, y + size // 2 + 22], fill=ACCENT)
    if small:
        d.text((W // 2, y + size // 2 + 62), small, font=fs, fill=WHITE, anchor="mm")
    return save(img, f"words{big}{small}{y}{size}{color}")


# ------------------------------------------------------------------ shots

class Shot:
    """take[a..b]. zoom=(from, to, cx, cy): push in towards a point (fractions of the frame).
    stamps=[(ref, text, kind)] show from ref (take time) to the end of the shot.
    extra=[(start, end, png)] in shot seconds. says=[(start, key)] narration placed in the shot.
    labels: draw the take's own labels (default). mute: no game sound."""
    def __init__(self, take, a, b, zoom=None, stamps=(), extra=(), says=(), labels=True, label_y=34, mute=False, volume=1.0, grade=None, label_x=None, big=(), duck=None):
        self.take, self.a, self.b, self.zoom = take, a, b, zoom
        self.stamps, self.extra, self.says = list(stamps), list(extra), list(says)
        self.labels, self.label_y, self.mute, self.volume, self.grade = labels, label_y, mute, volume, grade
        self.label_x = label_x
        self.duck = duck                              # game sound level under the narrator (default 0.2)
        self.big = list(big)                          # [(ref, words, small line[, {style}])]

    def span(self):
        a = at(self.take, self.a)
        b = min(at(self.take, self.b), length(take_file(self.take)) - 0.02)
        if b - a < 0.8:
            raise SystemExit(f"shot too short: {self.take} {self.a}..{self.b} = {a:.2f}..{b:.2f}")
        return a, b

    def overlays(self, a, b):
        out = []
        if self.labels:
            active = None
            marks = []
            for t, k, v in cues(self.take):
                if k in ("label", "nolabel", "card", "end"):
                    if active:
                        marks.append((active[0], t, active[1]))
                        active = None
                    if k == "label":
                        active = (t, v)
            if active:
                marks.append((active[0], 1e9, active[1]))
            bigs = [self.big_times(g[0], a, b) for g in self.big]
            for s, e, v in marks:
                for bs, be in bigs:                           # the title waits until the big words are gone
                    if bs - 0.5 <= s - a < be:
                        s = a + be
                s2, e2 = max(s, a), min(e, b)
                if e2 - s2 > 0.7:
                    title, _, line = v.partition("|")
                    line = line.split("→")[0].rstrip(" ·")   # the verdict stamp says the result
                    out.append((s2 - a, e2 - a, label_png(title, line, self.label_y, self.label_x), "down"))
        starts = [(t, v) for t, k, v in cues(self.take) if k == "card"]
        for t, v in starts:
            ends = [te for te, k, _ in cues(self.take) if k == "endcard" and te > t]
            e = ends[0] if ends else t + 3.2
            s2, e2 = max(t, a), min(e + 0.25, b)
            if e2 - s2 > 1.0:
                number, title, line = (v.split("|") + ["", ""])[:3]
                out.append((s2 - a, e2 - a, self.card(number, title, line), "up"))
        for ref, text, kind, *pos in self.stamps:
            s = max(at(self.take, ref) - a, 0.0)
            out.append((s, b - a, stamp_png(text, kind, *(pos or [None, 190 if self.label_y < 100 else 340])), "up"))
        out += [(s, e, png, "up") for s, e, png in self.extra]
        for ref, text, small, *style in self.big:
            s, e = self.big_times(ref, a, b)
            out.append((s, e, words(text, small, **({"y": 330, "size": 140} | (style[0] if style else {}))), "up"))
        return out

    def big_times(self, ref, a, b):
        s = max(at(self.take, ref) - a + 0.4, 0.7)
        return s, min(s + 2.2, b - a)

    def card(self, number, title, line):
        title, line = CARD_TEXT.get(title, (title, line))
        number = CHAPTER_NUMBER.get(title, "")
        if title == "Driving Permit":
            foot = "Soulaimane Lbah  ·  ENSAM  ·  Unity 6"
            if "Thanks" in line or self.take == "outro":
                return title_png("THANKS FOR WATCHING", title, "Learn the rules. Pass the exam. Explore the island.", foot)
            return title_png("ENSAM  ·  MASTER'S PROJECT 14", title, "A driving-exam simulator built in Unity 6", "Soulaimane Lbah")
        return card_png(number, title, line)

    def render(self, out):
        a, b = self.span()
        d = b - a
        src = take_file(self.take)
        ovs = self.overlays(a, b)
        args = ["ffmpeg", "-y", "-ss", f"{a:.3f}", "-t", f"{d:.3f}", "-i", src]
        for _, _, png, _ in ovs:
            args += ["-framerate", str(FPS), "-loop", "1", "-t", f"{d:.3f}", "-i", png]
        sound = has_audio(src) and not self.mute
        if not sound:
            args += ["-f", "lavfi", "-t", f"{d:.3f}", "-i", "anullsrc=r=48000:cl=stereo"]
        chain = f"[0:v]fps={FPS},scale={W}:{H},setsar=1"
        if self.zoom:
            z0, z1, cx, cy = self.zoom
            n = max(1, int(d * FPS) - 1)
            k = f"(0.5-0.5*cos(PI*min(on/{n},1)))"      # ease in and out
            z = f"({z0}+({z1}-{z0})*{k})"
            left, top = f"max(0,min(W-W/{z},W*{cx}-W/{z}/2))", f"max(0,min(H-H/{z},H*{cy}-H/{z}/2))"
            right, bottom = f"{left}+W/{z}", f"{top}+H/{z}"
            corners = dict(x0=left, y0=top, x1=right, y1=top, x2=left, y2=bottom, x3=right, y3=bottom)
            chain += (",perspective=" + ":".join(f"{k}='{v}'" for k, v in corners.items()) +
                      ":interpolation=cubic:sense=source:eval=frame")
        if self.grade:
            chain += "," + self.grade          # colour fix for one shot (the night scenes)
        fc = [chain + "[v0]"]
        cur = "v0"
        for i, (s, e, _, move) in enumerate(ovs, 1):
            fin = min(0.35, (e - s) / 3)
            fades = ["format=rgba"]
            if s > 0.01:
                fades.append(f"fade=t=in:st={s:.3f}:d={fin:.3f}:alpha=1")
            if e < d - 0.01:
                fades.append(f"fade=t=out:st={e - fin:.3f}:d={fin:.3f}:alpha=1")
            sign = -1 if move == "down" else 1
            y = f"if(lt(t,{s + 0.45:.3f}),{sign * 28}*pow(1-(t-{s:.3f})/0.45,3),0)" if s > 0.01 else "0"
            fc.append(f"[{i}:v]{','.join(fades)}[o{i}]")
            fc.append(f"[{cur}][o{i}]overlay=0:'{y}':enable='between(t,{s:.3f},{e:.3f})':eof_action=pass[v{i}]")
            cur = f"v{i}"
        fc.append(f"[{cur}]format=yuv420p[v]")
        ain = "0:a" if sound else f"{len(ovs) + 1}:a"
        fc.append(f"[{ain}]aresample=48000,aformat=channel_layouts=stereo,volume={self.volume},apad,atrim=0:{d:.3f}[a]")
        run(args + ["-filter_complex", ";".join(fc), "-map", "[v]", "-map", "[a]", "-t", f"{d:.3f}", "-r", str(FPS),
                    "-c:v", "libx264", "-preset", "veryfast", "-crf", "15", "-c:a", "pcm_s16le", out])
        return length(out)

    def signature(self):
        a, b = self.span()
        return json.dumps([self.take, a, b, self.zoom, self.stamps, self.extra, self.says, self.labels, self.label_y,
                           self.mute, self.volume, self.grade, os.path.getmtime(take_file(self.take)), self.overlays(a, b)])


class Split:
    """Several takes side by side, each cropped to its middle: the same thing done several ways.
    panes=[(take, a, caption, kind[, focus])]; focus = what stays in the middle, 0..1 of the width. Stamps appear after `reveal`."""
    CAPTION_Y = 770                                       # clear of the subtitles
    def __init__(self, panes, seconds, title="", line="", says=(), reveal=1.0):
        self.panes, self.seconds, self.title, self.line = panes, seconds, title, line
        self.says, self.reveal = list(says), reveal

    def span(self):
        return 0.0, self.seconds

    def render(self, out):
        n, d = len(self.panes), self.seconds
        pw = W // n
        args = ["ffmpeg", "-y"]
        for take, a, *_ in self.panes:
            args += ["-ss", f"{at(take, a):.3f}", "-t", f"{d:.3f}", "-i", take_file(take)]
        pngs = []
        if self.title:
            pngs.append((0.0, label_png(self.title, self.line)))
        for i, (_, _, caption, kind, *_) in enumerate(self.panes):
            cx = pw * i + pw // 2
            pngs.append((self.reveal + i * 0.35, stamp_png(caption, kind, x=cx, y=self.CAPTION_Y) if kind else chip_png(caption, cx, self.CAPTION_Y)))
        for _, png in pngs:
            args += ["-framerate", str(FPS), "-loop", "1", "-t", f"{d:.3f}", "-i", png]
        args += ["-f", "lavfi", "-t", f"{d:.3f}", "-i", "anullsrc=r=48000:cl=stereo"]
        fc = [f"[{i}:v]fps={FPS},scale={W}:{H},setsar=1,crop={pw - 4}:{H}:{max(0, min(W - pw + 4, int(W * (self.panes[i][4] if len(self.panes[i]) > 4 else 0.5)) - (pw - 4) // 2))}:0,pad={pw}:{H}:2:0:color=0x05090f,tpad=stop_mode=clone:stop_duration={d}[p{i}]"
              for i in range(n)]
        fc.append("".join(f"[p{i}]" for i in range(n)) + f"hstack=inputs={n},pad={W}:{H}:0:0:color=0x05090f,trim=0:{d}[v0]")
        cur = "v0"
        for j, (s, _) in enumerate(pngs):
            idx = n + j
            fc.append(f"[{idx}:v]format=rgba" + (f",fade=t=in:st={s:.3f}:d=0.3:alpha=1" if s > 0 else "") + f"[o{j}]")
            fc.append(f"[{cur}][o{j}]overlay=0:0:enable='gte(t,{s:.3f})':eof_action=pass[v{j + 1}]")
            cur = f"v{j + 1}"
        fc.append(f"[{cur}]format=yuv420p[v]")
        run(args + ["-filter_complex", ";".join(fc), "-map", "[v]", "-map", f"{n + len(pngs)}:a", "-t", f"{d:.3f}", "-r", str(FPS),
                    "-c:v", "libx264", "-preset", "veryfast", "-crf", "15", "-c:a", "pcm_s16le", out])
        return length(out)

    def signature(self):
        return json.dumps([self.panes, self.CAPTION_Y, self.seconds, self.title, self.line, self.says, self.reveal,
                           [os.path.getmtime(take_file(p[0])) for p in self.panes]])


LOUD = []             # (chapter, start, end, level) game sound kept up under the narrator
HEARD = []            # (chapter, start, end) of the examiner's lines, in chapter time
CHAPTER_NUMBER = {}   # card title -> "01"...; filled by the film plan
CARD_TEXT = {}        # card title in a take -> (title, line) shown instead


def build_shot(shot):
    os.makedirs(os.path.join(WORK, "shots"), exist_ok=True)
    key = hashlib.md5((shot.signature() + open(__file__, encoding="utf-8").read()).encode()).hexdigest()[:14]
    out = os.path.join(WORK, "shots", key + ".mov")
    if not os.path.exists(out):
        tmp = out + ".tmp.mov"
        shot.render(tmp)
        os.replace(tmp, out)
    return out


def build_chapter(name, shots):
    """Renders the shots and dissolves them into one clip that starts and ends in black.
    Returns (file, [(chapter_time, narration_key)])."""
    files = [build_shot(s) for s in shots]
    durs = [length(f) for f in files]
    starts, t = [], 0.0
    for d in durs:
        starts.append(t)
        t += d - DISSOLVE
    total = t + DISSOLVE
    says = []
    for shot, start, d in zip(shots, starts, durs):
        if isinstance(shot, Shot):
            a, b = shot.span()
            if not shot.mute:
                HEARD.extend((name, start + max(0.0, s - a), start + min(b, e) - a, s < a - 0.1 or e > b + 0.1)
                             for s, e, *_ in speech.spans(take_file(shot.take)) if e > a + 0.1 and s < b - 0.1)
                if shot.duck:
                    LOUD.append((name, start, start + d, shot.duck))
            says += [(start + max(0.0, tc - a), v) for tc, k, v in cues(shot.take) if k == "say" and a - 0.3 <= tc < b and v in DUR]
        says += [(start + s, k) for s, k in shot.says]
    args = ["ffmpeg", "-y"]
    for f in files:
        args += ["-i", f]
    fc, v, a = [], "0:v", "0:a"
    for i in range(1, len(files)):
        fc.append(f"[{v}][{i}:v]xfade=transition=fade:duration={DISSOLVE}:offset={starts[i]:.3f}[x{i}]")
        fc.append(f"[{a}][{i}:a]acrossfade=d={DISSOLVE}[y{i}]")
        v, a = f"x{i}", f"y{i}"
    fc.append(f"[{v}]fade=t=in:st=0:d=0.35,fade=t=out:st={total - 0.35:.3f}:d=0.35,format=yuv420p[v]")
    fc.append(f"[{a}]afade=t=in:d=0.25,afade=t=out:st={total - 0.35:.3f}:d=0.35[a]")
    out = os.path.join(WORK, name + ".mov")
    run(args + ["-filter_complex", ";".join(fc), "-map", "[v]", "-map", "[a]", "-r", str(FPS),
                "-c:v", "libx264", "-preset", "veryfast", "-crf", "15", "-c:a", "pcm_s16le", out])
    return out, says


# ------------------------------------------------------------------ the whole film

def quiet_game(film, out, said, heard, loud):
    """The game's sound with the narrator given room: engines drop low while the narrator speaks, and an
    examiner line that would overlap a narration line, or that a cut would chop, is muted from its first
    word to its last. loud=[(start, end, level)]: stretches whose sound is the point (a siren)."""
    rate = 48000
    raw = subprocess.check_output(["ffmpeg", "-v", "error", "-i", film, "-vn", "-ac", "2", "-ar", str(rate), "-f", "s16le", "-"])
    sound = np.frombuffer(raw, np.int16).reshape(-1, 2).astype(np.float32)
    gain = np.ones(len(sound), np.float32)
    spoken = [(t - 0.3, t + DUR[k] + 0.3) for t, k in said]
    muted = [(s - 0.1, e + 0.1) for s, e, cut in heard if cut or any(s < b and e > a for a, b in spoken)]
    def cells(a, b):
        return slice(max(0, int(a * rate)), min(len(gain), int(b * rate)))
    for a, b in spoken:
        gain[cells(a, b)] = 0.2
    for a, b, level in loud:
        gain[cells(a, b)] = np.maximum(gain[cells(a, b)], level)
    for a, b in muted:
        gain[cells(a, b)] = 0.0
    ramp = int(0.08 * rate)                                # no clicks
    soft = np.convolve(gain, np.ones(ramp, np.float32) / ramp, mode="same")
    sound *= np.where(gain == 0, 0.0, soft)[: len(sound), None].astype(np.float32)
    with wave.open(out, "wb") as w:
        w.setnchannels(2); w.setsampwidth(2); w.setframerate(rate); w.writeframes(sound.astype(np.int16).tobytes())
    print(f"  examiner lines: {len(heard)} in the film, {len(muted)} muted under the narrator", flush=True)
    json.dump({"muted": muted, "heard": heard}, open(os.path.join(WORK, "speech.json"), "w"))

def ts(x):
    return f"{int(x // 3600)}:{int(x % 3600 // 60):02d}:{x % 60:05.2f}"


def phrases(text, limit=78):
    """Splits a narration line into short subtitle phrases at sentence and comma breaks."""
    bits = re.split(r"(?<=[.:,])\s+", text)
    out = [""]
    for b in bits:
        if out[-1] and len(out[-1]) + 1 + len(b) > limit:
            out.append(b)
        else:
            out[-1] = (out[-1] + " " + b).strip()
    final = []
    for p in out:
        while len(p) > limit + 12:
            cut = p.rfind(" ", 0, limit)
            final.append(p[:cut]); p = p[cut + 1:]
        final.append(p)
    return final


def build_film(chapters, out, crf=18):
    """chapters=[(name, [shots])]. Writes the finished film and a report (times, narration drift)."""
    os.makedirs(WORK, exist_ok=True)
    clips, says, offset, marks = [], [], 0.0, []
    HEARD.clear()
    LOUD.clear()
    for name, shots in chapters:
        clip, local = build_chapter(name, shots)
        says += [(offset + t, k) for t, k in local]
        d = length(clip)
        marks.append((name, offset, d))
        offset += d
        clips.append(clip)
        print(f"chapter {name}: {d:.1f} s", flush=True)
    lst = os.path.join(WORK, "film.txt")
    open(lst, "w").write("".join(f"file '{c.replace(os.sep, '/')}'\n" for c in clips))
    film = os.path.join(WORK, "film.mov")
    run(["ffmpeg", "-y", "-f", "concat", "-safe", "0", "-i", lst, "-c", "copy", film])
    total = length(film)

    says.sort()
    placed, free, used = [], 0.0, set()
    for t, k in says:
        if k in used:
            continue
        used.add(k)
        at_ = max(t, free)
        if at_ - t > 1.0:
            print(f"  WARN voice '{k}' pushed {at_ - t:.1f} s late", flush=True)
        placed.append((at_, k)); free = at_ + DUR[k] + 0.2
    if placed and placed[-1][0] + DUR[placed[-1][1]] > total:
        print("  WARN narration runs past the end", flush=True)
    last = 0.0
    for t, k in placed:
        if t - last > 6.0:
            print(f"  note: {t - last:.1f} s without voice before '{k}' (at {last:.0f} s)", flush=True)
        last = t + DUR[k]

    args = ["ffmpeg", "-y", "-f", "lavfi", "-t", f"{total:.3f}", "-i", "anullsrc=r=48000:cl=stereo"]
    fc = []
    for j, (t, k) in enumerate(placed):
        args += ["-i", os.path.join(NARR, k + ".wav")]
        fc.append(f"[{j + 1}:a]aresample=48000,aformat=channel_layouts=stereo,adelay={int(t * 1000)}:all=1[n{j}]")
    fc.append("[0:a]" + "".join(f"[n{j}]" for j in range(len(placed))) + f"amix=inputs={len(placed) + 1}:normalize=0:duration=first[o]")
    script = os.path.join(WORK, "voice_fc.txt")
    open(script, "w").write(";\n".join(fc))
    voice = os.path.join(WORK, "voice.wav")
    run(args + ["-/filter_complex", script, "-map", "[o]", "-c:a", "pcm_s16le", voice])

    film_start = dict((m[0], m[1]) for m in marks)
    game = os.path.join(WORK, "game.wav")
    quiet_game(film, game, placed, [(film_start[n] + s, film_start[n] + e, cut) for n, s, e, cut in HEARD],
               [(film_start[n] + s, film_start[n] + e, level) for n, s, e, level in LOUD])

    ass = os.path.join(WORK, "subs.ass")
    with open(ass, "w", encoding="utf-8") as f:
        f.write("[Script Info]\nScriptType: v4.00+\nPlayResX: 1920\nPlayResY: 1080\nWrapStyle: 0\n\n[V4+ Styles]\n"
                "Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding\n"
                "Style: Default,Barlow SemiBold,42,&H00FFFFFF,&H00FFFFFF,&H5A140C08,&H5A140C08,0,0,0,0,100,100,0,0,3,9,0,2,300,300,118,1\n\n"
                "[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n")
        for t, k in placed:
            parts = phrases(TEXT.get(k, ""))
            chars = sum(len(p) for p in parts) or 1
            s = t
            for n, p in enumerate(parts):
                high = 330 if k == "tp6a" else 0                             # above the trip meter
                low = 28 if k.startswith("menu_") or k == "tp7b" or (k == "mis_1" and n == 0) else 0   # clear of buttons and captions
                e = s + DUR[k] * len(p) / chars
                f.write(f"Dialogue: 0,{ts(s)},{ts(e)},Default,,0,0,{high or low},,{{\\fad(90,60)}}{p}\n")
                s = e

    assp = ass.replace("\\", "/").replace(":", "\\:")
    fontsdir = FONTS.replace(":", "\\:")
    afc = ("[3:a]volume=0.75[g];"
           f"[2:a]aloop=loop=-1:size=2e9,atrim=0:{total:.2f},volume=0.17,afade=t=in:d=1.5,afade=t=out:st={total - 4:.2f}:d=4[m];"
           "[g][m]amix=inputs=2:normalize=0[bed];[1:a]asplit[v1][v2];"
           "[bed][v1]sidechaincompress=threshold=0.02:ratio=6:attack=30:release=500[duck];"
           "[duck][v2]amix=inputs=2:normalize=0,loudnorm=I=-16:TP=-1.5:LRA=11,aresample=48000[a];"
           f"[0:v]subtitles='{assp}':fontsdir='{fontsdir}'[v]")
    run(["ffmpeg", "-y", "-i", film, "-i", voice, "-i", MUSIC, "-i", game, "-filter_complex", afc, "-map", "[v]", "-map", "[a]",
         "-t", f"{total:.2f}", "-c:v", "libx264", "-preset", "medium", "-crf", str(crf), "-pix_fmt", "yuv420p",
         "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", out])
    json.dump({"total": total, "chapters": marks, "voice": placed}, open(os.path.join(WORK, "report.json"), "w"), indent=1)
    print(f"done {out}  {total:.1f} s", flush=True)
