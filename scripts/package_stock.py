import argparse
import hashlib
import json
import os
import shutil
import subprocess
import tempfile
from pathlib import Path
from uuid import uuid4
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo


ROOT = Path(__file__).resolve().parents[1]
VERSION = "0.1.0"
LAZER_VERSION = "2026.1117.0"
LAZER_PRODUCT_VERSION = f"{LAZER_VERSION}-lazer+078f5a226368e62fd2974f8eb167303b41d71cab"
RULESET = "osu.Game.Rulesets.ReformPreview.dll"
SUPPORT = f"rulesets/ReformPreview-{LAZER_VERSION}"
MODULES = (
    "reform/evaluate.mjs",
    "vendor/reform/dan_bridge.js",
    "vendor/reform/dan_calibration.js",
    "vendor/reform/dan_rank.js",
    "vendor/reform/osu_parser.js",
    "vendor/reform/LICENSE",
)
LICENSES = (
    "LICENSE",
    "licenses/jint-BSD-2-Clause.txt",
    "licenses/acornima-BSD-3-Clause.txt",
    "licenses/acornima-NOTICE.txt",
)
SOURCE = (
    ".gitignore",
    "global.json",
    "RELEASE_NOTES.md",
    "scripts/install-stock.ps1",
    "scripts/package_stock.py",
    "src/PlayerRatingStore.cs",
    "src/RatingInput.cs",
    "src/ReformAnalysis.cs",
    "src/ReformPanel.cs",
    "stock/packages.lock.json",
    "stock/StockReformPreview.csproj",
    "stock/StockReformRuleset.cs",
    *MODULES,
    *LICENSES,
)


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def docs() -> dict[str, bytes]:
    stock = ROOT / "stock"
    return {
        name: ((stock / name) if (stock / name).is_file() else (ROOT / name)).read_bytes()
        for name in ("README.md", "THIRD-PARTY.md")
    }


def verify_client(exe: Path) -> None:
    if not exe.is_file():
        raise FileNotFoundError(f"osu!lazer executable not found: {exe}")
    product_version = subprocess.check_output(
        [
            "powershell.exe", "-NoProfile", "-NonInteractive", "-Command",
            "(Get-Item -ErrorAction Stop -LiteralPath $env:TAIKO_REFORM_LAZER_EXE).VersionInfo.ProductVersion",
        ],
        text=True,
        env={**os.environ, "TAIKO_REFORM_LAZER_EXE": str(exe)},
    ).strip()
    if product_version != LAZER_PRODUCT_VERSION:
        raise ValueError(f"Expected {LAZER_PRODUCT_VERSION}, found {product_version}.")


def build(args: argparse.Namespace, output: Path) -> None:
    project = ROOT / "stock" / "StockReformPreview.csproj"
    client_reference = f"-p:LazerInstall={args.lazer_install}"
    dotnet = str(args.dotnet)
    restore = [dotnet, "restore", str(project), "--locked-mode", client_reference]
    if args.nuget_packages:
        restore += ["--packages", str(args.nuget_packages.resolve())]
    if args.nuget_source:
        restore += ["--source", args.nuget_source]
    subprocess.run(restore, cwd=ROOT, check=True)
    subprocess.run(
        [dotnet, "build", str(project), "--no-restore", "-c", "Release", "-o", str(output), client_reference],
        cwd=ROOT,
        check=True,
    )


def pack(path: Path, entries: dict[str, bytes]) -> None:
    with ZipFile(path, "w", compression=ZIP_DEFLATED, compresslevel=9) as archive:
        for name, contents in sorted(entries.items()):
            entry = ZipInfo(name)
            entry.compress_type = ZIP_DEFLATED
            entry.external_attr = 0o100644 << 16
            archive.writestr(entry, contents, compresslevel=9)
    with ZipFile(path) as archive:
        if set(archive.namelist()) != set(entries) or any(archive.read(name) != data for name, data in entries.items()):
            raise ValueError(f"Archive verification failed: {path}")


def deliver(staged: Path, destination: Path) -> None:
    # Moving out of a private temporary directory can retain its Windows ACL.
    # Create the replacement beside the destination so it inherits that directory's permissions.
    candidate = destination.with_name(f".{destination.name}.{uuid4().hex}.tmp")
    try:
        with staged.open("rb") as source, candidate.open("xb") as output:
            shutil.copyfileobj(source, output)
        candidate.replace(destination)
    finally:
        candidate.unlink(missing_ok=True)


def main() -> None:
    parser = argparse.ArgumentParser(description="Build the Windows osu!lazer ruleset release and source ZIP.")
    default_lazer = Path(os.environ.get("LOCALAPPDATA", Path.home() / "AppData" / "Local")) / "osulazer" / "current"
    parser.add_argument("--lazer-install", type=Path, default=default_lazer)
    parser.add_argument("--dotnet", default="dotnet", help=".NET SDK launcher (default: dotnet on PATH).")
    parser.add_argument("--nuget-packages", type=Path, help="Optional NuGet cache directory.")
    parser.add_argument("--nuget-source", help="Optional NuGet feed URL or local feed directory.")
    parser.add_argument("--output", type=Path, default=ROOT / "dist")
    args = parser.parse_args()
    args.lazer_install = args.lazer_install.resolve()
    output = args.output.resolve()
    verify_client(args.lazer_install / "osu!.exe")
    source_files = {**docs(), **{name: (ROOT / name).read_bytes() for name in SOURCE}}
    output.mkdir(parents=True, exist_ok=True)

    name = f"TaikoReformLazer-{VERSION}"
    player_zip = f"{name}-win-x64.zip"
    source_zip = f"{name}-source.zip"
    checksum = f"{player_zip}.sha256"
    with tempfile.TemporaryDirectory(prefix="reform-package-", dir=output) as temporary:
        staging = Path(temporary)
        binaries = staging / "build"
        build(args, binaries)
        payload = {
            f"rulesets/{RULESET}": (binaries / RULESET).read_bytes(),
            **{f"{SUPPORT}/{name}": (binaries / name).read_bytes() for name in ("Acornima.dll", "Jint.dll")},
            **{f"{SUPPORT}/{name}": source_files[name] for name in MODULES},
        }
        manifest = {
            "version": VERSION,
            "lazerProductVersion": LAZER_PRODUCT_VERSION,
            "files": {name: sha256(contents).upper() for name, contents in payload.items()},
        }
        runtime = {
            **docs(),
            **{name: source_files[name] for name in LICENSES},
            **payload,
            "Install.ps1": source_files["scripts/install-stock.ps1"],
            "manifest.json": (json.dumps(manifest, indent=2) + "\n").encode("utf-8"),
        }
        pack(staging / player_zip, runtime)
        pack(staging / source_zip, {f"{name}/{path}": contents for path, contents in source_files.items()})
        (staging / checksum).write_text(f"{sha256((staging / player_zip).read_bytes())}  {player_zip}\n", encoding="ascii")
        for artifact in (player_zip, source_zip, checksum):
            deliver(staging / artifact, output / artifact)
            print(output / artifact)


if __name__ == "__main__":
    main()
