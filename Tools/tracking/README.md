# Team camera bridge: adds mouth opening (Face Landmarker)

The instructor starter's camera bridge lives in `DigiPhantStarter/Tracking/`, a separate clone that this
repository ignores. These are the team's versions of `bridge.py` and `test_bridge.py`. Compared with the starter,
they also run MediaPipe **Face Landmarker** (up to four faces) and send the widest mouth opening (`jawOpen`
blendshape, 0 closed to 1 wide open) to Unity, so any performer can trigger it as `"face": {"jawOpen": ..., "confidence": 1}`.

In Unity, `ElephantFaceActions` (on *DigiPhant Camera Input* in Meadow Summer and L_Savannah) makes the
elephant **trumpet** when the mouth opens wide (≥ 0.5) for 0.25 s. It fires once per opening and re-arms after
the mouth closes. Brief openings, such as talking, do nothing.

## Install on a computer (after `Tools/setup_project.py`)

Close Unity's Play mode first, then from the Unity project root:

```sh
cp Tools/tracking/bridge.py Tools/tracking/test_bridge.py DigiPhantStarter/Tracking/
cd DigiPhantStarter/Tracking
.venv/bin/python bridge.py --download-model --no-window --people 1   # downloads face_landmarker.task once (3.76 MB, Google); stop with Ctrl+C
.venv/bin/python -m unittest discover -p "test_*.py"                 # 13 tests
```

The face model comes from the official MediaPipe storage:
`https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/latest/face_landmarker.task`
(SHA-256 `64184e229b263107bc2b804c6625db1341ff2bb731874b0bcc2fe6544e0bc9ff`).

Without the model the bridge still runs. It prints "Face model missing: mouth opening is off", and the body
tracking is unchanged. `--no-face` turns face tracking off. When the bridge runs with its own preview window,
the window shows the current mouth value.

Based on the starter's `Tracking/bridge.py` at commit 4e6dab5.
