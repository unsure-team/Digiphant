# Digiphant

A three-person Unity project for Project 2: **“You are not-a-quadruped, nor do you have a trunk.”** We use human movement as a proxy for a rigged elephant, exploring how several people coordinate a body with different anatomy.

This repository currently prepares the instructor's elephant, pose-tracking bridge, controls, recording tools, and savannah environment. It is a starting environment, not a completed assignment.

## Open the project

Requirements: Git, **Git LFS**, and Unity **6000.6.10f1**. Keep the existing URP 17.6.0 and Input System 1.20.1 packages. A compatible Python **3.12** installation is also needed for camera tracking and video export; this machine was checked with Python 3.12.14.

Install Git LFS once, initialize it, and clone the integrated development branch:

```sh
git lfs install
git clone --branch dev https://github.com/HuiLiu1209/Digiphant.git
cd Digiphant
git lfs pull
```

The repository includes the elephant model, textures, materials, scripts, scenes, and Unity metadata. Git LFS retrieves the large files; there is no separate vendor-asset download. Open the repository folder in Unity Hub, let import finish, and open **`Assets/StudentWork/Scenes/Digiphant.unity`**. If model or texture files contain small Git LFS pointer text instead of binary content, run `git lfs pull` before opening Unity.

For camera tracking and video export, run this once on each computer:

```sh
python3.12 Tools/setup_project.py
```

On Windows:

```powershell
py -3.12 Tools/setup_project.py
```

The script reads [starter-lock.json](starter-lock.json), automatically retrieves the pinned instructor starter and its tracking scripts/model, then creates a machine-local Python environment. It verifies the original elephant assets and preserves adapted DigiPhant and Savannah files. Python 3.14 is also accepted, but was not tested here. No manual search for MediaPipe files or vendor assets is needed.

See [DIGIPHANT_SETUP.md](DIGIPHANT_SETUP.md) for camera permissions, solo testing, three-person roles, calibration, and recording.

## Where things live

| Path | Purpose |
| --- | --- |
| `Assets/StudentWork/Scenes/Digiphant.unity` | Team scene with elephant controls and savannah scenery |
| `Assets/StudentWork/Scenes/Digiphant_BeforeSavannah.unity` | Team scene backup before adding the course |
| `Assets/DigiPhant/Scenes/DigiPhant.unity` | Preserved starter reference scene |
| `Assets/DigiPhant/` | Tracked integration scripts, materials, and reference scene |
| `Assets/SavannahCourse/` | Tracked course assets and editor tools |
| `Assets/StudentWork/` | Team-authored scenes, scripts, materials, and other work |
| `Assets/Elephant/` | Tracked original vendor asset; large model/texture files use Git LFS |
| `DigiPhantStarter/Tracking/` | Local Python bridge, model, encoder, and `.venv`; outside `Assets` |
| `Recordings/` | Local recordings and intermediate frames; ignored by Git |

The original `Assets/Scenes/SampleScene.unity` is retained. `Assets/SavannahCourse/Scenes/SavannahEnvironment.unity` is an environment preview, not the team scene.

## Team workflow

Follow [AGENTS.md](AGENTS.md). Create `feature/*` or `fix/*` branches from the latest `dev`, then submit a PR into `dev`. Include Unity `.meta` files with the assets they describe. `main` needs the project owner's explicit approval after manual Unity acceptance of the exact integrated commit.

**Materials can change.** Keep the original elephant mesh, rig, and vendor files as a reference baseline. Duplicate a material into `Assets/StudentWork/Materials/` using Unity, then assign that copy in the team scene or a team prefab variant. Commit the new material and its new `.meta` file. This preserves the supplied appearance while sharing the team's customization. Check `.gitattributes` when adding large custom textures or models.

## Verification and remaining work

Python dependency checks, all 11 supplied Python tests, the model checksum, and CPU inference on three blank frames passed on this Apple Silicon machine. Unity compiled in an isolated project; DigiPhant and Savannah validators completed, and the team scene passed reference checks. Blank-frame inference confirms model loading, not human tracking. See the detailed setup report for verification limits and Unity diagnostic notes.

Webcam access, live solo/three-person control, and an actual Unity Game view recording still require manual verification. The course is scenery only: it has no colliders or interaction logic. The preserved 15-unit travel radius cannot cover the full 60 × 60 course; movement bounds must be addressed before claiming full-course navigation.

The team still needs to design its additional vision tasks, physical-computing interaction, trial-data capture and analysis, final group demonstration, individual journals, and two facing 16:9 portfolio spreads according to the course brief. No final performance video has been recorded or uploaded yet.

## Source

Instructor starter: [kommanderpi/studentstarter](https://github.com/kommanderpi/studentstarter), pinned to `4e6dab5271c618d1c0bfb2022c41c0d37cd8d69f`. The original elephant remains subject to its existing third-party terms; see the included `Assets/Elephant/Elephant_readme.txt`. This repository does not grant a new license to the vendor asset or bundled models.
