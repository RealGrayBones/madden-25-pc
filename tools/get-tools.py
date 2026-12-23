"""Puts the tools that build the game in one folder. Installs nothing in Windows and needs no
administrator rights. To undo, delete the folder.

  get-tools.py <folder> --accept-license [--pack <file>]

- LLVM, CMake and Ninja come from one small pack in the releases of this project. It has unchanged
  files from their official downloads.
- The C++ libraries and the Windows SDK come from Microsoft's own servers, with the same list of
  downloads that the Visual Studio installer uses. --accept-license says that the player accepts
  the license terms of Microsoft: https://visualstudio.microsoft.com/license-terms/

Every download is checked against its SHA-256. The last thing written is ready.json, so a run that
was cut short never looks finished.
"""

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tarfile
import time
import urllib.request
import zipfile

PACK_URL = "https://github.com/RealGrayBones/madden-25-pc/releases/download/v0.2.2-beta.3/madden25-build-tools-1.tar.xz"
PACK_SHA256 = "9d83d0e35addb2e4726bd6afae0365dcdc063c456222e8432ca1d4eca7304d73"
# The last version of Visual Studio 2022. The engine is made with the same C++ libraries.
CHANNEL_URL = "https://aka.ms/vs/17/release/channel"
MSVC = "14.44"
WINDOWS_SDK = "26100"
# Changes when a folder from an older version of this script has to be made again.
VERSION = 1

progress_part = 0.0


def say(part, text):
    """The two launchers read these lines."""
    global progress_part
    progress_part = part
    print(f"progress {part:.3f} {text}", flush=True)


def fail(text):
    print(text, flush=True)
    sys.exit(1)


def sha256_of(path):
    digest = hashlib.sha256()
    with open(path, "rb") as file:
        while block := file.read(1 << 20):
            digest.update(block)
    return digest.hexdigest()


def download(url, path, sha256=None):
    if os.path.exists(path) and sha256 and sha256_of(path) == sha256.lower():
        return
    os.makedirs(os.path.dirname(path), exist_ok=True)
    part = path + ".part"
    problem = ""
    for attempt in range(4):
        if attempt:
            time.sleep(3 * attempt)
        try:
            with urllib.request.urlopen(url, timeout=60) as source, open(part, "wb") as file:
                shutil.copyfileobj(source, file, 1 << 20)
        except OSError as error:
            problem = str(error)
            # Windows gets missing root certificates only for its own programs, and curl is one.
            curl = os.path.join(os.environ.get("SystemRoot", ""), "System32", "curl.exe")
            if not os.path.exists(curl):
                continue
            done = subprocess.run([curl, "-fsSL", "-o", part, url], capture_output=True, text=True)
            if done.returncode:
                problem = done.stderr.strip() or f"curl stopped with {done.returncode}"
                continue
        if sha256 and sha256_of(part) != sha256.lower():
            problem = "the file is not the expected one"
            continue
        os.replace(part, path)
        return
    fail(f"This download did not work: {url}\n{problem}\nCheck the internet connection, then try again.")


def numbers(version):
    return tuple(int(part) for part in re.findall(r"\d+", version))


class Packages:
    """The list of downloads of the Visual Studio installer."""

    def __init__(self, manifest):
        self.by_id = {}
        for package in manifest["packages"]:
            self.by_id.setdefault(package["id"].lower(), []).append(package)

    def get(self, name):
        found = self.by_id.get(name.lower(), [])
        for package in found:
            if package.get("language") in (None, "neutral", "en-US"):
                return package
        fail(f"Microsoft's list of downloads has no {name} any more. Please report this.")

    def msvc_version(self):
        pattern = re.compile(r"microsoft\.vc\.(" + re.escape(MSVC) + r"\.[0-9.]+)\.crt\.headers\.base$")
        versions = [match.group(1) for match in map(pattern.match, self.by_id) if match]
        if not versions:
            fail(f"Microsoft's list of downloads has no C++ libraries {MSVC} any more. Please report this.")
        return max(versions, key=numbers)

    def windows_sdk(self):
        """All payloads of the Windows SDK by file name, without the folder."""
        for prefix in ("Microsoft.VisualStudio.Component.Windows11SDK.", "Microsoft.VisualStudio.Component.Windows10SDK."):
            component = self.by_id.get((prefix + WINDOWS_SDK).lower())
            if not component:
                continue
            for name in component[0].get("dependencies", {}):
                for package in self.by_id.get(name.lower(), []):
                    files = {}
                    for payload in package.get("payloads", []):
                        files[re.split(r"[\\/]", payload["fileName"])[-1]] = payload
                    if any(name.endswith(".msi") for name in files):
                        return files
        fail(f"Microsoft's list of downloads has no Windows SDK {WINDOWS_SDK} any more. Please report this.")


def inside(folder, name):
    """The path of a file from an archive, never outside of the folder."""
    path = os.path.normpath(os.path.join(folder, name))
    if not path.startswith(os.path.normpath(folder) + os.sep):
        fail(f"A download has a wrong path in it: {name}")
    return path


