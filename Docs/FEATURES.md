# Feature reference

Every feature in detail, with the class that does it. Back to the [README](../README.md).

## Vehicles, traffic, town and rendering

| Feature | What it is | Cost on a weak PC |
|---|---|---|
| Low-poly car | Blender model (1,792 tris outside + 1,032 for the cockpit), one 64 px palette texture, real wheels, lamp lenses (`Art/Car`, `Tools/blender_build_car.py`) | 1 material, 1 texture |
| Car audio | Engine idle + load loops, pitch from a pretend gearbox (`EngineSoundModel`). Tyres (`TyreAudio`): a screech loop for sideways sliding and a low scrub loop for locked or spinning wheels, driven only by wheel slip (`TyreSlipSound`), never by key presses | 4 AudioSources, ADPCM mono |
| Car physics | Low centre of mass + anti-roll bars (`VehicleStability`), steering lock 32 deg at 10 km/h down to 6 deg at 80 (`SteeringLimit`), ABS on every wheel (`AbsChannel`) | a few raycasts per wheel (WheelCollider) |
| Minimap + satnav | Round heading-up minimap (top-right), blue exam-route line, turn-by-turn panel: arrow, distance, what to do (`RouteGuide`, `RouteNavigator`, `Minimap`, `RouteInstructionDisplay`). Off-route warning. Route = the suggested exam route below | 1 camera at 256 px, no shadows / post-FX; every other frame on Low |
| Car lights | Headlights (L), tail lights with headlights, brake lights, reverse lights (`TailLights`) | material swap only on change |
| AI traffic | 20 cars in 6 colours (no school sign) on a lane network generated from the roads: 137 one-way lanes, curved turns, an anticlockwise roundabout ring, U-turns at dead ends (`TrafficBuilder`, `TrafficNetwork`). Each car (`AICar`) uses the Intelligent Driver Model (`FollowingModel`): keeps a time gap to the car ahead, stops at red (and at amber when it can), makes a 1 s full stop at STOP signs, gives way at occupied zebras, stops for the player's car and pedestrians on its path, takes one junction at a time (`JunctionReservations`), slows before bends, indicates before turns, brake lights, lamps at night. Being hit while standing still, or by an AI car, is not your fault | kinematic bodies (no wheel physics), 1 overlap query per car per step, no per-frame allocations |
| Bigger town | South Road, Market Street (30, school zone), Mill Street (40), East/West Streets extended, 8 new STOPs, 2 new zebras, 7 new turn zones | static, batched |
| Buildings | Generated meshes with real window bays, shop fronts, doors, floor bands, parapets, rooftop units; one 256x128 facade atlas | 4 materials total |
| Day / night | `DayClock` (pure C#) + `DayNightCycle`: 24 real minutes per day, sun/moon, sky, ambient, fog. F8 skips 3 h | 1 directional light |
| Street lamps | 56 lamps; emissive heads and additive "light pool" quads at night (`NightLights`); some windows light up | 0 real-time lights |
| Post-processing | Bloom, Neutral tonemapping, light colour grade, vignette (`Assets/Generated/TownPostFX.asset`); off on Low, high-quality bloom on High | see Graphics quality |
| Civilians | 28 low-poly people (about 500 tris each, 8 looks: trousers, shorts or skirts in colours that stand out from the asphalt, short or long hair, a bun or a cap, backpacks, four skin tones, heights 0.94 to 1.04) on a baked NavMesh of the pavements; they wander, sometimes cross at zebras (never straight back over the one they just used), and wait at the kerb unless the car could stop comfortably (more than 4 s away) or is already waiting. Blender models (`Tools/blender_build_civilians.py`) with hip, knee, ankle, shoulder and elbow joints, hands, faces. Walk cycle computed, not hand-keyed (`CivilianAnimation`): each foot is planted for 58 % of the stride and swings for the rest, two-bone inverse kinematics turns the foot path into hip and knee angles (knee 2 to 65 deg), the heel lifts before toe-off, the body bobs twice per stride, the arms swing against the legs with the elbows bending. An Animator with a 1D blend tree (Idle at 0, Walk at 0.6 m/s) is fed by `NavMeshAgent.velocity` and played at speed / (1.4 m/s x height) so the feet do not slide (`CivilianAnimator`). The scripted zebra-crossing pedestrian is one of them (orange top, red cap) instead of the old blue capsule; it turns round on the kerb, crosses only when it is safe, then stays on the far pavement 15 to 30 s. A car that waited for the last walker gets a 7 s turn in which nobody steps out (`ZebraCrossing.MayStepOut`) | think 4x/s, Animator culls itself off-screen, one material |
| Truck and motorcycle | Press V when stopped to drive the car, a box truck (1,646 tris + 870 for the cab interior, 4.5 t, slow, heavy brakes, diesel sound) or a motorcycle with its rider (1,272 tris, 250 kg, twin-cylinder sound). Both are Blender models (`Tools/blender_build_vehicles.py`, `Art/Vehicles`). The motorcycle runs on 2 WheelColliders; its body is held upright by a roll stabiliser while the model and rider lean into turns by atan(v x yaw rate / g), the fork turns about a raked steering axis, the rider puts a foot down when stopped (`BikeController`). Same exam, HUD, minimap and camera for all three (`VehicleSwitcher`) | the unused vehicles are switched off; 1 palette texture for both |
| Camera views | Tab cycles three views (`CameraFollow`). Chase: third person, smoothed. Driver's seat: first person from the driver's eye inside a modelled cockpit: dashboard, two dials, a speedometer needle that follows the speed, a steering wheel that turns 14:1 with the front wheels (18:1 in the truck), seats, pillars, roof lining, mirror (`CockpitInstruments`). The car and truck cockpits are part of their Blender models; the motorcycle view hides the rider and shows the bars and mirrors. Front: on the bonnet / nose. The camera is fixed to the vehicle in the cockpit views, only pitch and roll are damped (and the motorcycle view keeps the horizon level while leaning); the driver glances into turns | the cockpit (about 1,000 tris, no shadows) is only switched on in the driver's view |
| Truck engine sound | A 6-cylinder diesel built from its firings (`Tools/gen_truck_and_brake_audio.py`): each firing is an exhaust pulse ringing the muffler (~55 Hz), the pipe (~125 / 260 Hz) and the shell; each cylinder is a little different, which gives the slow "lope" of a big diesel; a short knock on the block gives the diesel clatter; an intake roar under load. Recorded at 800 and 1600 rpm (off and on the throttle) and cross-faded by rpm on a log scale, so no clip is pitched more than about 1.4x (the old one went to 2.1x and sounded like a toy). A turbo whistle spools up when pulling (`CarAudio`) | 5 extra loops for the truck only |
| Motorcycle ride | Rides like a bike (`BikeLean`, `BikeController`): the steering keys ask for a lean, the bike rolls into it with inertia (up to 90 deg/s), and the lean sets the front-wheel angle of a balanced turn, delta = atan(L g tan(lean) / v^2), so the path radius matches the lean (test: 14.2 m driven vs 14.0 m balanced at 40 km/h). More lean is allowed the faster you go; at walking pace the bars turn directly. The bars push briefly the other way as a lean starts (countersteer). The fork dives under braking and squats under throttle, the rider tucks in at speed and hangs into turns, engine braking is on the rear wheel only, traction control holds rear-wheel spin, the chase camera leans 30 % with the bike | pure C# model, a few float ops per step |
| Brake sounds | Per vehicle (`BrakeAudio`, decided by `BrakeSoundModel`): pads squeal in the last few km/h of some stops (car 2.9 kHz disc, truck lower drum, motorcycle small and high); the ABS modulator buzzes while ABS works (truck: air valves chuffing); truck air brakes hiss when the pedal comes up after a real stop, a big "chk-PSSHHT" when the parking brake is set and a soft hiss when it is released; the car's handbrake ratchets. Tyre screech and scrub are pitched per vehicle (lower for the truck's big tyres, higher for the motorcycle) | 2 loops + 1 one-shot source per vehicle |
| HUD and font | All text in Barlow (SIL Open Font License, `Assets/Fonts/Barlow/OFL.txt`), a road-sign style typeface, as dynamic TMP font assets with French accents (`Editor/HudStyle`). The HUD is dark rounded cards that never overlap, checked by a test on 16:9, 4:3, 21:9 and 1366x768 screens: exam clock and fault counts (top-left), controls card that folds to "F10 Show controls" (`HelpPanel`), fault toast with a yellow / red bar (top-centre), minimap and satnav (top-right), debug readouts (bottom-left), indicators and lights (bottom-centre), speed with a speed-limit roundel that turns red when you are too fast (bottom-right). Cards size themselves to their text and shrink the text on narrow screens (`HudCard`) | 1 font atlas per weight, sprites 64 px |
| Result screen | Full-screen panel; the HUD is hidden behind it. Left: PASSED / FAILED, why, three tiles (time, minor, serious), the numbered fault list (time, SERIOUS / minor, rule, what happened; shrinks to fit 14+ faults), a Restart key, and one line saying where the report file was saved. Right: the fault map with the same numbers | built once, shown at the end |
| Road signs | Real sign faces painted in code (`HudStyle.SignMaterial`): the blue pedestrian-crossing sign (walking figure on a zebra) on the kerb at both ends of every zebra, a red octagonal STOP sign, the blue roundabout sign with three anticlockwise arrows; grey metal backs. Replaces the old white boards that said "ZEBRA" and "ROUNDABOUT" | 256 px textures, alpha-clipped quads |
| Graphics quality | Three tiers, chosen automatically so the game runs on any computer (`GraphicsQuality`). At start the hardware picks one (`GraphicsTierPicker`): no real GPU, under 6 GB RAM or basic integrated graphics (Intel HD / UHD, small AMD APUs) = Low; strong integrated (Iris Xe, Radeon 680M+, Apple M) or a 2.5 GB+ card = Medium; a 6 GB+ card with 6+ CPU threads = High; a screen above 2560x1600 costs one tier. Then real frame times correct it (`FrameRateGovernor`): under 40 fps for 3 s = one tier down, over 100 fps for 10 s = one tier up, never back up to a tier that was too slow; loading hitches and an F1 / F2 frame-rate lock are not counted as slowness. F9 cycles AUTO, LOW, MEDIUM, HIGH; the command line `-graphics low|medium|high|auto` forces one. Each tier is a quality level with its own URP asset (`Editor/GraphicsTiers`, `Assets/Settings/Graphics*_RPAsset`). Low: 85 % render scale with FSR upscaling, no HDR, hard sun shadows (1 cascade, 40 m), no post-processing or anti-aliasing, 360 m view. Medium: full resolution, HDR, soft shadows (2 cascades, 60 m), bloom and tonemapping, FXAA, 520 m view. High: soft shadows (4 cascades, 90 m), screen-space ambient occlusion (contact shade under cars and at wall feet), SMAA, high-quality bloom, up to 8 lights per object, 620 m view. Fog is on in every tier and ends just before the view distance, so nothing pops in. Measured on Intel UHD Graphics (the development laptop) at 1920x1080, camera only: Low 6.3 ms, Medium 11.1 ms, High 18.8 ms per frame | the governor costs a few float ops per frame |
| Parking lot | Two rows of bays (front row with an accessible bay), kerbs, a hedge, 5 planters with low-poly trees (20-triangle crowns), 4 lamps lit at night, pavements on three sides that civilians walk on, a blue P sign, a pay machine, a bin. Parked: 10 low-poly cars in the 6 traffic colours (some reversed in, none perfectly straight), a delivery truck and a motorcycle on its side stand. The test bay, its cones and its free neighbours are unchanged (`TownBuilder.ParkingLot`) | static batched, one box collider per parked vehicle |

