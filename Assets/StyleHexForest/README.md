# StyleHex Forest (NPR)

Stylized NPR forest assets and two test scenes for the elephant, converted from the free
**StyleHex Studio – FREE Stylized Forest Sample** (Fab) Unreal Engine 4.27 package.

## Scenes
- `Scenes/StyleHex Forest Walk.unity` — the UE `World_Demo` map: full terrain (504 × 378 m, rebuilt from
  the UE landscape height data) and 359 trees/stones/bushes at their original positions. Elephant spawns at
  the original PlayerStart.
- `Scenes/StyleHex Asset Showcase.unity` — the UE `Preview_Scene` line-up of all 18 assets (3 flowers,
  5 grass, 2 bushes, 4 stones, 4 trees) with name labels, on a neutral floor. Stones rest on the floor
  (they float 1.5 m in the UE original).

## Controls (Input System)
- `W A S D` move, `Space` jump, hold right mouse button + move mouse to orbit the camera.

## Folder layout
- `Meshes/` 18 FBX with LODs and UE simple collision (UCX_*).
- `Textures/` TGA exported from UE (base colour, normal, ORM, opacity masks, terrain).
- `Materials/` `SH *` forest materials, `Elephant StyleHex` / `Elephant Outline StyleHex` elephant materials.
- `Shaders/` `NPR Explorer/Forest Toon`, `NPR Explorer/Elephant StyleHex`, `NPR Explorer/Elephant Outline` (URP).
- `Runtime/` `ForestElephantMotor` (CharacterController movement, jump, fall respawn) and `ForestElephantCamera`.
- `Terrain/StyleHexTerrainMeshes.asset` 48 terrain chunks (render mesh + MeshCollider).
- `Editor/StyleHexImportSettings.cs` import rules for this folder: centimetre FBX → metres, Z-up → Y-up,
  UE `UCX_*` collision meshes → hidden convex colliders, UE DirectX normal maps → green channel flipped.
  Keep it: without it a reimport would show the collision meshes as visible geometry.

## Dependencies
- Unity 6000.6.10f1, URP 17.6, Input System 1.20 (as used when the scenes were built).
- Elephant model, textures and the idle / in-place walk animations from `Assets/Elephant`
  (Asset Store "African Elephant Animated"), referenced by GUID.

## Coordinate conversion (UE → Unity)
Unity (x, y, z) = UE (x, z, −y) / 100; quaternion (x, z, −y, w); scale (sx, sz, sy).

## Known gaps
- Ground foliage of `World_Demo` (grass / flower instances) is not placed yet; the grass and flower meshes are
  in the showcase scene.
- UE wind animation, runtime virtual texture blending and post-processing are not ported.
