#!/usr/bin/env python3
"""Install the pinned DigiPhant tracking tools and local Python environment.

Unity assets are included in the team repository (large binaries use Git LFS).
This script downloads the instructor starter for its tracking code and pose model,
verifies the supplied Elephant assets, and can restore missing asset bundles.
Run with Python 3.12 or 3.14, or select that interpreter with --python.
Use --assets-only to download/check assets and the model without Python packages.
Use --verify-only to check an existing setup without changing files.
Close Unity before restoring missing assets to avoid conflicting metadata.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import shutil
import subprocess
import sys
import tempfile


class SetupError(Exception):
    """An unsafe or incomplete setup that needs explicit attention."""


def run(*args: str, capture: bool = False) -> str:
    result = subprocess.run(
        [str(arg) for arg in args], check=True, text=True,
        stdout=subprocess.PIPE if capture else None,
        env={**os.environ, "GIT_TERMINAL_PROMPT": "0"},
    )
    return result.stdout.strip() if capture else ""


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def verify_hash(path: Path, expected: str) -> None:
    if path.is_file():
        if sha256(path) == expected:
            return
        with path.open("rb") as stream:
            if stream.read(64).startswith(b"version https://git-lfs.github.com/spec/v1\n"):
                raise SetupError(
                    f"Git LFS content has not been downloaded: {path}. "
                    "Run git lfs install and git lfs pull in the team repository, then retry."
                )
    raise SetupError(f"Missing or changed file: {path}. Nothing was overwritten.")


def ensure_starter(root: Path, lock: dict, verify_only: bool) -> Path:
    starter = root / lock["directory"]
    if not starter.exists():
        if verify_only:
            raise SetupError(f"Starter is missing: {starter}. Run setup without --verify-only.")
        print("Downloading the pinned instructor starter...", flush=True)
        with tempfile.TemporaryDirectory(prefix=".digiphant-download-", dir=root) as temporary:
            checkout = Path(temporary) / "checkout"
            # Keep checksum-covered text bytes identical on Windows as well.
            run("git", "clone", "--config", "core.autocrlf=false", "--config", "core.eol=lf",
                "--no-checkout", "--depth", "1", lock["repository"], checkout)
            run("git", "-C", checkout, "fetch", "--depth", "1", "origin", lock["commit"])
            run("git", "-C", checkout, "checkout", "--detach", lock["commit"])
            if starter.exists():
                raise SetupError(f"{starter} appeared during download; inspect it before retrying.")
            checkout.rename(starter)

    if not (starter / ".git").exists():
        raise SetupError(f"{starter} is not a starter checkout; it will not be replaced.")
    top = Path(run("git", "-C", starter, "rev-parse", "--show-toplevel", capture=True)).resolve()
    if top != starter.resolve():
        raise SetupError(f"Unexpected Git working tree at {starter}.")
    actual = run("git", "-C", starter, "rev-parse", "HEAD", capture=True)
    if actual != lock["commit"]:
        raise SetupError(
            f"Starter is at {actual}, expected {lock['commit']}. "
            "Preserve local work and reconcile this checkout manually; no checkout was changed."
        )
    origin = run("git", "-C", starter, "remote", "get-url", "origin", capture=True)
    if origin.rstrip("/") != lock["repository"].rstrip("/"):
        raise SetupError("Starter origin differs from starter-lock.json; inspect it before continuing.")
    if run("git", "-C", starter, "status", "--porcelain", "--untracked-files=all", capture=True):
        raise SetupError(
            "The starter checkout contains local changes. Preserve them in your project "
            "or a reproducible patch before running setup; nothing was overwritten."
        )
    return starter


def verify_source(starter: Path, lock: dict) -> None:
    manifest_path = starter / "asset-checksums.json"
    verify_hash(manifest_path, lock["asset_manifest_sha256"])
    verify_hash(starter / "Tracking/requirements.txt", lock["requirements_sha256"])
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    for name, expected in manifest.items():
        relative = PurePosixPath(name)
        if relative.is_absolute() or ".." in relative.parts:
            raise SetupError(f"Invalid path in asset manifest: {name}")
        verify_hash(starter / relative, expected)
    verify_hash(starter / lock["model"]["path"], lock["model"]["sha256"])
    print(f"Verified {len(manifest)} starter asset/model checksums.", flush=True)


def verify_vendor(source: Path, destination: Path) -> None:
    for original in source.rglob("*"):
        if original.is_file():
            verify_hash(destination / original.relative_to(source), sha256(original))
    verify_hash(destination.with_suffix(".meta"), sha256(source.with_suffix(".meta")))


def restore_assets(root: Path, starter: Path, lock: dict, verify_only: bool) -> None:
    missing = []
    # Inspect every destination before copying anything. Existing team work is kept.
    for name in lock["import_directories"]:
        source, destination = starter / name, root / "Assets" / name
        meta = destination.with_suffix(".meta")
        if not source.is_dir() or not source.with_suffix(".meta").is_file():
            raise SetupError(f"Incomplete source asset bundle: {source}")
        if not destination.exists() and not meta.exists():
            if verify_only:
                raise SetupError(f"Missing imported bundle: {destination}")
            missing.append(name)
        elif not destination.is_dir() or not meta.is_file():
            raise SetupError(
                f"Incomplete existing import: {destination} and its .meta must both exist. "
                "Inspect it manually; no existing files were replaced."
            )
        elif name == "Elephant":
            verify_vendor(source, destination)
            print("Verified existing Elephant assets; kept them unchanged.", flush=True)
        else:
            print(f"Preserved existing Assets/{name}, including any team adaptations.", flush=True)

    if missing and (root / "Temp/UnityLockfile").exists():
        raise SetupError("Close Unity before importing missing assets, then run setup again.")
    for name in missing:
        source, destination = starter / name, root / "Assets" / name
        # Prepare the complete bundle outside Assets, away from Unity's importer.
        with tempfile.TemporaryDirectory(prefix=".digiphant-import-", dir=root) as temporary:
            staged = Path(temporary) / name
            shutil.copytree(source, staged)
            shutil.copy2(source.with_suffix(".meta"), staged.with_suffix(".meta"))
            verify_vendor(source, staged)
            if destination.exists() or destination.with_suffix(".meta").exists():
                raise SetupError(f"{destination} appeared during setup; inspect it before retrying.")
            with destination.with_suffix(".meta").open("xb") as target:
                target.write(staged.with_suffix(".meta").read_bytes())
            staged.rename(destination)
        verify_vendor(source, destination)
        print(f"Restored Assets/{name} with original metadata.", flush=True)


def interpreter_info(executable: str) -> dict:
    code = (
        "import json,sys; print(json.dumps({'version': '%s.%s' % sys.version_info[:2], "
        "'prefix': sys.prefix, 'base_prefix': sys.base_prefix}))"
    )
    return json.loads(run(executable, "-c", code, capture=True))


def setup_python(starter: Path, lock: dict, executable: str, verify_only: bool) -> None:
    selected = interpreter_info(executable)
    if selected["version"] not in lock["python_versions"]:
        raise SetupError(
            f"Python {selected['version']} was selected; use Python "
            f"{' or '.join(lock['python_versions'])} (or pass --python PATH)."
        )
    environment = starter / "Tracking/.venv"
    python = environment / ("Scripts/python.exe" if os.name == "nt" else "bin/python")
    if not environment.exists():
        if verify_only:
            raise SetupError(f"Python environment is missing: {environment}")
        run(executable, "-m", "venv", environment)
    if not python.is_file():
        raise SetupError(f"Existing environment is incomplete: {environment}. It was not replaced.")
    installed = interpreter_info(str(python))
    if (installed["version"] != selected["version"]
            or Path(installed["prefix"]).resolve() != environment.resolve()
            or installed["prefix"] == installed["base_prefix"]):
        raise SetupError(
            f"Existing .venv does not match selected Python {selected['version']}; "
            "select its interpreter or create a suitable environment manually."
        )
    if not verify_only:
        run(python, "-m", "pip", "install", "-r", starter / "Tracking/requirements.txt")
    run(python, "-m", "pip", "check")
    versions = json.loads(run(
        python, "-c",
        "import json,cv2,mediapipe; from importlib.metadata import version; "
        "print(json.dumps({p:version(p) for p in ['mediapipe','opencv-contrib-python']}))",
        capture=True,
    ))
    if versions != lock["python_packages"]:
        raise SetupError(f"Installed packages do not match starter-lock.json: {versions}")
    print(f"Verified local Python {installed['version']} packages: {versions}", flush=True)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--python", default=sys.executable, metavar="EXECUTABLE",
                        help="Python 3.12 or 3.14 executable for the local venv (default: running interpreter)")
    parser.add_argument("--assets-only", action="store_true", help="skip Python environment setup/checks")
    parser.add_argument("--verify-only", action="store_true", help="check the existing setup without changing files")
    args = parser.parse_args()
    root = Path(__file__).resolve().parent.parent
    try:
        for name in ("Assets", "Packages", "ProjectSettings"):
            if not (root / name).is_dir():
                raise SetupError(f"Not a Unity project root: {root} (missing {name})")
        lock = json.loads((root / "starter-lock.json").read_text(encoding="utf-8"))
        if lock["schema_version"] != 1:
            raise SetupError("Unsupported starter-lock.json schema version.")
        starter = ensure_starter(root, lock, args.verify_only)
        verify_source(starter, lock)
        restore_assets(root, starter, lock, args.verify_only)
        if not args.assets_only:
            setup_python(starter, lock, args.python, args.verify_only)
            print("Assets, model and Python environment verified.")
        else:
            print("Assets and model verified; Python environment was not checked (--assets-only).")
        print("Camera, Unity Play mode and recordings still need live testing.")
        return 0
    except (SetupError, OSError, ValueError, KeyError, subprocess.CalledProcessError) as error:
        print(f"Setup failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
