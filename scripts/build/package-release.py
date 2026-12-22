#!/usr/bin/env python3
"""Package REL-002 build outputs without logs, local saves or debug-symbol folders."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tarfile
import tempfile
import zipfile


TARGETS = {
    "macos": ("macOS-arm64", ".zip"),
    "windows64": ("Windows-x64", ".zip"),
    "linux64": ("Linux-x64", ".tar.gz"),
    "server-linux64": ("Server-Linux-x64", ".tar.gz"),
}


def ignored(_directory, names):
    return [name for name in names if name.endswith("_BurstDebugInformation_DoNotShip")
            or "BackUpThisFolder_ButDontShipItWithYourGame" in name
            or name in ("unity-build.log", ".DS_Store")
            or name.endswith((".log", ".pdb", ".mdb"))]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("build_root", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    repo = Path(__file__).resolve().parents[2]
    builds = {}
    for target in TARGETS:
        folder = args.build_root / target
        info = json.loads((folder / "BUILD_INFO.json").read_text())
        if info["result"] != "Succeeded" or info["development"] or info["target"] != target:
            raise SystemExit("Not a successful release build: " + target)
        builds[target] = (folder, info)
    commits = {info["commit"] for _, info in builds.values()}
    if len(commits) != 1:
        raise SystemExit("All four builds must use the same source commit.")
    commit = commits.pop()
    args.output.mkdir(parents=True, exist_ok=True)
    checksums = []
    for target, (label, extension) in TARGETS.items():
        folder, _ = builds[target]
        name = "ScrappyGoblins-" + label
        archive = args.output / (name + "-" + commit[:7] + extension)
        if archive.exists():
            raise SystemExit("Refusing to overwrite an existing archive: " + str(archive))
        with tempfile.TemporaryDirectory(prefix="sg-release-package-") as temporary:
            staged = Path(temporary) / name
            shutil.copytree(folder, staged, symlinks=True, ignore=ignored)
            shutil.copy2(repo / "docs/asset-list/asset-register.csv", staged / "asset-register.csv")
            (staged / "README.txt").write_text(
                "Scrappy Goblins — M-04 Release Candidate\n"
                + "Source: " + commit + "\n\n"
                + "Đây là bản nghiệm thu, chưa phải xác nhận hoàn tất QA M-04.\n"
                + "Giải nén đầy đủ thư mục trước khi chạy. Xem BUILD_INFO.json để kiểm tra baseline.\n"
                + "Online cần Nakama và Match Server được deploy cùng phiên bản.\n"
                + "Cấu hình host bằng SG_NAKAMA_HOST và SG_NET_ADDRESS; mặc định là localhost.\n"
                + "Client Windows/Linux vẫn cần được thành viên chạy thử trên đúng OS.\n",
                encoding="utf-8")
            if target == "macos":
                subprocess.run(["ditto", "-c", "-k", "--sequesterRsrc", "--keepParent", str(staged), str(archive.resolve())], check=True)
            elif extension == ".zip":
                with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=4) as packaged:
                    for path in sorted(staged.rglob("*")):
                        packaged.write(path, path.relative_to(staged.parent))
            else:
                with tarfile.open(archive, "w:gz", compresslevel=4) as packaged:
                    packaged.add(staged, arcname=name)
        digest = hashlib.sha256()
        with archive.open("rb") as binary:
            for block in iter(lambda: binary.read(1024 * 1024), b""):
                digest.update(block)
        checksums.append(digest.hexdigest() + "  " + archive.name)
        print(archive.name, archive.stat().st_size)
    (args.output / "SHA256SUMS.txt").write_text("\n".join(checksums) + "\n")
    (args.output / "BUILD_MANIFEST.json").write_text(json.dumps(
        {"commit": commit, "builds": {target: info for target, (_, info) in builds.items()}}, indent=2) + "\n")


if __name__ == "__main__":
    main()
