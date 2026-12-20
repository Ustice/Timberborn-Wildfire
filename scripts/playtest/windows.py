# /// script
# requires-python = ">=3.11"
# dependencies = ["UnityPy==1.25.4", "pefile==2024.8.26"]
# ///
"""Build a separate Windows tester ZIP from a verified Mac release and fresh Win64 bundles."""
import argparse
from hashlib import sha256
import json
import os
from pathlib import Path
import re
from subprocess import check_output, run
from tempfile import TemporaryDirectory
from zlib import crc32
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

import pefile
import UnityPy

ROOT = Path(__file__).resolve().parents[2]
UNITY = ROOT / "src/Wildfire.Unity"
EDITOR = (UNITY / "UnityBatchmodeProject/ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split()[-1]
REPO = "Ustice/Timberborn-Wildfire"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def reference(version, archive, stage):
    tag = f"repos/{REPO}/releases/tags/{version}"
    release = json.loads(check_output(["gh", "api", tag]))
    require(release["prerelease"] and not release["draft"] and release["tag_name"] == version,
            "Expected a published numbered Mac playtest")
    digest = sha256(archive.read_bytes()).hexdigest()
    name = f"Wildfire-{version}-macOS-{digest[:12]}.zip"
    require(any(a["name"] == name and a["digest"] == "sha256:" + digest and a["state"] == "uploaded"
                for a in release["assets"]), "Mac reference ZIP differs from the published package")
    head = release["target_commitish"]
    require(re.fullmatch("[0-9a-f]{40}", head), "Expected an immutable reference commit")
    run(["git", "diff", "--exit-code", "--quiet", head, "--", "src", "build"], cwd=ROOT, check=True)
    with ZipFile(archive) as source:
        source.extractall(stage)
    # Reuse the Mac validator unchanged, including every mod data file and ZIP member.
    validate = ('import { validateTimberbornModArtifact } from "./scripts/release-package-validation";'
                'console.log(JSON.stringify(validateTimberbornModArtifact('
                'process.env.STAGED_MOD, "Wildfire", process.env.REFERENCE_ZIP)))')
    env = dict(os.environ, WILDFIRE_PLAYTEST_BUILD=version.split(".")[-1],
               STAGED_MOD=str(stage / "Wildfire"), REFERENCE_ZIP=str(archive))
    return json.loads(check_output(["bun", "-e", validate], cwd=ROOT, env=env))


def check_dll(blob, name):
    pe = pefile.PE(data=blob, fast_load=True)
    clr = pe.OPTIONAL_HEADER.DATA_DIRECTORY[14]
    # PE32 + I386 + ILONLY, with neither 32BITREQUIRED nor 32BITPREFERRED.
    require(pe.FILE_HEADER.Machine == 0x14c and pe.OPTIONAL_HEADER.Magic == 0x10b and
            clr.VirtualAddress and pe.get_dword_at_rva(clr.VirtualAddress + 16) == 1,
            f"Expected an AnyCPU assembly in {name}")


def check_compute(shader):
    expected = set(re.findall(r"^#pragma kernel (\w+)", (UNITY / (shader["m_Name"] + ".compute")).read_text(), re.M))
    variants = shader["variants"]
    require(expected and {v["targetRenderer"] for v in variants} >= {2, 18}, "Missing D3D11 or D3D12")
    for variant in variants:
        if variant["targetRenderer"] not in (2, 18):
            continue
        require({k["name"] for k in variant["kernels"]} == expected, "Unexpected compute kernels")
        for kernel in variant["kernels"]:
            codes = kernel["uniqueVariants"]
            require(codes and all(bytes(v["code"]).startswith(b"DXBC") for v in codes),
                    f"Missing Direct3D bytecode for {kernel['name']}")


def bundle_files(folder, mac, original):
    name = mac.removesuffix("_mac") + "_win"
    binary, manifest = folder / name, folder / (name + ".manifest")
    require(all(p.is_file() and not p.is_symlink() for p in (binary, manifest)), f"Missing regular files for {name}")
    blob, sidecar = binary.read_bytes(), manifest.read_bytes()
    text = sidecar.decode()
    expected = sorted(re.findall(r"^- (Assets/WildfireGenerated/.+)$", original, re.M))
    require(expected and sorted(re.findall(r"^- (Assets/.+)$", text, re.M)) == expected and
            text.rstrip().endswith("Dependencies: []") and f"UnityVersion: {EDITOR}" in text.splitlines(),
            f"Wrong manifest for {name}")
    env = UnityPy.load(blob)
    require(len(env.assets) == 1 and env.assets[0].target_platform.name == "StandaloneWindows64" and
            env.assets[0].unity_version == EDITOR, f"Wrong platform or editor for {name}")
    require(sorted(env.container) == sorted(path.lower() for path in expected), f"Wrong assets for {name}")
    ids = [o.read_typetree()["m_AssetBundleName"] for o in env.objects if o.type.name == "AssetBundle"]
    require(ids == [name], f"Wrong internal name for {name}")
    require(f"CRC: {crc32(env.assets[0].reader.bytes)}" in text.splitlines(), f"Mismatched CRC for {name}")
    for asset in env.objects:
        if asset.type.name == "AssetBundle":
            continue
        if asset.type.name == "ComputeShader":
            check_compute(asset.read_typetree())
        elif asset.type.name == "Shader":
            require(4 in asset.read_typetree()["platforms"] and b"DXBC" in asset.get_raw_data(),
                    f"Missing Direct3D shader in {name}")
        else:
            require(asset.type.name == "TextAsset" and name == "wildfire_diagnostic_win", "Unexpected asset")
    return {"ComputeShaders/" + name: blob, "ComputeShaders/" + name + ".manifest": sidecar}


def player_files(mod, summary, bundles):
    files = {path: (mod / path).read_bytes() for path in summary["files"]}
    for path, data in files.items():
        if path.endswith(".dll"):
            check_dll(data, path)
    for mac in summary["requiredBundles"]:
        files.pop("ComputeShaders/" + mac)
        source = files.pop("ComputeShaders/" + mac + ".manifest").decode()
        files.update(bundle_files(bundles, mac, source))
    manifest = json.loads(files["manifest.json"])
    require("macOS Experimental" in manifest["Description"], "Review the platform description")
    manifest["Description"] = manifest["Description"].replace("macOS Experimental", "Windows x64 Experimental")
    files["manifest.json"] = (json.dumps(manifest, indent=2) + "\n").encode()
    require(len(files) == summary["fileCount"] == len({p.casefold() for p in files}), "Windows file collision")
    return {"Wildfire/" + path: data for path, data in files.items()}


def build(version, archive, bundles, output):
    with TemporaryDirectory() as tmp:
        stage = Path(tmp)
        summary = reference(version, archive, stage)
        files = player_files(stage / "Wildfire", summary, bundles)
        files["LICENSE.txt"] = (ROOT / "LICENSE").read_bytes()
        files["NOTICE.md"] = (ROOT / "NOTICE.md").read_bytes()
        files["windows-test.txt"] = (ROOT / "docs/release/windows-test.txt").read_bytes()
        package = stage / f"Wildfire-{version}-Windows-x64-Experimental.zip"
        with ZipFile(package, "x") as target:
            for path, data in sorted(files.items()):
                target.writestr(ZipInfo(path), data, compress_type=ZIP_DEFLATED)
        with ZipFile(package) as check:
            require(check.namelist() == sorted(files) and all(check.read(p) == data for p, data in files.items()),
                    "Windows ZIP differs from staging")
        data = package.read_bytes()
        line = f"{sha256(data).hexdigest()}  {package.name}\n"
        output.mkdir(parents=True, exist_ok=False)
        (output / package.name).write_bytes(data)
        (output / "SHA256.txt").write_text(line)
        (output / "windows-test.txt").write_bytes(files["windows-test.txt"])
        print(line, end="")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("version", type=str)
    for arg in ("mac_zip", "bundles", "output"):
        parser.add_argument(arg, type=Path)
    args = parser.parse_args()
    require(re.fullmatch(r"0\.1\.0\.[1-9]\d*", args.version), "Expected a numbered playtest")
    build(args.version, args.mac_zip.resolve(), args.bundles, args.output)
