# Digiphant Setup

Performance scene: `Assets/StudentWork/Scenes/Meadow Summer.unity`.

## Requirements

- Git and Git LFS, Unity Hub, and Unity **6000.6.10f1**.
- Python **3.12**, a camera, and three performers.
- Internet access for the first installation.

Keep the supplied `Packages` and `ProjectSettings`. Unity resolves the project packages, including URP **17.6.0** and Input System **1.20.1**. The Python setup installs `mediapipe==0.10.35` and `opencv-contrib-python==4.14.0.94` from the pinned starter requirements.

## 1. Install the project

From a terminal, clone the project and restore its assets before opening Unity.

```sh
git lfs install
git clone https://github.com/unsure-team/Digiphant.git
cd Digiphant
git lfs pull
python3.12 Tools/setup_project.py
```

On Windows, use `py -3.12 Tools/setup_project.py` for the last command.

Git LFS retrieves the Meadow environment and animal assets tracked in the team project. The setup script checks out the [instructor starter](https://github.com/kommanderpi/studentstarter/tree/4e6dab5271c618d1c0bfb2022c41c0d37cd8d69f) at commit `4e6dab5271c618d1c0bfb2022c41c0d37cd8d69f` and restores 17 elephant FBX files and two textures to `Assets/Elephant`. Their original `.meta` files are tracked in the team project so Unity can resolve the scene's existing references.

The pose model stays at `DigiPhantStarter/Tracking/pose_landmarker_full.task`. Setup verifies its checksum and installs the camera dependencies in `DigiPhantStarter/Tracking/.venv`. To check the installation later, run `python3.12 Tools/setup_project.py --verify-only` from the project root. The asset list and version checksums are in [starter-lock.json](starter-lock.json).

## 2. Open the scene and start tracking

1. Add the cloned project folder in Unity Hub and open it with Unity **6000.6.10f1**. Wait for import and compilation to finish.
2. Open `Assets/StudentWork/Scenes/Meadow Summer.unity`.
3. In the Hierarchy, select **DigiPhant Camera Input**. On its **DigiPhant Camera Preview** component, turn off **Auto Start Bridge**. This setup starts the team's adapted bridge from the terminal.
4. From the project root, run:

```sh
DigiPhantStarter/Tracking/.venv/bin/python Tools/tracking/bridge.py \
  --people 3 --no-window \
  --model DigiPhantStarter/Tracking/pose_landmarker_full.task \
  --face-model DigiPhantStarter/Tracking/.venv/face_landmarker.task \
  --download-model
```

On Windows PowerShell, use:

```powershell
& .\DigiPhantStarter\Tracking\.venv\Scripts\python.exe .\Tools\tracking\bridge.py --people 3 --no-window --model DigiPhantStarter/Tracking/pose_landmarker_full.task --face-model DigiPhantStarter/Tracking/.venv/face_landmarker.task --download-model
```

This runs the modified Python source in `Tools/tracking/bridge.py` without replacing the starter's source files. It uses the starter's pose model and downloads Google's Face Landmarker model on first use for mouth-open trumpet control. The face model is kept in the ignored local environment.

Allow camera access when prompted and keep the terminal running. The preview appears inside Unity after entering Play mode. The default camera setting selects the Mac's built-in camera when available; if the wrong camera opens, stop the bridge and rerun the command with `--camera 0` or `--camera 1`.

## 3. Set up the three performers

1. Enter Unity Play mode. In the control panel, choose **3** people and **Camera** input. The scene initially uses **Test sliders**, which does not read live gestures.
2. The scene defaults to **Full body**: keep each person's head, shoulders, hands, hips, and feet in view. If the camera only captures the upper body, choose **Seated / upper body** instead.
3. Stand side by side without blocking one another. Initial P1, P2, and P3 assignment follows left-to-right order in the unmirrored camera image.
4. Wait until all three performers show **visible**. Click **Set neutral pose (10 seconds)** and hold a relaxed, neutral pose until **Neutral pose saved** appears. If calibration fails, adjust positions and repeat.
5. With **NEW GAME** selected, each performer raises one hand and holds it for about **1.2 seconds**. All three confirmation segments must fill before the elephant gets up.

Changing the person count or tracking mode requires recalibration. If roles are assigned incorrectly, use **Reassign people**, then calibrate again.

## 4. Controls

| Performer | Action | Elephant response |
| --- | --- | --- |
| P1 | Raise the left hand; raise it higher | Walk forward; run |
| P1 | Raise the right hand | Move backward |
| P1 | Return both hands to the neutral position | Stop |
| P2 | Lean left or right | Turn left or right |
| P3 | Spread both arms | Move the ears |
| P3 | Raise the right hand near the mushrooms for about 0.5 seconds | Stop and eat |
| P3 | Raise both hands near the pond for about 0.5 seconds | Stop and drink |
| Anyone | Open the mouth wide for about 0.25 seconds | Trumpet |

Complete the Meadow Summer objectives in order: eat mushrooms, drink at the pond, and reach the old statue. The on-screen marker and minimap show the current target.

If a performer is not detected, check the preview and adjust their position until all required body landmarks are visible. Multi-person tracking remains sensitive to the setup, as described in the [group reflection](README.md#remaining-limitation).

When finished, leave Unity Play mode and press **Ctrl+C** in the terminal to stop the camera bridge.

## Build the macOS app

1. Complete the project installation above on a Mac using Python 3.12. In Unity Hub, install the macOS build support module for Unity **6000.6.10f1** if needed.
2. From the project root, package the camera helper and its models.

```sh
DigiPhantStarter/Tracking/.venv/bin/python -m pip install 'pyinstaller==6.17.0'
DigiPhantStarter/Tracking/.venv/bin/python Tools/build_mac_helper.py
```

3. In the Meadow Summer scene, enable **Auto Start Bridge** on **DigiPhant Camera Input** so the app starts its bundled camera helper, then save the scene. Choose **DigiPhant → Build macOS Standalone** in the Unity menu. The build writes `Builds/macOS/DigiPhant.app`.
