<div align="center">

# Driving Permit

**A driving-exam simulator built in Unity, with a virtual examiner that watches every move.**

![Unity](https://img.shields.io/badge/Unity-6.3_LTS-000000?logo=unity&logoColor=white)
![C#](https://img.shields.io/badge/C%23-9-239120)
![URP](https://img.shields.io/badge/Render-URP-2c5bb4)
![Tests](https://img.shields.io/badge/automated_tests-229-2ea44f)

![The town on its floating island](Docs/images/hero.jpg)

</div>

The learner drives through a small town: speed zones, stop signs, traffic lights, zebra crossings,
a roundabout and a reverse-parking test. The examiner records minor and serious faults, then gives a
report (pass or fail) with a map of where each fault happened.

**Contents:** [Highlights](#highlights) · [Screenshots](#screenshots) · [How to play](#how-to-play) ·
[Controls](#controls) · [Exam rules](#exam-rules) · [Architecture](#architecture) ·
[Testing](#testing) · [Known bugs](#known-bugs-and-limitations)

## Highlights

| | |
|---|---|
| **Full exam** | Start check, guided route with satnav, live fault calls by a spoken examiner, reverse parking, result screen with fault map and replay |
| **Five missions** | Park it, market delivery, bike courier, hill start, parallel park |
| **Three vehicles** | Car, box truck and motorcycle, each with its own physics, sounds and cockpit |
| **Living town** | AI traffic with a city bus, civilians who walk and cross, ambulance, speed cameras, police chases |
| **Surprises** | A child running after a ball, a flat tyre, crash damage |
| **Weather and time** | Day and night cycle, rain with less grip, wipers, headlights |
| **For everyone** | English and French, keyboard (QWERTY and AZERTY), gamepad and wheel, automatic graphics tiers for weak PCs |

## Screenshots

| | |
|---|---|
| ![Driving the exam](Docs/images/exam.jpg) | ![Result screen with fault map](Docs/images/report.jpg) |
| *The exam: satnav, minimap, speed limit* | *The report: every fault, time and place* |
| ![Zebra crossing](Docs/images/zebra.jpg) | ![Truck and motorcycle](Docs/images/vehicles.jpg) |
| *Give way at the zebra crossing* | *Car, truck and motorcycle* |
| ![Rain at night](Docs/images/rain.jpg) | ![Police chase](Docs/images/police.jpg) |
| *Rain, night and wipers* | *Speed cameras and police* |

More views in [`Screenshots/`](Screenshots/).

## How to play

**Requirements:** Unity **6000.3.28f1** (Unity 6.3 LTS) with the Universal Render Pipeline.

1. Clone the repository (or unzip the project) and open the folder in Unity Hub.
2. Open `Assets/Scenes/Town.unity` and press **Play**.
3. Pick **Exam**, **Free drive**, **Missions**, **Records** or **Settings** in the menu. **Esc** pauses.
4. In the **Exam**, drive the route while respecting the signs, lights and speed limits, park at the end and
   read your report. One serious fault or five minor faults fail.

**Windows build:** `Driving Permit > Build Windows game` writes `Builds/Windows/DrivingPermit.exe`.
Run it with `-autoplay -autoplayOut <folder>` for a self-test tour that saves screenshots and frame rates.

**Suggested exam route:** start on the Avenue (50 zone), zebra crossing, traffic lights, roundabout
(first exit, right indicator), Rue East (30 zone), right into East Street, stop at the STOP sign, right,
lights again, left into the parking lot, reverse into the bay with the orange cones, then pull the
handbrake. Press **Enter** to finish early, **R** to restart.

## Controls

Keys are physical positions, so W is Z on AZERTY and A is Q.

| Action | Keyboard (QWERTY / AZERTY) | Gamepad |
|---|---|---|
| Throttle | W / Z, Up | Right trigger |
| Brake, then reverse when stopped | S, Down | Left trigger |
| Steer | A D / Q D, Left Right | Left stick |
| Handbrake (also "parking done") | Space | B / Circle |
| Indicator left / right | X / C | LB / RB |
| Look around | Hold right mouse button | Right stick |
| Lights / hazards / wipers | L / G / K | Y / Triangle (lights) |
| Seatbelt / horn | B / H | D-pad down / left stick press |
| Camera: chase, driver, front | Tab | Right stick press |
| Change vehicle (when stopped) | V | D-pad up |
| Rain / radio | F11 / N | D-pad left / right |
| Menu / finish exam / restart | Esc / Enter / R | Start (finish), Select (restart) |

Manual gearbox (turn it on in Settings): E / Q to change gear (E / A on AZERTY), Left Shift for the
clutch. Wheel pedals are set up once in `Settings > More settings > Wheel pedals`.

<details>
<summary><b>Testing keys</b> (frame rate, teleports, parking poses)</summary>

F1 = 30 fps, F2 = 144 fps, F3 = unlimited, F4 = reset trip meter, F5 / F6 / F7 = parking poses A / B / C,
F8 = time of day +3 h, F9 = graphics AUTO / LOW / MEDIUM / HIGH, F10 = controls card.

| Key | Teleport spot |
|---|---|
| 1 | Start, Avenue, 50 zone |
| 2 | 40 m before the traffic light (northbound) |
| 3 | 40 m before the STOP (East Street, southbound) |
| 4 | Rue East, 30 zone (before the right turn) |
| 5 | Parking lot aisle |
| 6 | Before the roundabout |
| 7 | Boulevard westbound, before the parking entrance |
| 8 | South Road eastbound |
| 9 | Market Street northbound, 30 zone |

</details>

## Exam rules

**Fail** with 1 serious fault, or 5 or more minor faults. Otherwise **pass**.

| Rule | Fault |
|---|---|
| Speed limit | More than 2 km/h over for over 1 s: one **minor** per episode. More than 20 km/h over: **serious** |
| STOP sign | No full stop (under 0.5 km/h) in the 12 m before the line: **serious** |
| Red light | Driving through on red: **serious**. Stopping slightly over the line: **minor**. Fresh amber is allowed |
| Indicator | Turning or leaving the roundabout without it, or leaving it on: **minor** |
| Collision | Under 8 km/h: **minor**. 8 km/h or more, or any pedestrian: **serious** |
| Pedestrian | Driving into the path of someone on a zebra: **serious** |
| Reverse parking | Not fully inside, over 10 degrees off, drove in forwards or touched a cone: **minor** |
| Start and shoulder checks | Belt, indicator and a look before pulling away or turning: **minor** |
| Headlights, hill start, ambulance, breakdown | Dark without lights, rolling back, blocking an ambulance, ignoring a flat tyre: **minor** (rolling back over 2.5 m is **serious**) |

The report lists every fault with its time (mm:ss.s) and place (x, z), and is saved to
`%USERPROFILE%/AppData/LocalLow/DefaultCompany/DrivingPermit/Reports/`.

## Architecture

```
Input -> CarInput -> CarController / BikeController -> WheelColliders
Rigidbody -> CarState (speed, stopped, indicator, heading)

Road markers (zones, lines, crossings) -> RoadSensor on the car ->  Checkers
                                                                      |
                                                      plain C# rules (IRule)
                                                                      |
                                        Examiner -> HUD, voice, report, fault map
```

The key idea: **every exam rule is plain C#** (`Assets/Scripts/Rules`, assembly `DrivingPermit.Rules`),
with no `MonoBehaviour`, so it is tested without pressing Play. Unity scripts only feed the rules and
show the results. The whole town is generated and wired by one editor command,
`Driving Permit > Rebuild Town`.

| Folder in `Assets/Scripts` | What it does |
|---|---|
| `Rules` | Exam rules, scoring, badges and other pure logic |
| `Exam` | Checkers that turn world events into rule calls, exam flow, report file |
| `Car`, `Vehicle` | Driving, sounds, lights, truck and motorcycle physics |
| `Traffic`, `Civilians` | AI cars, bus, ambulance, pedestrians |
| `World` | Road markers, traffic lights, parking bay, day and night, graphics tiers |
| `Game` | Menu, modes, missions, police, weather, fuel, damage, demo recording |
| `UI`, `Navigation`, `CameraRig` | HUD, result screen, minimap and satnav, cameras |

Full details of every feature: [`Docs/FEATURES.md`](Docs/FEATURES.md).
How the demo video is filmed and edited: [`Tools/demo/`](Tools/demo/).

## Testing

Run in `Window > General > Test Runner`:

- **EditMode, 139 tests:** the rules and models, no Play needed.
- **PlayMode, 90 tests:** the real town, real triggers, a virtual keyboard.

| Testing point | Status | How it is checked |
|---|:-:|---|
| 55 km/h in a 50 zone for 3 s gives one speeding fault, not one per frame | ✅ | EditMode at 100, 30 and 144 steps per second; PlayMode gives exactly 1 fault |
| Rolling through a stop line at 3 km/h is a fault; a full stop is not | ✅ | EditMode and PlayMode: 3 km/h gives 1 serious fault, a full stop gives 0 |
| Entering on amber close to the line is allowed; on red it is a serious fault | ✅ | EditMode and PlayMode at the crossroad |
| Turning without an indicator is a fault, and so is leaving it on | ✅ | EditMode (6 cases) and PlayMode right turn |
| The parking test passes and fails correctly on 3 hand-placed positions | ✅ | Poses A (3°, centred) passes; B (15°) and C (2.5 m out) fail. Keys F5 / F6 / F7, then Space |
| No sideways slide at low speed; km/h matches distance over time | ✅ | PlayMode: within 5 %, at most 1.0 m/s sideways in a full-lock turn. Key F4 |
| The report lists every fault with time and place; the decision follows the thresholds | ✅ | EditMode: 1 serious fails, 4 minor pass, 5 minor fail |
| Same behaviour at 30 and 144 fps | ✅ | Movement uses `FixedUpdate` or `Time.deltaTime`. Keys F1 / F2 |

## Known bugs and limitations

What I noticed while playing my own game, and what is still not as good as I would like:

- **Motorcycle.** The physics took the most work. It leans and turns much better now, but it still cannot fall over.
- **Pedestrians.** At first they felt dumb: I got a serious fault even when the person had already walked away.
  That is fixed, but they are still simple. They cross only at zebras, and in a crowd two can overlap.
- **Police.** At first they drove right past me without stopping me. They are smarter now, but they follow the
  roads only, so leaving the road can lose them.
- **Sirens.** The police and ambulance sirens were really annoying. They are softer now and off in free drive
  unless you turn them on, but the sound is still basic.
- **Car damage.** At first it felt imaginary. Dents and power loss now follow how hard the hit is, but it is
  not a real crash simulation.
- **Graphics.** I wanted the game to run on any computer, so the town stays low-poly: building windows are
  painted textures, not real geometry.
- **Map.** I filled the empty areas and closed the tunnel that led into the void. The ring highway and the
  tunnel are only for driving around: no exam rule uses them.
- **Radio.** The in-game music is simple, made by code. I did not like it enough to put it in the demo video.

## Credits

Barlow font © 2017 The Barlow Project Authors, [SIL Open Font License 1.1](Assets/Fonts/Barlow/OFL.txt).
Models are built with the Blender scripts in `Tools/`; engine, tyre and brake sounds are synthesised in
code; the examiner uses Microsoft neural voices, generated once and played offline.
