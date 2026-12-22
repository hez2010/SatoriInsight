"""Check the final link, not just the absence of shared libraries."""

import os
from pathlib import Path
import re
import sys


rid = sys.argv[1]
root = Path(__file__).resolve().parents[2]
publish = root / "artifacts/publish" / rid
executable = publish / ("SatoriInsight.exe" if rid.startswith("win-") else "SatoriInsight")
for path in publish.rglob("*"):
    if path.stem.lower() in {"libskiasharp", "libharfbuzzsharp", "libavalonianative", "av_libglesv2"}:
        sys.exit(f"Unexpected native sidecar: {path}")

link_map = root / "SatoriInsight/obj/Release/net11.0" / rid / "static-native/graphics.map"
symbols = link_map.read_text(errors="replace")
# Skip discarded sections (GNU ld) and dead-stripped symbols (Apple ld).
symbols = symbols.split("Linker script and memory map")[-1].split("# Dead Stripped Symbols:")[0]
required = ["sk_bitmap_new", "hb_buffer_create"]
if rid.startswith("osx-"):
    required.append("CreateAvaloniaNative")
if rid.startswith("win-"):
    required.append("EGL_GetProcAddress")
for symbol in required:
    if not re.search(rf"\s_?{symbol}\s", symbols):
        sys.exit(f"Missing linked symbol: {symbol}")
if re.search(r"\s_?KeepSkiaCSymbols\s", symbols):
    sys.exit("Skia's unused DLL export keeper was linked")

size = executable.stat().st_size
result = f"{rid}: {size:,} bytes ({size / 1048576:.2f} MiB) - {executable.name}"
print(result)
if "GITHUB_STEP_SUMMARY" in os.environ:
    with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as summary:
        print(result, file=summary)
