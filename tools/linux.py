"""Sets up, builds and starts the game on Linux. madden25.sh runs this.

  ./madden25.sh setup <iso>       checks the tools and the ISO, builds the engine and the game
  ./madden25.sh play              starts the game
  ./madden25.sh set <name> <value>  changes a setting: resolution, display, frame_rate or vsync
  ./madden25.sh check             lists the tools, the ISO and the settings. Changes nothing

It does what the .ps1 scripts do on Windows, and it installs nothing. The settings are in launcher.json, which
the F1 menu changes too. All builds stay in this folder.
"""

import datetime
import hashlib
import json
import os
import re
import shutil
import struct
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SDK = os.path.join(ROOT, "sdk")
SDK_TAG = "v0.15.0"
SDK_COMMIT = "0a5135fadf3befbf7782a7417cef68c730c5b443"
SDK_URL = "https://github.com/rexglue/rexglue-sdk"
INSTALL = os.path.join(SDK, "out", "install", "linux-amd64")
TOOL = os.path.join(INSTALL, "bin", "rexglue")
# The second one has the changes that only Linux needs, so that it never makes players on Windows build their engine again.
PATCHES = [os.path.join(ROOT, "patches", name) for name in ("rexglue-v0.15.0.diff", "rexglue-v0.15.0-linux.diff")]
REPORTS = os.path.join(ROOT, "reports")
SETTINGS = os.path.join(ROOT, "launcher.json")
METADATA = os.path.join(ROOT, "metadata")
USER = os.path.join(ROOT, "user")
CONFIG = "RelWithDebInfo"
GAME = os.path.join(ROOT, "out", "build", "linux-amd64", CONFIG, "madden25")
OLDEST_CLANG = 20
# The F1 menu ends the game with this code to start it again, see src/madden25_menu.h.
RESTART = 75

CHOICES = {
    "resolution": ("720p", "1080p", "1440p", "4K"),
    "display": ("borderless", "exclusive", "window"),
    "vsync": ("on", "off"),
}
DEFAULTS = {"resolution": "720p", "display": "borderless", "frame_rate": "60", "vsync": "on"}

PACKAGES = {
    "apt": "sudo apt install git cmake ninja-build clang-20 lld-20 g++-13 autoconf pkg-config libgtk-3-dev "
           "libx11-xcb-dev libxss-dev libwayland-dev libwayland-bin wayland-protocols libxkbcommon-dev libdecor-0-dev "
           "libasound2-dev libpulse-dev libpipewire-0.3-dev",
    "dnf": "sudo dnf install git cmake ninja-build clang lld gcc-c++ autoconf pkgconf gtk3-devel libX11-devel libxcb-devel "
           "libXScrnSaver-devel wayland-devel wayland-protocols-devel libxkbcommon-devel libdecor-devel alsa-lib-devel "
           "pulseaudio-libs-devel pipewire-devel",
    "pacman": "sudo pacman -S --needed git cmake ninja clang lld gcc autoconf pkgconf gtk3 libxss wayland "
              "wayland-protocols libxkbcommon libdecor alsa-lib libpulse pipewire",
}


class Problem(Exception):
    """Something the player has to know. The text is shown without a traceback."""


# The ISO