def unpack_vsix(path, folder):
    with zipfile.ZipFile(path) as archive:
        for entry in archive.infolist():
            name = urllib.request.unquote(entry.filename)
            if not name.startswith("Contents/") or entry.is_dir():
                continue
            target = inside(folder, name[len("Contents/"):])
            os.makedirs(os.path.dirname(target), exist_ok=True)
            with archive.open(entry) as source, open(target, "wb") as file:
                shutil.copyfileobj(source, file, 1 << 20)


def unpack_msi(path, folder):
    """An administrative install only copies the files of the package to a folder."""
    if os.name != "nt":
        done = subprocess.run(["msiextract", "-C", folder, path], capture_output=True, text=True)
        if done.returncode:
            fail(f"{os.path.basename(path)} was not unpacked: {done.stderr}")
        return
    msiexec = os.path.join(os.environ["SystemRoot"], "System32", "msiexec.exe")
    for _ in range(40):
        code = subprocess.run(f'"{msiexec}" /a "{path}" /qn TARGETDIR="{folder}"').returncode
        if code != 1618:  # Another installation is running.
            break
        time.sleep(3)
    if code:
        fail(f"{os.path.basename(path)} was not unpacked. Windows Installer stopped with {code}.")
    copy = os.path.join(folder, os.path.basename(path))
    if os.path.exists(copy):
        os.remove(copy)


def cabinets_of(path):
    """The names of the cabinet files that an installer package needs beside it."""
    with open(path, "rb") as file:
        return sorted({name.decode() for name in re.findall(rb"[0-9a-f]{32}\.cab", file.read())})


def get_pack(folder, given):
    pack = given or os.path.join(folder, "downloads", "build-tools.tar.xz")
    if not given:
        download(PACK_URL, pack, PACK_SHA256)
    elif sha256_of(pack) != PACK_SHA256:
        fail(f"{pack} is not the expected pack of build tools.")
    say(0.12, "Unpacking the compiler...")
    with tarfile.open(pack) as archive:
        archive.extractall(folder, filter="data")


def get_microsoft(folder):
    downloads = os.path.join(folder, "downloads")
    say(0.2, "Reading Microsoft's list of downloads...")
    channel_file = os.path.join(downloads, "channel.json")
    download(CHANNEL_URL, channel_file)
    with open(channel_file, encoding="utf-8-sig") as file:
        channel = json.load(file)
    item = next(item for item in channel["channelItems"] if item["id"] == "Microsoft.VisualStudio.Manifests.VisualStudio")
    # No checksum here: the one in the channel is not always the one of the file.
    manifest_file = os.path.join(downloads, "manifest.json")
    download(item["payloads"][0]["url"], manifest_file)
    with open(manifest_file, encoding="utf-8-sig") as file:
        packages = Packages(json.load(file))

    version = packages.msvc_version()
    target = os.path.join(folder, "ms")
    payloads = []
    names = [f"microsoft.vc.{version}.{name}" for name in (
        # msvcrt.lib is in the one for the Store, and desktop programs need it too.
        "crt.headers.base", "crt.x64.desktop.base", "crt.redist.x64.base", "crt.x64.store.base")]
    if names[2] not in packages.by_id:
        # Some versions keep the runtime under another number, and only this package names it.
        listed = packages.get("microsoft.visualcpp.crt.redist.x64").get("dependencies", {})
        names[2] = next((name for name in listed if name.lower().endswith(".base")), names[2])
    for name in names:
        for payload in packages.get(name)["payloads"]:
            payloads.append((re.split(r"[\\/]", payload["fileName"])[-1], payload))
    for index, (name, payload) in enumerate(payloads):
        say(0.25 + 0.2 * index / len(payloads), "Getting the C++ libraries from Microsoft...")
        path = os.path.join(downloads, f"{index}-{name}")
        download(payload["url"], path, payload["sha256"])
        unpack_vsix(path, target)

    sdk = packages.windows_sdk()
    installers = [
        "Windows SDK for Windows Store Apps Tools-x86_en-us.msi",
        "Windows SDK for Windows Store Apps Headers-x86_en-us.msi",
        "Windows SDK for Windows Store Apps Headers OnecoreUap-x86_en-us.msi",
        "Windows SDK for Windows Store Apps Libs-x86_en-us.msi",
        "Universal CRT Headers Libraries and Sources-x86_en-us.msi",
        "Windows SDK Desktop Headers x64-x86_en-us.msi",
        "Windows SDK Desktop Headers x86-x86_en-us.msi",
        "Windows SDK OnecoreUap Headers x64-x86_en-us.msi",
        "Windows SDK OnecoreUap Headers x86-x86_en-us.msi",
        "Windows SDK Desktop Libs x64-x86_en-us.msi",
    ]
    installers = [name for name in installers if name in sdk]
    if len(installers) < 6:
        fail("Microsoft's Windows SDK has other files than expected. Please report this.")
    for index, name in enumerate(installers):
        say(0.45 + 0.5 * index / len(installers), "Getting the Windows SDK from Microsoft...")
        path = os.path.join(downloads, "sdk", name)
        download(sdk[name]["url"], path, sdk[name]["sha256"])
        for cabinet in cabinets_of(path):
            if cabinet in sdk:
                download(sdk[cabinet]["url"], os.path.join(downloads, "sdk", cabinet), sdk[cabinet]["sha256"])
        unpack_msi(path, target)
    # msiextract keeps this folder, and Windows Installer does not.
    nested = os.path.join(target, "Program Files", "Windows Kits")
    if os.path.isdir(nested):
        shutil.move(nested, os.path.join(target, "Windows Kits"))


