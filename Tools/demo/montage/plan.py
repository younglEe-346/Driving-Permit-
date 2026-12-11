"""The film: which part of which take, in which order. See STORYBOARD in ../README.md.
usage: python plan.py            -> DrivingPermit_Demo.mp4
       python plan.py exam town  -> work/slice.mp4 with only these chapters (to check them)"""
import os, re, sys
import engine as E
from engine import Shot, Split, cues, at

E.CARD_TEXT.update({
    "Testing points 1 to 4": ("The eight testing points", "Speed · STOP · lights · indicators · parking · physics · report · frame rate"),
    "The island": ("A town on an island", "Ring highway · bridges · tunnel · park · service station"),
})
E.CHAPTER_NUMBER.update({
    "A town on an island": "01", "Menu, settings and missions": "02", "The driving exam": "03",
    "The eight testing points": "04", "A living town": "05", "Three vehicles": "06",
    "Weather and night": "07", "Road events": "08",
})


def has(take, ref):
    try:
        at(take, ref); return True
    except SystemExit:
        return False


NIGHT = "eq=gamma=1.45:contrast=1.03:saturation=1.08"


def scenes(take, a, b, **kw):
    """A stretch of a take cut at its titles, so the camera changes inside it dissolve."""
    t0, t1 = at(take, a), at(take, b)
    marks = [t for t, k, v in cues(take) if k == "label" and t0 + 2.5 < t < t1 - 2.5]
    edges = [t0] + marks + [t1]
    return [Shot(take, edges[i], edges[i + 1] + (E.DISSOLVE if i < len(edges) - 2 else 0), **kw) for i in range(len(edges) - 1)]


# the big words (like the trailer's) on the moments worth shouting: take -> [(cue, words)]
GREEN, RED = (120, 235, 150), (255, 96, 96)
SHOUTS = {
    "exam": [("say:exam_1", "BELT. INDICATOR. LOOK.", {"size": 108}), ("say:exam_round", "THE ROUNDABOUT", {}),
             ("say:exam_stop", "FULL STOP", {}), ("say:exam_park", "REVERSE PARKING", {}),
             (("say:exam_pass", 2.0), "YOU GOT YOUR PERMIT", {"y": 760, "size": 100, "color": GREEN})],
    "vehicles": [("label:Car", "CAR", {"size": 180, "small": "1.2 t hatchback"}), ("label:Truck", "TRUCK", {"size": 180}),
                 ("label:Motorcycle", "MOTORCYCLE", {"size": 180})],
    "town": [("label:AI traffic", "LIVING TRAFFIC", {}), ("label:Day and night", "DAY AND NIGHT", {})],
    "weather": [("label:Rain", "RAIN", {"size": 180}), ("label:Night", "NIGHT", {"size": 180})],
    "events": [("label:Ambulance", "AMBULANCE", {}), ("say:ev_2", "A CHILD!", {"color": RED}),
               ("label:Flat tyre", "FLAT TYRE", {}), ("label:Crash damage", "CRASH", {"color": RED})],
    "police": [("label:Speed camera", "TOO FAST?", {}), ("label:Busted", "BUSTED", {"color": RED, "size": 180})],
}


def shout(shots):
    """Gives each shout to the first shot that shows its moment."""
    for take, items in SHOUTS.items():
        for ref, text, style in items:
            for shot in shots:
                if isinstance(shot, Shot) and shot.take == take:
                    a, b = shot.span()
                    if a - 0.2 <= at(take, ref) < b - 1.5:
                        shot.big.append((ref, text, style.get("small", ""), {k: v for k, v in style.items() if k != "small"}))
                        break
            else:
                if any(isinstance(x, Shot) and x.take == take for x in shots):
                    print(f"  note: no shot shows '{text}' ({take} {ref})")
    return shots


# ------------------------------------------------------------------ chapters

def cold_open():
    flashes = [("weather", ("say:wx_2", 3.0)), ("events", ("say:ev_2", 1.0)), ("vehicles", ("label:Motorcycle", 6.0)),
               ("town", ("label:AI traffic", 1.0))]
    shots = [Shot(t, a, (a, 2.4), labels=False, volume=0.7) for t, a in flashes]
    shots.append(Shot("intro", 0.3, 13.0, says=[(1.2, "intro_1")]))
    shots.append(Shot("intro", 13.0, ("say:intro_2", -0.4), zoom=(1.0, 1.08, 0.5, 0.5)))   # before "let's take the exam"
    return shots


def island():
    # the bridges come on screen as the voice says "four bridges"
    return [Shot("island", 0.3, ("segment:highway", -0.7), says=[], mute=True),
            # long enough to reach the tunnel, which the voice names first
            Shot("island", ("segment:highway", 0.5), ("segment:highway", 5.9), says=[(1.6, "isl_2")]),
            Shot("island", "segment:bridges", ("segment:bridges", 5.5))]


