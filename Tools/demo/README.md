# Demo video pipeline

The video is filmed from the real game, then edited by script. Nothing is cut by hand.

| Step | Command (Git Bash, from the project folder) | Result |
|---|---|---|
| 1. Voice lines | `python Tools/demo/narration.py --out ../DrivingPermit-Demo/narration` | one wav per line and `durations.txt` |
| 2. Music | `python Tools/demo/montage/jazz.py ../DrivingPermit-Demo/music_jazz.wav` | the background track |
| 3. Copy code to the filming copy | `bash Tools/demo/montage/sync.sh` | `../DrivingPermit-work` matches the project |
| 4. Film chapters | `bash Tools/demo/montage/film.sh intro exam` | `takes/<chapter>.mp4` and `.timeline.txt` |
| 5. Edit | `python Tools/demo/montage/plan.py` | `DrivingPermit_Demo.mp4` |
| 6. Detailed video to hand in | `python Tools/demo/montage/share.py` | `DrivingPermit_Demo_Detailed.mp4` (whole film) |
| 7. Trailer | `python Tools/demo/montage/trailer.py` | `DrivingPermit_Demo_Short.mp4` (about 90 s, its own music from `trailer_music.py`), `DrivingPermit_WhatsApp.mp4` (under 16 MB) |

Chapters: `intro exam rules checks fps30 fps144 town vehicles weather events police island menu outro`.

- `narration.txt`: every voice line. The game times each scene from the length of its line.
- `montage/plan.py`: the storyboard (which part of which take, in which order, which stamps).
- `montage/engine.py`: titles, badges, verdict stamps, big words, dissolves, voice, subtitles, music.
- `montage/speech.py`: finds the examiner's lines in a take, so they are muted while the narrator talks.
- In the game: `Assets/Scripts/Game/Demo/` plays each chapter by itself; `Assets/Editor/DemoRecording/`
  records it (compiled only when the Unity Recorder package is installed).

**Needs:** Python 3 with `pillow`, `numpy` and `edge-tts`; `ffmpeg`; Git Bash. The filming copy is a
second copy of the project (`git worktree add ../DrivingPermit-work`) with the Unity Recorder package.
Set `DEMO_DIR`, `FILM_PROJECT` or `UNITY` to use other folders.