def only_folder(path, pattern):
    names = [name for name in os.listdir(path) if re.fullmatch(pattern, name)] if os.path.isdir(path) else []
    if not names:
        fail(f"The tools are not complete, {path} is missing or empty.")
    return max(names, key=numbers)


def describe(folder):
    """What common.ps1 needs to use the tools. All paths are relative, so the folder can move."""
    msvc = only_folder(os.path.join(folder, "ms", "VC", "Tools", "MSVC"), r"[0-9.]+")
    kits = os.path.join(folder, "ms", "Windows Kits", "10")
    sdk = only_folder(os.path.join(kits, "Include"), r"10\.[0-9.]+")
    vc = f"ms/VC/Tools/MSVC/{msvc}"
    include = f"ms/Windows Kits/10/Include/{sdk}"
    lib = f"ms/Windows Kits/10/Lib/{sdk}"
    redist_root = os.path.join(folder, "ms", "VC", "Redist", "MSVC")
    redist = only_folder(redist_root, r"[0-9.]+")
    crt = [name for name in os.listdir(os.path.join(redist_root, redist, "x64")) if name.endswith(".CRT")]
    result = {
        "version": VERSION,
        "msvc": msvc,
        "sdk": sdk,
        "path": ["llvm/bin", "cmake/bin", "ninja", f"ms/Windows Kits/10/bin/{sdk}/x64"],
        "include": [f"{vc}/include", f"{include}/ucrt", f"{include}/shared", f"{include}/um", f"{include}/winrt"],
        "lib": [f"{vc}/lib/x64", f"{lib}/ucrt/x64", f"{lib}/um/x64"],
        "runtime": f"ms/VC/Redist/MSVC/{redist}/x64/{crt[0]}" if crt else "",
    }
    # One file from each, so a folder that is there but wrong is noticed now.
    for path in (
        "llvm/bin/clang++.exe", "llvm/bin/lld-link.exe", "cmake/bin/cmake.exe", "ninja/ninja.exe",
        f"{vc}/include/vector", f"{vc}/lib/x64/msvcrt.lib", f"{vc}/lib/x64/msvcprt.lib",
        f"{vc}/lib/x64/vcruntime.lib", f"{vc}/lib/x64/oldnames.lib", f"{include}/ucrt/stdio.h", f"{include}/um/d3d12.h",
        f"{lib}/ucrt/x64/ucrt.lib", f"{lib}/um/x64/kernel32.lib", f"{lib}/um/x64/dbghelp.lib",
        f"{result['runtime']}/msvcp140.dll", f"{result['runtime']}/vcruntime140.dll",
    ):
        wanted = os.path.join(folder, *path.split("/"))
        # The names in the Windows SDK have capitals that differ from version to version.
        names = {name.lower() for name in os.listdir(os.path.dirname(wanted))} if os.path.isdir(os.path.dirname(wanted)) else set()
        if os.path.basename(wanted).lower() not in names:
            fail(f"The tools are not complete, {path} is missing. Please report this.")
    return result


def main():
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser()
    parser.add_argument("folder")
    parser.add_argument("--accept-license", action="store_true")
    parser.add_argument("--pack", default="", help="use this copy of the pack and download none")
    options = parser.parse_args()
    folder = os.path.abspath(options.folder)
    ready = os.path.join(folder, "ready.json")
    if os.path.exists(ready):
        with open(ready, encoding="utf-8") as file:
            if json.load(file).get("version") == VERSION:
                return
    if not options.accept_license:
        fail("Accept the license terms of Microsoft first: https://visualstudio.microsoft.com/license-terms/")
    # A run that was cut short. The downloads are checked again before they are used.
    for name in ("llvm", "cmake", "ninja", "ms", "ready.json"):
        path = os.path.join(folder, name)
        if os.path.isdir(path):
            shutil.rmtree(path)
        elif os.path.exists(path):
            os.remove(path)
    os.makedirs(folder, exist_ok=True)
    free = shutil.disk_usage(folder).free
    if free < 6 << 30:
        fail(f"The build tools need about 6 GB of free space, and this drive has {free / (1 << 30):.1f} GB.")
    say(0.01, "Getting the compiler...")
    get_pack(folder, options.pack)
    get_microsoft(folder)
    result = describe(folder)
    shutil.rmtree(os.path.join(folder, "downloads"), ignore_errors=True)
    with open(ready + ".new", "w", encoding="utf-8") as file:
        json.dump(result, file, indent=1)
    os.replace(ready + ".new", ready)
    say(1, "The build tools are ready")


if __name__ == "__main__":
    main()