Exam rules for civilians: hitting one is a Serious collision fault; a civilian walking into a
stopped car is not a fault; a civilian on a zebra makes it "occupied" like the scripted pedestrian.

Rebuild everything with `Driving Permit > Rebuild Town` (also re-bakes the NavMesh).
New code: `Rules/DayClock`, `Rules/EngineSoundModel`, `Car/CarAudio`, `Car/TailLights`,
`World/DayNightCycle`, `World/NightLights`, `Civilians/*`, `Editor/TownArt`, `Editor/CarModelSetup`,
`Vehicle/*` (incl. `CockpitInstruments`), `CameraRig/CameraFollow` (views), `UI/VehicleNameDisplay`, `Editor/TownBuilder.Vehicles`, `Editor/TownBuilder.ParkingLot`, `Editor/CivilianAnimation`,
`Editor/HudStyle`, `UI/HudCard`, `UI/HelpPanel` (and a rewritten `UI/ReportScreen`), `Rules/BrakeSoundModel`, `Car/BrakeAudio`, `Rules/BikeLean`,
`Rules/ZebraYield`, `Rules/GraphicsTierPicker`, `Rules/FrameRateGovernor`, `World/GraphicsQuality` (replaces `DebugTools/GraphicsToggle`), `Editor/GraphicsTiers`.
Sounds are synthesised in code: `Tools/gen_car_audio.py` (car, tyres, motorcycle) and
`Tools/gen_truck_and_brake_audio.py` (truck, brakes); rerun them to regenerate `Assets/Audio`.