def menu():
    m = "menu"
    out = [Shot(m, 0.3, "click:Settings"),
           Shot(m, "click:Settings", "click:Language", zoom=(1.0, 1.2, 0.5, 0.47)),
           Shot(m, ("click:Language", 0.1), "click:Records", zoom=(1.2, 1.2, 0.5, 0.47)),
           Shot(m, "click:Records", "click:Missions", zoom=(1.0, 1.1, 0.5, 0.5)),
           Shot(m, "click:Missions", ("click:4.", 0.2), zoom=(1.0, 1.2, 0.5, 0.5)),
           Shot(m, "cue:at the line", ("cue:at the line", 4.8)),
           Shot(m, ("cue:at the line", 8.0), "end")]
    return out


def exam():
    x = "exam"
    out = [Shot(x, 0.3, ("say:exam_2", -1.0), label_y=300, says=[(0.1, "intro_2")]),
           Shot(x, ("say:exam_2", -1.0), ("say:exam_2", 6.5), zoom=(1.0, 1.45, 0.9, 0.2))]
    if has(x, "say:exam_round"):
        out.append(Shot(x, ("say:exam_round", -2.0), ("say:exam_round", 11.0)))
    for key, before, after in (("exam_turn", 1.0, 6.0), ("exam_views", 0.3, 11.0), ("exam_zebra", 3.0, 6.0),
                               ("exam_light", 3.0, 6.0), ("exam_stop", 3.0, 7.0), ("exam_limits", 0.5, 8.0)):
        if has(x, "say:" + key):
            out.append(Shot(x, ("say:" + key, -before), ("say:" + key, after), label_y=300 if key == "exam_views" else 34))
    out.sort(key=lambda s: at(x, s.a))
    # no stretch twice
    for i in range(1, len(out)):
        prev_end = at(x, out[i - 1].b)
        if at(x, out[i].a) < prev_end:
            out[i].a = prev_end
    out = [s for s in out if at(x, s.b) - at(x, s.a) > 2.0]
    out += [Shot(x, ("say:exam_park", -0.5), ("say:exam_park", 11.0), label_y=320),
            Shot(x, ("cue:handbrake", -6.0), "say:exam_pass"),
            Shot(x, "say:exam_pass", ("say:exam_pass", 9.0))]
    return out


def testing_points():
    r, c = "rules", "checks"
    shots = [Shot(r, 0.3, "segment:tp1"),
             Shot(r, "segment:tp1", ("cue:TP1 faults", 0.3), stamps=[("FAULT:Minor SpeedLimit", "MINOR FAULT · speeding", "minor")]),
             Shot(r, "segment:tp2", ("say:tp2a", 8.4), stamps=[(("say:tp2a", 4.6), "NO FAULT", "good")]),
             Shot(r, "say:tp2b", ("FAULT:Serious StopSign", 3.2), stamps=[("FAULT:Serious StopSign", "SERIOUS FAULT", "serious")]),
             Shot(r, "say:tp3a", ("say:tp3a", 8.4), stamps=[(("say:tp3a", 4.8), "ALLOWED", "good")]),
             Shot(r, "say:tp3b", ("FAULT:Serious RedLight", 3.0), stamps=[("FAULT:Serious RedLight", "SERIOUS FAULT", "serious")])]
    # the three turns: only the turn itself, each with its verdict
    turned = [t for t, k, v in cues(r) if k == "turned"]
    cases = (("tp4a", 6.0, 3.4, 1.0, "MINOR FAULT", "minor"), ("tp4b", 5.0, 3.0, 1.2, "NO FAULT", "good"),
             ("tp4c", 3.6, 5.2, 3.7, "MINOR FAULT", "minor"))
    for t, (key, before, after, stamp, text, kind) in zip(turned, cases):
        shots.append(Shot(r, t - before, t + after, stamps=[(t + stamp, text, kind)], says=[(0.1, key)]))
    shots.append(Split([(r, turned[0] - 1.5, "No signal", "minor"), (r, turned[1] - 1.5, "Signal, then off", "good"),
                        (r, turned[2] - 1.5, "Left on", "minor")], 4.4, "Testing point 4 · Three turns, three verdicts", ""))
    # parking: each pose on its own, then side by side
    for i, (key, text, kind) in enumerate((("tp5", "PASS", "good"), ("tp5b", "FAIL · 15° off", "serious"), ("tp5c", "FAIL · out of the bay", "serious"))):
        shots.append(Shot(c, "say:" + key, ("say:" + key, (8.9, 4.4, 4.9)[i]), stamps=[(("say:" + key, 0.9), text, kind)]))
    shots.append(Split([(c, ("say:tp5", 1.5), "A · PASS", "good"), (c, ("say:tp5b", 1.5), "B · FAIL", "serious"),
                        (c, ("say:tp5c", 1.5), "C · FAIL", "serious")], 4.2, "Testing point 5 · Parking test", ""))
    # the meter close-up and the full view both end before the braking starts (the average drops then)
    shots += [Shot(c, "say:tp6a", ("say:tp6a", 2.4)),
              Shot(c, ("say:tp6a", 2.4), ("say:tp6a", 5.0), zoom=(1.0, 2.3, 0.12, 0.96), label_y=34),
              Shot(c, ("say:tp6a", 5.0), ("say:tp6a", 6.9), label_y=34),
              Shot(c, "say:tp6b", ("say:tp6b", 8.4), zoom=(1.15, 1.4, 0.46, 0.55)),
              Shot(r, "segment:tp7", "say:tp7b", label_y=760, label_x=480)]
    if has(r, "say:tp7b"):
        shots.append(Shot(r, "say:tp7b", ("say:tp7b", 5.2), label_y=760, label_x=480))
    # frame rate: the same drive side by side
    def after5(take):
        m = next(re.search(r"after 5 s: ([\d.]+) km/h, ([\d.]+) m", k + " " + v) for t, k, v in cues(take) if k.startswith("after 5 s"))
        return f"{m.group(1)} km/h · {m.group(2)} m"
    start = next(t for t, k, v in cues("fps30") if k == "say" and v == "tp8")
    start144 = next(t for t, k, v in cues("fps144") if k == "label") + 1.5
    shots.append(Split([("fps30", start, f"30 FPS  ·  after 5 s: {after5('fps30')}", None),
                        ("fps144", start144, f"144 FPS  ·  after 5 s: {after5('fps144')}", None)],
                       13.0, "Testing point 8 · Same drive, same result", "", says=[(0.2, "tp8")], reveal=7.0))
    return shots


