# StyleHex Forest

The 18 meshes used by the camera occlusion cache were converted from the **StyleHex Studio – FREE Stylized Forest Sample** (Fab, Unreal Engine 4.27). `Editor/StyleHexImportSettings.cs` applies their scale, axis and collision settings on import. `Editor/ForestOccluderProxyBaker.cs` rebuilds `Resources/ForestOccluderProxies.asset` from these meshes.

Meadow Summer uses `ForestElephantMotor` for movement and `ForestElephantCamera` for the follow camera. The elephant shaders and outline material are also in this folder. See [DIGIPHANT_SETUP.md](../../DIGIPHANT_SETUP.md) to restore the elephant model and animations.