Credits: Barlow font, copyright 2017 The Barlow Project Authors (github.com/jpt/barlow), SIL Open Font License 1.1 (`Assets/Fonts/Barlow/OFL.txt`).

## Game features

| Feature | What it is |
|---|---|
| Menu and modes | Main menu and pause menu built at runtime (`Game/GameMenu`). Exam (as before), Free drive (no route, no examiner end, fuel counts) and three Missions (`Game/Missions`, `Game/ModeDirector`): "Park it" (car, reverse-park in 40 s), "Market delivery" (truck, 75 s) and "Bike courier" (motorcycle, 60 s). A tall blue beam marks the goal. Stars: 3 for clean and in time, fewer for slow or faults (`Rules/Scoring`) |
| Records | Best stars per exam / mission, total distance, the faults you make most (`Game/Records`, saved in PlayerPrefs) |
| Settings | French / English menus, volume, graphics, mouse look speed, rain, radio station, examiner voice (`Game/GameSession`) |
| Free look | Hold the right mouse button and move the mouse to look around (cockpit: 120 deg each side, 60 up / down); the view drifts back to the front 1.5 s after you let go. Gamepad: right stick. In chase view the camera widens a little with speed |
| Rear camera and mirror | Reverse gear shows a parking camera with guide lines and distance beeps; in the driver's seat a rear-view mirror shows the road behind (`CameraRig/RearViews`) |
| Red light | Fairer: a little over the line when you stop is Minor, only driving through is Serious |
| Motorcycle | Quicker lean changes, tighter turns at walking pace, holds its line in a turn |
| Fuel | Car 45 L, truck 120 L, motorcycle 14 L; the gauge drops with engine load; an empty tank cuts the engine. The petrol station is west of the centre (x -66, z -21): stop under the canopy to fill up (`Game/FuelSystem`) |
| Rain | F11 or the menu: rain particles, rain sound, wet shiny road, grey sky, 28 % less tyre grip (`Game/WeatherSystem`) |
| Radio | Two stations, "City FM" and "Chill Wave", made in code (`Tools/radio.py`); quieter while the examiner talks (`Game/RadioPlayer`) |
| Examiner voice | Spoken instructions and fault calls in English and French, made with a natural neural voice (`Tools/voice_neural.py`, `Assets/Audio/Voice`, `Game/ExaminerVoice`). French lines have their own clips (`voice_fr_*`); a missing one falls back to English |
| City bus | A 10.5 m blue bus joins the traffic: slower, and it pulls up for about 7 s every 180 m or so (never in or near a junction), like a bus stop (`AICar` bus mode, `Editor/TrafficBuilder.Special`) |
| Ambulance | About every 3 minutes (first after 70 s) an ambulance with flashing blue lights and a two-tone siren comes up behind you. Slow down: it moves out and goes round you. Keep driving in its way and it is a Minor fault (`Traffic/AmbulanceDispatcher`, `Traffic/EmergencyVehicle`, `Rules/EmergencyRule`). In the exam; in free drive only with the setting "Police and ambulance in free drive" (off by default). Not in missions |

