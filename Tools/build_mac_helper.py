"""Build the macOS camera helper from the team's bridge and tracking environment."""

import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from urllib.request import urlopen

from tracking.bridge import FACE_MODEL_URL


ROOT = Path(__file__).resolve().parents[1]
FACE_SHA256 = "64184e229b263107bc2b804c6625db1341ff2bb731874b0bcc2fe6544e0bc9ff"


def check_model(path, expected):
    if hashlib.sha256(path.read_bytes()).hexdigest() != expected:
        raise SystemExit(f"Model checksum mismatch: {path}")


def main():
    if sys.platform != 'darwin':
        raise SystemExit('Build the macOS helper on a Mac.')
    lock = json.loads((ROOT / 'starter-lock.json').read_text())
    pose = ROOT / lock['directory'] / lock['model']['path']
    check_model(pose, lock['model']['sha256'])
    support = ROOT / 'Builds/Support'
    support.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=support) as directory:
        stage = Path(directory)
        face = pose.parent / '.venv/face_landmarker.task'
        if not face.exists():
            face = stage / 'face_landmarker.task'
            with urlopen(FACE_MODEL_URL, timeout=60) as response, face.open('wb') as target:
                shutil.copyfileobj(response, target)
        check_model(face, FACE_SHA256)
        subprocess.run([
            sys.executable, '-m', 'PyInstaller', '--noconfirm', '--onedir',
            '--name', 'DigiPhantBridge', '--distpath', str(support),
            '--workpath', str(stage / 'work'), '--specpath', str(stage),
            '--collect-all', 'mediapipe', '--add-data', f'{pose}:.',
            '--add-data', f'{face}:.', str(ROOT / 'Tools/tracking/bridge.py'),
        ], check=True)


if __name__ == '__main__':
    main()
