"""Build, test and package a portable x64 release using an explicit file list."""
import json
from pathlib import Path
from shutil import copyfile
import struct
import subprocess
import tempfile
import zipfile
from xml.etree import ElementTree

from ocr_models import FILES, models, sha

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / "desktop"
OUT = ROOT / "dist"
WEB = "REDLINE-PC.html"
PROJECT = "windows/Redline.csproj"
VERSION = ElementTree.parse(APP / PROJECT).findtext(".//Version")
ARCHIVE = f"REDLINE-POE2-1.0-Windows-x64-v{VERSION}.zip"
NATIVE = {
    "libSkiaSharp.dll": "skiasharp.nativeassets.win32/4.159.0",
    "onnxruntime.dll": "microsoft.ml.onnxruntime/1.26.0",
    "onnxruntime_providers_shared.dll": "microsoft.ml.onnxruntime/1.26.0",
}
NOTICES = [
    ("microsoft.netcore.app.runtime.win-x64/10.0.16", "DotNet", ["LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"]),
    ("microsoft.windowsdesktop.app.runtime.win-x64/10.0.16", "WinForms", ["LICENSE"]),
    ("microsoft.ml.onnxruntime/1.26.0", "ONNXRuntime", ["LICENSE", "ThirdPartyNotices.txt", "Privacy.md"]),
    ("system.numerics.tensors/9.0.0", "Tensors", ["LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"]),
    ("skiasharp/4.159.0", "SkiaSharp", ["LICENSE.txt"]),
    ("skiasharp.nativeassets.win32/4.159.0", "SkiaNative", ["LICENSE.txt", "THIRD-PARTY-NOTICES.txt"]),
]
EXAMPLES = {
    "trade-base-Instant": "01-즉시구매", "trade-base-All": "02-직접거래-포함",
    "trade-runeforged-Instant": "03-룬벼림-슬리버텅", "trade-zealot-Instant": "04-슬리버텅",
    "great": "05-화폐", "compare": "06-수동-비교", "guide": "07-발굴터",
}

def run(*args, cwd=APP):
    subprocess.run(args, cwd=cwd, check=True)

def verify_pe(raw, exe):
    pos = struct.unpack_from("<I", raw, 60)[0]
    if raw[:2] != b"MZ" or raw[pos:pos+6] != b"PE\0\0\x64\x86":
        raise ValueError("Expected AMD64 Windows PE")
    if exe and (b'level="asInvoker" uiAccess="false"' not in raw or
                f'version="{VERSION}.0"'.encode() not in raw or
                struct.unpack_from("<H", raw, pos + 24 + 68)[0] != 2):
        raise ValueError("Incorrect application manifest or subsystem")

def contents(publish):
    folders = json.loads((APP / "windows/obj/project.assets.json").read_bytes())["packageFolders"]
    def nuget(rel):
        return next(Path(directory) / rel for directory in folders if (Path(directory) / rel).is_file())
    entries = {}
    def put(name, data):
        if isinstance(data, Path):
            data = data.read_bytes()
        elif isinstance(data, str):
            data = data.replace("\r\n", "\n").replace("\n", "\r\n").encode("utf-8-sig")
        if not data or name in entries:
            raise ValueError("Missing or duplicate file " + name)
        entries[name] = data

    for file in ("REDLINE.exe", *NATIVE):
        raw = (publish / file).read_bytes()
        verify_pe(raw, file.endswith(".exe"))
        if file in NATIVE and raw != nuget(f"{NATIVE[file]}/runtimes/win-x64/native/{file}").read_bytes():
            raise ValueError("Unmatched native library " + file)
        put(file, raw)
    for file in models(verify_only=True):
        put("models/" + file.name, file)
    put(WEB, ROOT / WEB)
    put("01-시작하기.txt", (APP / "windows/QuickStart.txt").read_text(encoding="utf-8"))
    put("02-업데이트-내용.txt", (ROOT / "CHANGELOG.md").read_text(encoding="utf-8"))
    for key, name in EXAMPLES.items():
        put("examples/" + name + ".png", APP / (".build/design/" + key + ".png"))
    for directory, product, files in NOTICES:
        for name in files:
            put("licenses/" + product + "-" + name + (".txt" if name == "LICENSE" else ""), nuget(directory + "/" + name))
    for name in ("THIRD-PARTY.txt", "PaddleOCR-LICENSE.txt"):
        put("licenses/" + name, ROOT / "licenses" / name)
    put("licenses/REDLINE.txt", ROOT / "LICENSE")
    sources = ["PaddleOCR mobile models, Apache-2.0. Weights unchanged.",
               "Character dictionaries extracted from inference.yml PostProcess.character_dict."]
    for name, (repo, rev, weights, config, dictionary) in FILES.items():
        sources += [name, f"https://huggingface.co/PaddlePaddle/{repo}/tree/{rev}", "onnx " + weights]
        if dictionary:
            sources += ["yml " + config, "json " + dictionary]
    put("licenses/PaddleOCR-Models.txt", "\n".join(sources) + "\n")
    body = "".join(f"{sha(entries[k])}  {k}\n" for k in sorted(entries))
    put("SHA256SUMS.txt", body.encode("utf-8"))
    return entries

def write_zip(publish):
    OUT.mkdir(exist_ok=True)
    entries = contents(publish)
    tmp = OUT / (ARCHIVE + ".tmp")
    with zipfile.ZipFile(tmp, mode="w", compression=zipfile.ZIP_DEFLATED, compresslevel=7) as output:
        for name, data in sorted(entries.items()):
            output.writestr(name, data)
    with zipfile.ZipFile(tmp) as check:
        if check.testzip() or set(check.namelist()) != set(entries):
            raise ValueError("ZIP validation failed")
        for line in check.read("SHA256SUMS.txt").decode().splitlines():
            digest, name = line.split("  ", 1)
            if sha(check.read(name)) != digest:
                raise ValueError("Archive checksum failed for " + name)
    tmp.replace(OUT / ARCHIVE)
    copyfile(ROOT / WEB, OUT / WEB)
    sums = "".join(f"{sha((OUT/f).read_bytes())}  {f}\n" for f in (ARCHIVE, WEB))
    (OUT / "SHA256SUMS.txt").write_bytes(sums.encode())
    print("Verified", len(entries), "files\n" + sums)

def main():
    run("node", "tools/build.mjs", "--check", cwd=ROOT)
    run("node", "--test", *sorted(str(p) for p in (ROOT / "tests").glob("*.test.cjs")), cwd=ROOT)
    models()
    run("dotnet", "restore", "Test/Test.csproj")
    run("dotnet", "restore", PROJECT, "-r", "win-x64")
    run("dotnet", "run", "--project", "Test", "-c", "Release", "--no-restore", "--", "unit", "render", "ocr", "pipe")
    with tempfile.TemporaryDirectory(dir=APP / ".build") as temp:
        run("dotnet", "publish", PROJECT, "-r", "win-x64", "--self-contained", "true",
            "--no-restore", "-c", "Release", "-o", temp)
        write_zip(Path(temp))

if __name__ == "__main__":
    main()
