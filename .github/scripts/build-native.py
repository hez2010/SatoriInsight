"""Build the native archives consumed by StaticAvalonia.targets."""

import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys


root = Path(__file__).resolve().parents[2] / "artifacts"
rid = sys.argv[1]
cpu = rid.split("-")[-1]
sources = root / "native-src"
dest = root / "native" / rid


def run(cwd, *args, **kwargs):
    subprocess.run(args, cwd=cwd, check=True, **kwargs)


def checkout(path, repo, revision):
    path.mkdir(parents=True, exist_ok=True)
    if not (path / ".git").exists():
        run(path, "git", "init", "-q")
    if subprocess.run(["git", "cat-file", "-e", revision], cwd=path,
                      stderr=subprocess.DEVNULL).returncode:
        url = repo if repo.startswith("https://") else f"https://github.com/{repo}.git"
        run(path, "git", "fetch", "--depth=1", url, revision)
    run(path, "git", "checkout", "-q", "--detach", revision)


def build_skia():
    # SkiaSharp v3.119.4's externals/skia gitlink, including the HarfBuzzSharp 8.3.1 ABI.
    skia = sources / "skia"
    checkout(skia, "mono/skia", "7dbfc07dd33181f84e0958afb7ee805c6c769f0b")
    args = [
        f'target_cpu="{cpu}"', "is_official_build=true", "is_static_skiasharp=true",
        "skia_enable_tools=false", "skia_use_harfbuzz=false", "skia_use_icu=false",
        "skia_use_dng_sdk=false", "skia_use_piex=false", "skia_use_perfetto=false",
    ]
    # Only fetch the pinned codec and shaping sources, not the entire Chromium toolchain.
    external = skia / "third_party/externals"
    deps = dict(re.findall(r'^  "third_party/externals/([^"]+)"\s*:\s*"([^"]+)"',
                           (skia / "DEPS").read_text(), re.MULTILINE))
    for name, repo in [("harfbuzz", "harfbuzz/harfbuzz"), ("wuffs", "google/wuffs-mirror-release-c")]:
        checkout(external / name, repo, deps[name].split("@")[1])
    if rid.startswith("linux-"):
        gn = "gn"
    else:
        for name in ["expat", "libjpeg-turbo", "libpng", "libwebp", "zlib"]:
            url, revision = deps[name].split("@")
            checkout(external / name, url, revision)
        run(skia, sys.executable, "bin/fetch-gn")
        gn = skia / "bin" / ("gn.exe" if os.name == "nt" else "gn")
        args += ["skia_use_system_expat=false", "skia_use_system_libjpeg_turbo=false",
                 "skia_use_system_libpng=false", "skia_use_system_libwebp=false",
                 "skia_use_system_zlib=false"]

    if rid.startswith("win-"):
        # Do not root the DLL exports in the executable via __declspec(dllexport).
        args += ['extra_cflags=["/MT","/Gy","/Gw","/Os","/EHsc","/DSK_C_API="]',
                 "skia_enable_fontmgr_win_gdi=false"]
    else:
        args += ['cc="clang"', 'cxx="clang++"', 'extra_cflags=["-Os","-ffunction-sections","-fdata-sections"]']
    if rid.startswith("osx-"):
        args += ['min_macos_version="11.0"', "skia_use_metal=true", 'extra_cflags_c=["-DHAVE_ARC4RANDOM_BUF"]']

    out = Path("out") / rid
    run(skia, gn, "gen", out, "--args=" + " ".join(args))
    run(skia, "ninja", "-C", out, "-j", str(os.cpu_count() or 2), "SkiaSharp", "HarfBuzzSharp")
    shutil.copy2(skia / "LICENSE", dest / "Skia.txt")
    shutil.copy2(external / "harfbuzz/COPYING", dest / "HarfBuzz.txt")
    # GN emits separate complete archives for skia, skcms, codecs and the C wrappers.
    if rid.startswith("linux-"):
        libraries = sorted((skia / out).glob("*.a"))
        commands = ["create libAvaloniaGraphics.a", *(f"addlib {lib.name}" for lib in libraries),
                    "save", "end"]
        run(skia / out, "ar", "-M", input="\n".join(commands) + "\n", text=True)
        (skia / out / "libAvaloniaGraphics.a").replace(dest / "libAvaloniaGraphics.a")
    else:
        for archive in (skia / out).glob("*.lib" if os.name == "nt" else "*.a"):
            shutil.copy2(archive, dest)


