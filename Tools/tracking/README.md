# Digiphant camera bridge

`bridge.py` sends body landmarks and mouth-opening data to Unity. It runs MediaPipe Face Landmarker for up to four faces and sends the largest `jawOpen` value. In Meadow Summer, any performer can trigger the elephant's trumpet by holding their mouth open for 0.25 seconds.

For installation, model paths and the three-performer launch command, see [Digiphant Setup](../../DIGIPHANT_SETUP.md#2-open-the-scene-and-start-tracking).

To run the bridge tests from the project root on macOS:

```sh
DigiPhantStarter/Tracking/.venv/bin/python -m unittest discover -s Tools/tracking -p 'test_*.py'
```