def check_iso(path):
    """Raises a Problem when the file is not the version of the game that this project fits."""
    if not os.path.isfile(path):
        raise Problem(f"There is no file {path}")
    with open(path, "rb") as file:
        def read(offset, count):
            file.seek(offset)
            data = file.read(count)
            return data if len(data) == count else b""

        # The partition offsets that the engine tries.
        for partition in (0, 64288, 132608, 34078720, 265879552):
            header = read(partition + 65536, 28)
            if header[:20] == b"MICROSOFT*XBOX*MEDIA":
                break
        else:
            raise Problem(f"{path} is not an Xbox 360 disc image.")
        sector, size = struct.unpack_from("<II", header, 20)
        table = read(partition + sector * 2048, size) if 14 <= size <= 1 << 25 else b""
        # The root folder is a binary tree of entries.
        waiting, seen, program = [0], set(), None
        while waiting:
            at = waiting.pop()
            if at in seen or at + 14 > len(table):
                continue
            seen.add(at)
            left, right, start, length = struct.unpack_from("<HHII", table, at)
            if table[at + 14:at + 14 + table[at + 13]].lower() == b"default.xex":
                program = partition + start * 2048, length
                break
            waiting += [child * 4 for child in (left, right) if child]
        wrong = Problem(f"{path} is another game. It has to be Madden NFL 25 for Xbox 360 (USA, Europe).")
        if not program:
            raise wrong
        start, length = program
        head = read(start, 24)
        if head[:4] == b"XEX2":
            count = min(struct.unpack_from(">I", head, 20)[0], 512)
            entries = read(start + 24, count * 8)
            for key, offset in struct.iter_unpack(">II", entries):
                if key == 0x00040006:  # Execution info
                    info = read(start + offset, 16)
                    if info and struct.unpack_from(">I", info, 12)[0] != 0x454109C1:
                        raise wrong
        if length != 38100992:
            raise Problem(f"{path} is another version of Madden NFL 25. It has to be the one for the USA and Europe.")


def load_settings():
    try:
        with open(SETTINGS, encoding="utf-8-sig") as file:
            saved = json.load(file)
    except (OSError, ValueError):
        saved = None
    return saved if isinstance(saved, dict) else {}


def save_settings(saved):
    with open(SETTINGS + ".new", "w", encoding="utf-8") as file:
        json.dump(saved, file)
    os.replace(SETTINGS + ".new", SETTINGS)


def is_valid(name, value):
    if name == "frame_rate":
        return re.fullmatch(r"[1-9][0-9]{1,2}", value) is not None and 30 <= int(value) <= 240
    return value in CHOICES[name]


def choice(saved, name):
    value = str(saved.get(name, ""))
    return value if is_valid(name, value) else DEFAULTS[name]


def find_iso(saved):
    # RecompLauncher passes the player's copy like this.
    chosen = os.environ.get("MADDEN25_ISO") or saved.get("iso")
    if chosen:
        if not os.path.isfile(chosen):
            raise Problem(f"The ISO is gone: {chosen}\nRun ./madden25.sh setup <iso> with its new place.")
        return chosen
    found = [name for name in os.listdir(ROOT) if name.lower().endswith(".iso")]
    if len(found) != 1:
        raise Problem("Say where your ISO is: ./madden25.sh setup <iso>")
    return os.path.join(ROOT, found[0])


# The build

def find_clang():
    """The oldest that fits comes first, because the engine is tested with that one."""
    for suffix in [f"-{version}" for version in range(OLDEST_CLANG, 30)] + [""]:
        c, cxx = shutil.which("clang" + suffix), shutil.which("clang++" + suffix)
        if not c or not cxx:
            continue
        said = subprocess.run([c, "--version"], capture_output=True, text=True).stdout
        version = re.search(r"version (\d+)", said)
        if version and int(version.group(1)) >= OLDEST_CLANG:
            return c, cxx
    return None


def missing_tools():
    missing = [name for name in ("git", "cmake", "ninja", "autoconf") if not shutil.which(name)]
    if not find_clang():
        missing.append(f"clang {OLDEST_CLANG} or newer")
    return missing


def require_tools():
    missing = missing_tools()
    if not missing:
        return
    text = f"These are missing: {', '.join(missing)}."
    for manager, command in PACKAGES.items():
        if shutil.which(manager):
            text += f"\nThis should install what the build needs:\n\n  {command}\n"
            break
    raise Problem(text)


def run(name, arguments, folder=ROOT, environment=None):
    os.makedirs(REPORTS, exist_ok=True)
    log = os.path.join(REPORTS, name + ".log")
    print(f"[{name}] running, log: {log}", flush=True)
    with open(log, "wb") as file:
        code = subprocess.run(arguments, cwd=folder, env=environment, stdout=file, stderr=subprocess.STDOUT).returncode
    if code:
        with open(log, encoding="utf-8", errors="replace") as file:
            print("".join(file.readlines()[-25:]))
        raise Problem(f"{name} failed. The full log is in {log}")