def build_avalonia_native():
    avalonia = sources / "avalonia"
    checkout(avalonia, "AvaloniaUI/Avalonia", "5d9e6d1b0e87337f74f233bead580db186412357")
    shutil.copy2(avalonia / "licence.md", dest / "Avalonia.txt")
    native = avalonia / "native/Avalonia.Native"
    run(avalonia, "dotnet", "build", native / "Avalonia.Native.macOS.proj", "-c", "Release",
        "-p:BuildAvaloniaNativeXcodeProject=false")
    arch = "x86_64" if cpu == "x64" else cpu
    run(native, "xcodebuild", "-quiet", "-project", "src/OSX/Avalonia.Native.OSX.xcodeproj",
        "-configuration", "Release", f"ARCHS={arch}", "MACH_O_TYPE=staticlib",
        "EXECUTABLE_EXTENSION=a", "PRODUCT_NAME=AvaloniaNative", f"CONFIGURATION_BUILD_DIR={dest}")


def build_angle():
    angle = sources / "angle"
    checkout(angle, "AvaloniaUI/angle", "1c89805903c1482166356d3b950d474973180e61")
    shutil.copy2(angle / "LICENSE", dest / "ANGLE.txt")
    tools = sources / "depot_tools"
    checkout(tools, "https://chromium.googlesource.com/chromium/tools/depot_tools.git",
             "442cbd6d584d2c992ca9bcc19ecbd2235bea772e")
    os.environ["DEPOT_TOOLS_UPDATE"] = "0"
    os.environ["PATH"] = str(tools) + os.pathsep + os.environ["PATH"]
    os.environ["DEPOT_TOOLS_WIN_TOOLCHAIN"] = "0"
    run(angle, sys.executable, "scripts/bootstrap.py")
    run(angle, tools / "gclient.bat", "sync", "--no-history")
    # The upstream static target is thin: collect its transitive object files too.
    build = angle / "BUILD.gn"
    target = 'static_library("satori_angle")'
    if target not in build.read_text():
        with build.open("a") as file:
            file.write(f'\n{target} {{\n  complete_static_lib = true\n  deps = [ ":libGLESv2_static" ]\n}}\n')
    out = Path("out") / cpu
    (angle / out).mkdir(parents=True, exist_ok=True)
    (angle / out / "args.gn").write_text(f"""
target_cpu = "{cpu}"
is_debug = false
is_component_build = false
symbol_level = 0
angle_enable_vulkan = false
angle_enable_gl = false
angle_enable_null = false
angle_enable_d3d9 = false
angle_enable_metal = false
angle_enable_wgpu = false
angle_enable_swiftshader = false
""")
    run(angle, tools / "gn.bat", "gen", out)
    run(angle, tools / "autoninja.bat", "-C", out, "satori_angle")
    shutil.copy2(angle / out / "obj/satori_angle.lib", dest)
    libs = subprocess.check_output([tools / "gn.bat", "desc", out, "//:satori_angle", "libs", "--format=json"],
                                   cwd=angle, text=True)
    (dest / "angle.rsp").write_text("\n".join(json.loads(libs)["//:satori_angle"]["libs"]))


dest.mkdir(parents=True, exist_ok=True)
build_skia()
if rid.startswith("osx-"):
    build_avalonia_native()
elif rid.startswith("win-"):
    build_angle()