## Realism

| Feature | What it is |
|---|---|
| Start check | Before you pull away in the exam: belt on (B), left indicator, a look over your left shoulder. A sticky tip lists what is missing; pulling away without them is one Minor. Driving without the belt later is one Minor (`Rules/StartCheckRule`) |
| Shoulder check | Indicate and turn: look to that side (right mouse / right stick) in the 7 s before the turn. First miss: a reminder only, then Minor, at most 2 (`Rules/ShoulderCheckRule`, `Rules/LookHistory`) |
| Night headlights | Driving in the dark without lights for 15 s is one Minor (`Rules/HeadlightRule`) |
| Test ground | South of the Avenue: a hill with a stop line and a parallel-parking gap between two parked cars (`World/TestGround`). Missions 4 "Hill start" and 5 "Parallel park". Rolling back over 0.5 m is Minor, over 2.5 m Serious (`Rules/HillStartRule`). A car now rolls back on a slope when you let go of every pedal |
| People on foot | More walkers at the zebras, plus a child who sometimes runs out after a ball, far enough ahead to stop if you watch your speed (`Game/ChildDash`) |
| Speed cameras and police | Four cameras flash if you pass more than 5 km/h over the limit. In Free drive, with "Police and ambulance in free drive" on, a police car then comes up behind you: stop and you get a fine (300 / 400 / 700 DH), keep going and it doubles (`Game/SpeedCamera`, `Game/PoliceDispatcher`) |
| Breakdown | A front tyre can go flat: the car pulls to one side. Stop and put the hazards on (G); roadside help changes the wheel. Not stopping in 25 s, or no hazards, is Minor (`Game/Breakdowns`, `Rules/BreakdownRule`) |
| Car damage | Hard hits dent the body, cost power and make smoke past one third. The petrol station repairs it (`Game/CarDamage`) |
| Manual gearbox | Settings > More settings > Gearbox: R, N, 1 to 5 with a clutch. Change gear with the clutch down; stop in gear without it and the engine stalls (hold the clutch 1 s to restart). Some gas helps you pull away (`Rules/ManualGearbox`) |
| Wipers | In rain, drops build up on the windscreen in the driver's seat; K turns the wipers on and they sweep it clear (`Game/Wipers`) |
| Wheel pedals | Settings > More settings > Wheel pedals: press throttle, brake, then clutch once and the game learns your pedal axes (`Game/PedalSetup`). Not tried on a real wheel |
| Left door mirror | In the driver's seat a small door mirror sits on the left (`CameraRig/RearViews`) |
| Fault replay | On the report, click a numbered dot on the map: the car's path from 5 s before the fault plays again in the map's place (`UI/FaultReplay`) |
| Badges | 11 badges (first pass, clean pass, rain, night, hill, parallel, ambulance, child...), shown in Records (`Rules/Badges`) |

