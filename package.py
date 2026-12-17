#!/usr/bin/env python3
"""Package GordianQoL for release: ready-to-copy zips that include the BepInEx loader.

    python3 package.py <GordianQoL.dll> <version> <output dir> [<download cache dir>]

For each of 32-bit and 64-bit Windows games (which also covers Linux/Steam Deck via Proton),
this takes the official BepInEx 5.4.23.5 zip, checks it against the SHA-256 GitHub publishes
for it, and writes

    GordianQoL-<version>-Windows-64bit.zip / -32bit.zip

containing BepInEx unmodified, BepInEx/plugins/GordianQoL.dll, a short read-me and the
third-party licenses. Everything in the zip goes straight into the game folder.

The zips are deterministic: every entry gets the same timestamp (SOURCE_DATE_EPOCH, else the
last git commit's time), and entries are written in sorted order, so the same inputs always
give byte-identical zips. SHA256SUMS.txt lists the zips and the bare DLL.
"""
import hashlib
import os
import subprocess
import sys
import time
import urllib.request
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
BEPINEX_VERSION = "5.4.23.5"
# The official release assets and the SHA-256 GitHub publishes for them
# (https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5).
BEPINEX = {
    "32bit": ("BepInEx_win_x86_5.4.23.5.zip",
              "37651c79e40d6f909572a4f461ac25350bb3ef8fe7fbd29f1aa8791a33b84c82"),
    "64bit": ("BepInEx_win_x64_5.4.23.5.zip",
              "82f9878551030f54657792c0740d9d51a09500eeae1fba21106b0c441e6732c4"),
}
URL = "https://github.com/BepInEx/BepInEx/releases/download/v" + BEPINEX_VERSION + "/"
HANDLER = {"32bit": "UnityCrashHandler32.exe", "64bit": "UnityCrashHandler64.exe"}
LICENSES = ["BepInEx-LICENSE.txt", "UnityDoorstop-LICENSE.txt", "HarmonyX-LICENSE.txt",
            "MonoMod-LICENSE.txt", "Mono.Cecil-LICENSE.txt", "THIRD-PARTY-NOTICES.txt"]


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 16), b""):
            h.update(block)
    return h.hexdigest()


def fetch(name, expected, cache):
    """Download an official BepInEx zip once, and refuse it unless its hash matches."""
    os.makedirs(cache, exist_ok=True)
    path = os.path.join(cache, name)
    if not os.path.exists(path) or sha256(path) != expected:
        print("downloading " + URL + name)
        tmp = path + ".part"
        with urllib.request.urlopen(URL + name, timeout=60) as r, open(tmp, "wb") as f:
            f.write(r.read())
        os.replace(tmp, path)
    actual = sha256(path)
    if actual != expected:
        os.remove(path)
        sys.exit("ERROR: " + name + " has SHA-256 " + actual + ", expected " + expected + ". Not packaging it.")
    return path


def timestamp():
    if os.environ.get("SOURCE_DATE_EPOCH"):
        return int(os.environ["SOURCE_DATE_EPOCH"])
    try:
        return int(subprocess.check_output(["git", "-C", HERE, "log", "-1", "--format=%ct"]).strip())
    except Exception:
        return 1767225600   # 2026-01-01, if not in a git checkout


def main():
    if len(sys.argv) < 4:
        sys.exit(__doc__)
    dll, version, out = sys.argv[1], sys.argv[2], sys.argv[3]
    cache = sys.argv[4] if len(sys.argv) > 4 else os.path.join(out, "cache")
    os.makedirs(out, exist_ok=True)
    when = time.gmtime(max(timestamp(), 315532800))[:6]   # zip times start in 1980

    with open(dll, "rb") as f:
        dll_bytes = f.read()
    third = os.path.join(HERE, "third-party")
    with open(os.path.join(third, "GordianQoL-README.txt"), encoding="utf-8") as f:
        readme_template = f.read()
    licenses = {}
    for name in LICENSES:
        with open(os.path.join(third, name), "rb") as f:
            licenses["BepInEx/licenses/" + name] = f.read()
    with open(os.path.join(HERE, "LICENSE"), "rb") as f:
        licenses["BepInEx/licenses/GordianQoL-LICENSE.txt"] = f.read()

    outputs = []
    for arch in ("64bit", "32bit"):
        other = "32bit" if arch == "64bit" else "64bit"
        name, expected = BEPINEX[arch]
        source = fetch(name, expected, cache)

        files = {}
        with zipfile.ZipFile(source) as z:
            for info in z.infolist():
                if not info.is_dir():
                    files[info.filename] = z.read(info)
        if "winhttp.dll" not in files or "BepInEx/core/BepInEx.dll" not in files:
            sys.exit("ERROR: " + name + " doesn't look like a BepInEx 5 Windows release.")
        files["BepInEx/plugins/GordianQoL.dll"] = dll_bytes
        files.update(licenses)
        readme = (readme_template.replace("__VERSION__", version)
                  .replace("__ARCH__", arch.replace("bit", "-bit")).replace("__OTHERARCH__", other.replace("bit", "-bit"))
                  .replace("__CRASHHANDLER__", HANDLER[arch]).replace("__OTHERHANDLER__", HANDLER[other]))
        files["GordianQoL-README.txt"] = readme.replace("\n", "\r\n").encode("utf-8")   # Notepad-friendly

        target = os.path.join(out, "GordianQoL-" + version + "-Windows-" + arch + ".zip")
        tmp = target + ".part"
        with zipfile.ZipFile(tmp, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
            for path in sorted(files):
                info = zipfile.ZipInfo(path, date_time=when)
                info.compress_type = zipfile.ZIP_DEFLATED
                info.external_attr = 0o644 << 16
                info.create_system = 3
                z.writestr(info, files[path])
        os.replace(tmp, target)
        outputs.append(target)
        print("packaged " + target + " (" + str(len(files)) + " files, BepInEx " + arch + ")")

    bare = os.path.join(out, "GordianQoL.dll")
    with open(bare, "wb") as f:
        f.write(dll_bytes)
    outputs.append(bare)
    with open(os.path.join(out, "SHA256SUMS.txt"), "w", newline="\n") as f:
        for path in outputs:
            f.write(sha256(path) + "  " + os.path.basename(path) + "\n")
    print("wrote " + os.path.join(out, "SHA256SUMS.txt"))


if __name__ == "__main__":
    main()