def sha256_of(path):
    with open(path, "rb") as file:
        return hashlib.file_digest(file, "sha256").hexdigest()


def patches_hash():
    return "-".join(sha256_of(path) for path in PATCHES)


def read_line(path):
    try:
        with open(path, encoding="utf-8") as file:
            return file.readline().strip()
    except OSError:
        return ""


def write_text(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as file:
        file.write(text)


def build_engine(clang):
    git = ["git", "-C", SDK, "-c", "core.autocrlf=false"]
    if not os.path.isdir(os.path.join(SDK, ".git")):
        run("sdk-clone", ["git", "-c", "core.autocrlf=false", "clone", "--branch", SDK_TAG, "--recurse-submodules", SDK_URL, SDK])
    head = subprocess.run([*git, "rev-parse", "HEAD"], capture_output=True, text=True).stdout.strip()
    if head != SDK_COMMIT:
        raise Problem(f"The engine in {SDK} is at {head or 'no version'}, expected {SDK_COMMIT} ({SDK_TAG}).\n"
                      "A download that was cut short leaves it like this. Delete that folder and try again.")
    # Copies of the applied changes are kept, so that newer ones can first take back exactly the old ones.
    applied = [os.path.join(SDK, ".git", name) for name in ("madden25-applied.diff", "madden25-applied-linux.diff")]
    installed = os.path.join(SDK, ".git", "madden25-installed-linux.txt")
    if any(not os.path.exists(old) or sha256_of(old) != sha256_of(new) for old, new in zip(applied, PATCHES)):
        for old in reversed(applied):
            if os.path.exists(old):
                run("sdk-unpatch", [*git, "apply", "--whitespace=nowarn", "--reverse", old])
                os.remove(old)
        for old, new in zip(applied, PATCHES):
            run("sdk-patch", [*git, "apply", "--whitespace=nowarn", new])
            shutil.copyfile(new, old)
    made_from = f"{patches_hash()} {SDK_COMMIT} {clang[0]} {ROOT}"
    if read_line(installed) == made_from and os.path.exists(TOOL):
        print("The engine is up to date.")
        return
    if os.path.exists(installed):
        os.remove(installed)
    run("sdk-configure", ["cmake", "--preset", "linux-amd64", "--fresh", "-DREXGLUE_BUILD_TESTS=OFF", f"-DCMAKE_C_COMPILER={clang[0]}",
                          f"-DCMAKE_CXX_COMPILER={clang[1]}", *gcc_option()], SDK)
    # The game uses RelWithDebInfo, and the engine's own tool only comes in Release.
    for config in ("Release", CONFIG):
        run(f"sdk-build-{config}", ["cmake", "--build", "out/build/linux-amd64", "--config", config, "--target", "install"], SDK)
    write_text(installed, made_from)


def gcc_option():
    """The engine's own builds use the C++ library of GCC 13. Without it Clang takes the newest one."""
    folder = "/usr/lib/gcc/x86_64-linux-gnu/13"
    return [f"-DREXGLUE_GCC_INSTALL_DIR={folder}"] if os.path.isdir(os.path.join(folder, "../../../../include/c++/13")) else []


def build_game(iso, clang):
    with open(os.path.join(ROOT, "madden25_manifest.in"), encoding="utf-8") as file:
        text = file.read().replace("@ISO@", iso.replace("\\", "\\\\").replace('"', '\\"'))
    manifest = os.path.join(ROOT, "madden25_manifest.toml")
    # Written only when it changes, because the game is decoded again for a changed manifest.
    try:
        with open(manifest, encoding="utf-8") as file:
            same = file.read() == text
    except OSError:
        same = False
    if not same:
        write_text(manifest, text)
    environment = {**os.environ, "CMAKE_PREFIX_PATH": INSTALL}
    decoded = os.path.join(ROOT, "out", "decoded-from-linux.txt")
    status = os.stat(iso)
    made_from = f"{patches_hash()} {sha256_of(manifest)} {status.st_size} {status.st_mtime_ns}"
    if read_line(decoded) != made_from or not os.path.exists(os.path.join(ROOT, "generated", "default", "sources.cmake")):
        print("Reading the game's code...")
        run("game-codegen", [TOOL, "codegen", manifest, "--log-level", "info", "--ignore-stamp"])
        write_text(decoded, made_from)
    run("game-configure", ["cmake", "--preset", "linux-amd64", f"-DCMAKE_C_COMPILER={clang[0]}", f"-DCMAKE_CXX_COMPILER={clang[1]}",
                           f"-DCMAKE_CONFIGURATION_TYPES={CONFIG}", f"-DCMAKE_DEFAULT_BUILD_TYPE={CONFIG}",
                           "-DCMAKE_CROSS_CONFIGS=", "-DCMAKE_DEFAULT_CONFIGS="], ROOT, environment)
    print("Building the game. The first time takes long.")
    run("game-build", ["cmake", "--build", "out/build/linux-amd64", "--config", CONFIG], ROOT, environment)


def make_achievements():
    """The engine ignores an achievement that is not in this list. The game removes the ones that cannot be earned."""
    if os.path.exists(os.path.join(METADATA, "achievements.toml")):
        return
    try:
        run("achievements", [TOOL, "init", "achievements"])
    except Problem as problem:
        print(f"No achievements this time: {problem}")  # The game runs without them.


def setup(arguments):
    saved = load_settings()
    if len(arguments) > 1:
        raise Problem("Put the path of the ISO in quotes: ./madden25.sh setup \"<iso>\"")
    iso = os.path.abspath(os.path.expanduser(arguments[0])) if arguments else find_iso(saved)
    check_iso(iso)
    if saved.get("iso") != iso:
        save_settings({**saved, "iso": iso})
    require_tools()
    clang = find_clang()
    build_engine(clang)
    build_game(iso, clang)
    make_achievements()
    print("Done. Start the game with ./madden25.sh play")


# The game

def game_settings(saved):
    """The same as Settings.ToGameSettings in launcher/Core.cs."""
    resolution, display = choice(saved, "resolution"), choice(saved, "display")
    rate = int(choice(saved, "frame_rate"))
    scale = {"720p": 1, "1080p": 1, "1440p": 2, "4K": 3}[resolution]
    result = {
        "gpu.resolution_scale_x": scale,
        "gpu.resolution_scale_y": scale,
        # 1.5 times 720p. The Vulkan part of the engine draws at 2 times for this.
        "gpu.resolution_scale_three_halves": "true" if resolution == "1080p" else "false",
        "ui.fullscreen": "false" if display == "window" else "true",
        "ui.fullscreen_exclusive": "true" if display == "exclusive" else "false",
        "fps.rate": rate,
        # 0 stands for the 60 steps of the game itself.
        "fps.steps": rate if rate > 60 else 0,
        # The most that is a multiple of the frame rate, so that a late picture waits only shortly.
        "gpu.vblank_rate": 1000 // rate * rate,
        "gpu.host_vsync": "false" if choice(saved, "vsync") == "off" else "true",
        # What tools/4-boot.ps1 sets, which says why.
        "gpu.xenos.readback_resolve": "auto",
        "gpu.xenos.async_shader_compilation": "false",
        "gpu.xenos.readback_resolve_half_pixel_offset": "true",
        "gpu.xenos.clear_memory_page_state_frames": 60,
    }
    if display == "window":
        result["ui.window_width"], result["ui.window_height"] = (1280, 720) if resolution == "720p" else (1920, 1080)
    return result


def start_game(saved, iso, extra):
    folder = os.path.join(REPORTS, "run-" + datetime.datetime.now().strftime("%Y%m%d-%H%M%S"))
    os.makedirs(folder, exist_ok=True)
    os.makedirs(USER, exist_ok=True)
    # Frame times take about 70 MB an hour, so only the last 10 runs keep theirs.
    for old in sorted((name for name in os.listdir(REPORTS) if name.startswith("run-")), reverse=True)[10:]:
        frames = os.path.join(REPORTS, old, "frames.csv")
        if os.path.exists(frames):
            os.remove(frames)
    values = {
        "title.game_root": iso,
        "app.log_root": folder,
        "app.user_root": USER,
        "app.config_file": os.path.join(USER, "settings.toml"),
        "status.dump": os.path.join(folder, "status"),
        "freeze.report": os.path.join(folder, "freeze.txt"),
        "perf.counters_csv": os.path.join(folder, "frames.csv"),
        "madden25.launcher_file": SETTINGS,
        **game_settings(saved),
    }
    if os.path.exists(os.path.join(METADATA, "achievements.toml")):
        values["title.metadata_root"] = METADATA
    textures = os.path.join(ROOT, "mods", "textures")
    if os.path.isdir(textures):
        values["textures.folder"] = textures
    for pair in extra:
        name, separator, value = pair.partition("=")
        if not separator or not re.fullmatch(r"[a-z0-9_.]+", name):
            raise Problem(f"Not a setting: {pair}\nWrite it like gpu.host_vsync=false")
        values[name] = value
    arguments = [f"--{name}={value}" for name, value in values.items()]
    write_text(os.path.join(folder, "arguments.txt"), "\n".join(arguments) + "\n")
    code = subprocess.run([GAME, *arguments], cwd=ROOT).returncode
    write_text(os.path.join(folder, "exit.txt"), f"Exit code {code}\n")
    print(f"The game ended with code {code}. Logs: {folder}")
    return code


def play(arguments):
    if not os.path.exists(GAME):
        raise Problem("The game is not built yet. Run ./madden25.sh setup <iso> first.")
    # The menu writes its choices to this file only when it is there.
    if not os.path.exists(SETTINGS):
        save_settings({})
    while True:
        saved = load_settings()
        code = start_game(saved, find_iso(saved), arguments)
        if code != RESTART:
            return code if code >= 0 else 128 - code


def change(arguments):
    names = [*CHOICES, "frame_rate"]
    if len(arguments) != 2 or arguments[0] not in names:
        raise Problem(f"Write it like ./madden25.sh set resolution 1440p. The settings are {', '.join(names)}.")
    name, value = arguments
    if not is_valid(name, value):
        raise Problem(f"{name} can be {'a number from 30 to 240' if name == 'frame_rate' else ', '.join(CHOICES[name])}.")
    saved = load_settings()
    saved.pop("automatic", None)  # The Windows launcher would pick the settings itself.
    save_settings({**saved, name: value})
    print(f"{name} is {value} from the next start on.")


def check(arguments):
    saved = load_settings()
    missing = missing_tools()
    print("Tools: " + (f"missing {', '.join(missing)}" if missing else "all there"))
    try:
        iso = find_iso(saved)
        check_iso(iso)
        print(f"ISO: right, {iso}")
    except Problem as problem:
        print(f"ISO: {problem}")
    print(f"Engine: {'built' if os.path.exists(TOOL) else 'not built yet'}")
    print(f"Game: {'built' if os.path.exists(GAME) else 'not built yet'}")
    for name in (*CHOICES, "frame_rate"):
        print(f"{name}: {choice(saved, name)}")


def main():
    commands = {"setup": setup, "play": play, "set": change, "check": check}
    if len(sys.argv) < 2 or sys.argv[1] not in commands:
        print(__doc__.strip())
        return 0 if len(sys.argv) < 2 else 2
    try:
        return commands[sys.argv[1]](sys.argv[2:]) or 0
    except Problem as problem:
        print(problem, file=sys.stderr)
        return 1
    except KeyboardInterrupt:
        return 130


if __name__ == "__main__":
    sys.exit(main())