### Windows build and self-test

`Driving Permit > Build Windows game` (or `-executeMethod PlayerBuild.BuildWindows`) writes
`Builds/Windows/DrivingPermit.exe`. Start it with `-autoplay -autoplayOut <folder>` and it drives
a short tour on its own (drive, cockpit view, look left, reverse, rain, ambulance, menu), saves a
screenshot at each step, writes the frame rates to `autoplay.txt` and quits (`Game/AutoplayTour`).

## A bigger, livelier town

| Feature | What it is |
|---|---|
| Floating island | The town sits on a floating rock island with clouds, an edge barrier and a highway ring road (90 km/h) round it. Blender props: rock underside, tunnel, bus shelters, market stalls, fountain, petrol station (`Editor/TownBuilder.Round5Map`, `Tools/blender_build_props.py`) |
| River and bridges | A river runs north to south on the west side; Boulevard, North Road and the ring cross it on bridges |
| Tunnel and hill | A tunnel through a terraced hill on the east side of Boulevard, with lamps and a highway petrol station |
| More roads | Mill Street and Market Street go on to the north ring, North Road to the west ring, Rue East to the east ring; a second signalised crossroad on Rue East; outer rows of buildings fill the margins |
| Police chase | Speed-camera or reckless offences start a 3-star chase. They head for you, match your speed and catch up, roadblocks appear ahead, and stopping next to them is a bust. Lose them (out of sight and 130 m away) and a "LOSING THEM" countdown runs, then the chase ends (`Game/PoliceDispatcher`, `Traffic/AICar` pursuit mode) |
| Solid ambulance | The ambulance is a real obstacle: hit it and it is your fault |
| Town life | Skid marks, honking traffic, pedestrians that jump at a horn or a very fast car and open umbrellas in the rain, a park with pond and trees, birds, bus shelters with waiting queues (`Civilians/BusStop`) |
| Damage you can see | Crashes darken the body and can break a headlamp; an AI car that is hit stops with its hazards on for a few seconds (`Game/CarDamage`, `Car/Headlights`) |

## Technical edge cases

- Speed is |velocity| x 3.6; "stopped" means under 0.5 km/h, because a physics car never reads exactly 0.
- Driving straight through a junction with the indicator on can give "indicator left on".
- The roundabout checks the indicator on exit only.
- AI cars cross a junction one at a time and wait behind a parked player (only the ambulance goes round).
- The fault replay moves only your car.
- The exam parking bay is sized for the car: the truck does not fit.
- Wheel pedals have not been tested on real hardware.
- In the Editor, turn off VSync in the Game view, or F1 / F2 cannot change the frame rate.
- After moving roads by hand, run Rebuild Town again, or civilians walk on the old NavMesh.