def town():
    shots = scenes("town", 0.3, ("label:Day and night", 8.5))
    for s in shots:
        s.mute = at("town", s.a) > at("town", "label:Day and night") - 0.5      # seen from the air
    return shots


def vehicles():
    v = "vehicles"
    return [Shot(v, 0.3, ("label:Car", 2.5)),
            Shot(v, ("label:Truck", -0.2), ("label:Truck", 5.0)),
            Shot(v, ("label:Motorcycle", -0.2), ("label:Motorcycle", 5.4)),
            Split([(v, ("label:Car", 0.1), "Car", None, 0.42), (v, ("label:Truck", 0.1), "Truck", None), (v, ("label:Motorcycle", 0.1), "Motorcycle", None)],
                  8.1, "Every vehicle", "Its own engine sound, mass and cameras", says=[(0.0, "veh_3")])]


def weather():
    w = "weather"
    return [Shot(w, 0.3, "label:Wipers"),
            Shot(w, "label:Wipers", ("label:Wipers", 6.0), label_y=300),
            Shot(w, "label:Night", ("label:Night", 8.0), grade=NIGHT)]


def events():
    v, p = "events", "police"
    return [Shot(v, 0.3, 4.4),                                                             # chapter title
            Shot(v, ("label:Ambulance", -0.1), ("cue:ambulance passed", -0.5), volume=1.6, duck=0.6),
            Shot(v, ("say:ev_2", -2.0), ("segment:flat", -0.15)),                            # the ball, the child, the stop
            Shot(v, "label:Flat tyre", ("cue:repaired", -0.2)),
            Shot(v, ("label:Crash damage", 0.1), ("label:Crash damage", 8.8)),
            Shot(p, "endcard", "segment:chase"),
            Shot(p, "segment:chase", ("segment:chase", 3.8), volume=1.5, duck=0.55),
            Shot(p, ("segment:chase", 6.4), ("segment:chase", 9.5), volume=1.5, duck=0.55),   # while it is still moving
            Shot(p, ("label:Busted", -0.2), ("label:Busted", 7.5), volume=1.6, duck=0.6)]


def outro():
    o = "outro"
    return [Shot(o, 0.3, "label:Graphics: Low", says=[], mute=True),
            Shot(o, "label:Graphics: Low", ("say:outro_1", -1.0), mute=True),
            Shot(o, ("say:outro_1", -1.0), "end", grade=NIGHT, mute=True)]


CHAPTERS = [("00_open", cold_open), ("01_island", island), ("02_menu", menu), ("03_exam", exam), ("04_tests", testing_points),
            ("05_town", town), ("06_vehicles", vehicles), ("07_weather", weather), ("08_events", events), ("09_outro", outro)]

if __name__ == "__main__":
    wanted = sys.argv[1:]
    chosen = [(n, f() if n == "00_open" else shout(f())) for n, f in CHAPTERS if not wanted or n.split("_")[1] in wanted]
    out = os.path.join(E.WORK, "slice.mp4") if wanted else os.path.join(E.D, "DrivingPermit_Demo.mp4")
    E.build_film(chosen, out)
