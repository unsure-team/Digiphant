# DigiPhant setup and acceptance guide

This records the starter integration for [HuiLiu1209/Digiphant](https://github.com/HuiLiu1209/Digiphant). Run commands from the Unity project root, which contains `Assets`, `Packages`, and `ProjectSettings`.

## Environment and provenance

| Component | Integrated or verified version |
| --- | --- |
| Local machine | Apple Silicon arm64, macOS 27.0.1 |
| Unity | 6000.6.10f1 (`40e81493c67d`) |
| Render pipeline | Universal RP 17.6.0; existing configuration retained |
| Input System | 1.20.1; existing configuration retained |
| Python | 3.12.14; local environment created with an available bundled runtime |
| MediaPipe | 0.10.35 |
| OpenCV package | `opencv-contrib-python==4.14.0.94` |
| NumPy | 2.5.5 in the verified local environment |
| Instructor source | `https://github.com/kommanderpi/studentstarter.git` |
| Source commit | `4e6dab5271c618d1c0bfb2022c41c0d37cd8d69f` |

The Unity project includes the original elephant assets, controls, and scenery in Git, with large model/texture files stored through Git LFS. Camera setup separately creates an ignored source clone at `DigiPhantStarter/`, beside `Assets`, and a local tracking environment at `DigiPhantStarter/Tracking/.venv`. MediaPipe runs in Python and sends local UDP messages to Unity; it is not a Unity Package Manager package.

The bundled `DigiPhantStarter/Tracking/pose_landmarker_full.task` has SHA-256:

```text
4eaa5eb7a98365221087693fcc286334cf0858e2eb6e15b506aa4a7ecdcec4ad
```

This model is already in the pinned starter; a separate model download is unnecessary. [starter-lock.json](starter-lock.json) records source, manifest, model, and direct dependency pins. Transitive Python dependencies are not completely locked, so a later installation may resolve different transitive versions; rerun the checks below.

## Clone on a teammate's computer

1. Install Git, Git LFS, and Unity 6000.6.10f1. Run `git lfs install`, then clone the team's `dev` branch as shown in [README.md](README.md). Run `git lfs pull` inside the clone to ensure model/texture binaries are present. The elephant and its original metadata are already part of this repository; teammates do not need a separate vendor-asset download.
2. Open the repository folder in Unity Hub. Wait for imports and compilation, then open `Assets/StudentWork/Scenes/Digiphant.unity`. The Unity scene and assets can be opened before installing Python. For a slider-only check without a tracking environment, disable **Auto Start Bridge** on the **DigiPhant Camera Preview** component before entering Play mode.
3. For camera tracking and video export, install a compatible Python 3.12 interpreter. Leave Play mode and run `python3.12 Tools/setup_project.py` on macOS/Linux, or `py -3.12 Tools/setup_project.py` in Windows PowerShell. This automatically downloads the pinned starter's source assets, tracking scripts, and model and creates the local Python environment. Python 3.14 is also accepted by the bootstrap, but was not the interpreter tested here. Re-enable **Auto Start Bridge** for automatic camera launch.

If model or texture files are small text files beginning with `version https://git-lfs.github.com/spec/v1`, they are unexpanded Git LFS pointers: close Unity, confirm Git LFS is installed, and run `git lfs pull`. Do not replace their Unity metadata. The bootstrap can restore an entirely missing asset bundle, but requires Unity to be closed for that operation. A normal complete Git/LFS clone does not need asset restoration.

The bootstrap uses its current interpreter by default. `--python "/path/to/python3.12"` selects a different installed interpreter. Other useful modes are:

```sh
python3.12 Tools/setup_project.py --assets-only
python3.12 Tools/setup_project.py --verify-only
python3.12 Tools/setup_project.py --verify-only --assets-only
```

`--assets-only` restores/checks source, assets, and model without installing Python packages; it is optional for a complete Git/LFS clone. `--verify-only` creates, copies, and installs nothing. Existing source clones must match the pinned commit and be clean. Existing vendor assets must match their original checksums. Conflicting or incomplete installations stop with a diagnostic; preserve and inspect those files rather than deleting or overwriting them blindly. Adapted tracked `Assets/DigiPhant/` and `Assets/SavannahCourse/` files are retained.

Do not copy someone else's virtual environment. The script creates a machine-local `.venv`; no shell activation is required for the commands below. Camera access is not required for bootstrap verification.

## Imported assets and scene ownership

- `Assets/Elephant/` and its root `.meta` are tracked and retain the original vendor content and GUIDs byte for byte. Large model/texture files are retrieved through Git LFS during clone/pull.
- `Assets/DigiPhant/` and `Assets/SavannahCourse/`, including their metadata, are tracked team copies. Changes to the nested starter do not automatically update these copies.
- `Assets/StudentWork/Scenes/Digiphant.unity` is the team scene. It derives from the reference scene, includes the savannah, and explicitly includes camera-preview and recording components.
- `Assets/StudentWork/Scenes/Digiphant_BeforeSavannah.unity` preserves the team scene before course injection. `Assets/DigiPhant/Scenes/DigiPhant.unity` and the existing `Assets/Scenes/SampleScene.unity` remain available.
- `Assets/SavannahCourse/Scenes/SavannahEnvironment.unity` is only a scenery preview. It does not replace the elephant scene or its camera.

The integration retains the existing render pipeline, Input System, three-person default, and 15-unit travel radius. The vendor keyboard controller remains disabled on the reference-derived elephant; do not re-enable it alongside the DigiPhant driver. Its input and animation ownership can conflict with the project's controls.

Two imported Editor validation fixtures were corrected: `Assets/DigiPhant/Editor/DigiPhantSetup.cs` returns the controller's input-mode property to Camera before seated-input and calibration assertions, and `Assets/DigiPhant/Editor/DigiPhantLocomotionValidation.cs` invokes initialization through reflection instead of `SendMessage` in Edit mode. These changes affect the test setup, not runtime behaviour; the pinned instructor clone remains unchanged. Both corrections passed a fresh reconstructed-project Unity validation run.

### Custom materials

Changing surface appearance does not require changing the original mesh or rig. In Unity, duplicate the desired vendor material into `Assets/StudentWork/Materials/`, give it a new name, and adjust that copy. Assign it to the appropriate renderer in the team scene or a prefab variant saved under `Assets/StudentWork/`. Keep its newly generated GUID; do not reuse the original material's `.meta` file.

Commit the material, its `.meta`, any custom texture and texture metadata, and the scene or prefab assignment. Large custom textures may require Git LFS according to `.gitattributes`. Prefer team copies under `Assets/StudentWork/` so `Assets/Elephant/` remains a recoverable original baseline and continues to pass original-asset verification. All committed team materials and assignments are shared through the repository.

## Start and calibrate

1. Save any current scene and open `Assets/StudentWork/Scenes/Digiphant.unity`. Enter Play mode. The Editor launcher starts the local Python bridge, including when the controls are initially in **Test sliders** mode. Permit camera access when the operating system requests it.
2. The default camera index is **0**. Check that the preview shows the intended camera. To change it, leave Play mode, select **DigiPhant Controls**, and edit **Camera Index** on the **DigiPhant Camera Preview** component in the Inspector. Only one bridge may use the default port set at a time.
3. First choose **Test sliders** and move each control to inspect the corresponding elephant response. Then choose **Camera**. For an initial solo check, select **1 person** and upper-body/seated mode; keep head, shoulders, and wrists visible. Use full-body mode when hips and feet can also remain visible.
4. For group use, select **3 people**. Initial P1–P3 assignment is left-to-right in the unmirrored camera image and waits until enough people are visible. Grey skeletons are detected but unassigned. Left/right body signals refer to each performer's own body.
5. Click **Set neutral pose (10 seconds)**. Stay visible and neutral throughout the countdown. P1 should hold the left hand around waist height, leaving room to raise and lower it for travel. Controls pause during calibration; insufficient tracking must produce a failed calibration, not a successful baseline.
6. Make small movements first, then verify travel and stopping. Changing person count or tracking mode clears calibration. **Reassign people** resets identity assignment; calibrate again afterward.

| Performer | Default full-body input | Elephant response |
| --- | --- | --- |
| P1 | Left/right foot lifts | Front legs |
| P1 | Left-hand height; lean | Forward/backward travel and run; steering |
| P2 | Left/right foot lifts; lean | Rear legs; tail sway |
| P3 | Lean; right-hand height; hand separation | Head turn; trunk curl; ears |

Upper-body mode substitutes hand height for foot lift and shoulder tilt for lean. Solo mode combines roles on one performer; one gesture can therefore affect several parts. These are body-relative image measurements, not shared-world 3D positions. Identity tracking uses body positions, not facial recognition; crossing or occlusion can confuse assignment.

In Test sliders mode, **Reset body sliders** resets body controls and **Stop moving** stops locomotion. In either input mode, uncheck **Enable locomotion** to stop travel. **Return to starting position** restores the starting position and heading, stops travel, and requires recalibration in Camera mode. On tracking loss, travel should stop and affected bone controls should fade toward their baseline. Test recovery before relying on it during a group performance.

### Independent camera check

Leave Unity Play mode before starting a separate bridge. On macOS/Linux:

```sh
DigiPhantStarter/Tracking/.venv/bin/python DigiPhantStarter/Tracking/bridge.py --people 1 --upper-body-only
```

On Windows PowerShell:

```powershell
& .\DigiPhantStarter\Tracking\.venv\Scripts\python.exe .\DigiPhantStarter\Tracking\bridge.py --people 1 --upper-body-only
```

The preview should show a skeleton and P1 label. Focus its window and press **Q** to quit or **R** to reset identities. For three people use `--people 3`; remove `--upper-body-only` for full-body tracking. Add `--camera 1` if camera 0 is wrong. Stop this process before using the Unity automatic launcher.

The default loopback address is `127.0.0.1`: port **5055** is Unity tracking/configuration, **5056** is Python configuration reception, and **5057** is the JPEG preview. A built Unity player needs a separately launched bridge; automatic launch and the supplied recorder are Editor workflows.

## Savannah limitations

The supplied layout-4 course uses seed `20261005`, a 60 × 60 footprint, a start line, finish arch, trees, and landmarks. It is scenery only: no colliders, physical interactions, or terrain-following behaviour are supplied.

The team's original **15-unit travel radius is preserved**. It cannot cover the entire course. Full-course navigation and reaching the finish remain unverified and require a deliberate movement-boundary adjustment and acceptance test. Do not treat visual course installation as completion of the navigation or object-interaction assignment.

To inject the course into another saved scene, leave Play mode and use **DigiPhant > Savannah > Inject Course into Open Scene**. This creates a unique `*_BeforeSavannah.unity` backup and replaces only the recognized generated course root. Keep team additions in separate roots. Save work before running validation menus, which can open or create scenes.

## Record an actual performance

1. Use the team scene, Camera input, the intended group size, and successful neutral calibration. Verify one visible elephant response per performer.
2. Keep the Game view visible, preferably at 1280 × 720 or larger, with both camera preview and elephant in view. Click **Record performance**, perform a short take, then click **Stop recording and save**. Wait for the **Saved** message.
3. Open `Recordings/<session>/performance.mp4`. Check its beginning, end, and an action involving every performer. Do not switch to Scene view, minimize Unity, or resize the Game view during capture.
4. Upload a checked final MP4 to the team's chosen Drive destination and verify instructor access. Add the real link to the README only after uploading and checking it. There is no automatic Drive upload.

Capture targets up to 10 fps at 1280 × 720 and includes the lower-resolution camera preview and visible controls. It records no microphone audio. Session JPEGs, `frames.jsonl`, and `session.json` remain beside the MP4 for recovery. All `Recordings/` files stay out of Git.

To retry export on macOS/Linux, replace `SESSION_FOLDER` with the actual folder:

```sh
DigiPhantStarter/Tracking/.venv/bin/python DigiPhantStarter/Tracking/encode_recording.py --session "Recordings/SESSION_FOLDER"
```

On Windows, use `.\DigiPhantStarter\Tracking\.venv\Scripts\python.exe` with the same script and arguments. OpenCV writes `mp4v`; verify playback on the intended viewing device. A synthetic encoder test does not verify a real Game view recording.

## Verification record

| Check | Result |
| --- | --- |
| Pinned source, imported original assets, and model checksum | Passed during setup |
| Remote Git LFS clone and original-asset hashes | Passed: all 95 Elephant files and the root metadata matched the pinned source; team scene and backup matched the working project |
| Bootstrap restoration and safety fixtures | Passed: fresh restore, repeat-run preservation, adapted tracked files, conflict/incomplete/dirty-source refusal, verify-only, LF checkout, and open-Unity import refusal; actual Windows execution not tested |
| Python imports and `pip check` | Passed on the local environment listed above |
| Supplied Python unit tests | 11 passed: signal extraction, performer assignment, UDP preview, and synthetic MP4 encoding/readback |
| CPU MediaPipe inference | Passed on three blank frames; zero poses returned as expected |
| Unity script compilation | Passed in a fresh reconstructed project using the existing editor and packages |
| DigiPhant controls and locomotion validators | Passed in the reconstructed project after both Editor fixture corrections; emitted `DIGIPHANT_VALIDATION_OK` and `DIGIPHANT_LOCOMOTION_VALIDATION_OK` |
| Savannah bundle, generator, scene-copy, and injection validators | Completed; emitted the expected `SAVANNAH_*_OK` markers |
| Final team-scene checks | Passed: team scene and backup created, three performers and radius 15 retained, no missing scripts/materials/shaders; emitted `DIGIPHANT_PROJECT_SETUP_OK` |
| Webcam permissions, live tracking, and calibration | Not yet performed |
| Actual solo and three-person Play-mode interaction | Not yet performed |
| Real Game view capture, MP4 playback, and Drive upload | Not yet performed |
| Full-course navigation and physical object interaction | Not implemented/verified by this setup |

The final fresh-project Unity validation exited successfully without the earlier `ShouldRunBehaviour` assertions after the Editor fixture corrections. Unity dependency hints remain, so this is not a claim of a warning-free log. The checks above do not establish correct live rendering or runtime interaction.

Run the supplied Python tests again after dependency or bridge changes:

```sh
DigiPhantStarter/Tracking/.venv/bin/python -m pip check
DigiPhantStarter/Tracking/.venv/bin/python -m unittest discover -s DigiPhantStarter/Tracking -p 'test_*.py' -v
```

Use the Windows environment executable in place of the macOS/Linux one on Windows. Python tests use synthetic inputs and do not need a camera. Unity validation should run with work saved, preferably in an isolated project, because setup validators can change scenes. Automated checks do not replace the following acceptance run.

## Manual acceptance checklist

Record `git rev-parse HEAD`, the scene, computer, camera index, and results for the commit being tested. Use `Assets/StudentWork/Scenes/Digiphant.unity` for every step below.

| Test | Action | Expected result |
| --- | --- | --- |
| Import and appearance | Open scene after Git/LFS clone; inspect Console, elephant, and course | No missing scripts/materials or magenta shaders; source reference scene remains available |
| Slider control | In Play mode, exercise each body and travel slider | Intended body part responds; stopping and return-to-start work |
| Solo camera | Select 1 person, upper-body mode; calibrate and move hands/shoulders | Preview and P1 appear; calibration succeeds only with usable input; gestures drive the rig |
| Calibration failure | Leave the frame or hide needed joints during countdown | Clear failure/no valid baseline; no unexpected travel |
| Group roles | Select 3, assign P1–P3, recalibrate, then move one performer at a time | Front/rear legs, tail, head, trunk, ears, travel, and steering follow the table above |
| Loss/recovery | Hide a performer, leave frame, then return; also stop the bridge | Travel stops on lost input; stale poses do not stay active; recovery/reset is understandable |
| Assignment edge cases | Cross positions, change person count or mode, then reassign | Any identity swap is detected; recalibration is required after configuration changes |
| Reset | Use Stop moving in Test sliders mode, disable Enable locomotion in Camera mode, and use Return to starting position | Motion stops; return restores position/heading and requires Camera recalibration |
| Recording | Capture a short visible Game view take with all roles | Saved MP4 plays from beginning to end with visible camera and elephant actions |
| Course boundary | Approach the existing travel boundary | Existing radius is respected; document unreachable areas before changing bounds |

Before promotion to `main`, the project owner must test the latest integrated `dev` commit in Unity. Record the exact accepted commit. If `dev` changes afterward, validate the new changes before release. This setup does not complete the team's remaining interaction design, physical-computing work, trial logging/analysis, performance evidence, or individual assessment deliverables.
