<h1><img src="docs/images/app-icon.svg" width="40" height="40" align="left" alt=""> Satori Insight</h1>

A desktop profiler for exploring local .NET memory and garbage collection.

- Follow heap usage, allocation rate, CPU time, elapsed time, and resident memory.
- Inspect GC events, generation counts, pause distributions, and tail latency.
- Explore live memory regions and replay a selected point or period.
- Capture heaps, browse types and objects, follow root paths, and compare captures.
- Launch an application with custom arguments and environment variables, or attach to a running process.
- Save recordings and reopen them for offline analysis.

Available measurements depend on the target runtime. Remote processes and ordinary .NET Framework applications are not supported.

## Download

Download the package for your operating system and architecture from the [latest release](https://github.com/hez2010/SatoriInsight/releases/latest).

| Platform | x64 | ARM64 |
| --- | --- | --- |
| Windows | `SatoriInsight-win-x64.zip` | `SatoriInsight-win-arm64.zip` |
| macOS | `SatoriInsight-osx-x64.tar.gz` | `SatoriInsight-osx-arm64.tar.gz` |
| Linux (glibc) | `SatoriInsight-linux-x64.tar.gz` | `SatoriInsight-linux-arm64.tar.gz` |
| Linux (musl / Alpine) | `SatoriInsight-linux-musl-x64.tar.gz` | `SatoriInsight-linux-musl-arm64.tar.gz` |

## Screenshots

![Memory activity with heap metrics, generation sizes, region map, GC pause distribution, and collection timeline](docs/images/memory-activity.png)

<details>
<summary>GC analysis and heap inspection</summary>

**Collection log and GC details**

![GC pause statistics and timeline above the collection log, with latency modes and before-and-after memory details](docs/images/gc-analysis.png)

**Heap inspector**

![Captured regions, types, and objects alongside the selected object's references and root path](docs/images/heap-inspector.png)

**Captured regions and fragmentation**

![Captured heap regions with a selected region's object layout, free space, and objects](docs/images/heap-regions.png)

</details>

## Build and run

Install the .NET SDK specified in `global.json`. Full functionality requires an Avalonia Pro license. You can still build and run the application without a license, but the memory chart and pause histogram show placeholders, and release notes appear as plain text. GC statistics and collection timeline selection remain available.

```powershell
dotnet run --project SatoriInsight/SatoriInsight.csproj -c Release
```

Setting the `AvaloniaUILicenseKey` environment variable or MSBuild property enables the Avalonia Pro Charts and Markdown controls.

To create a self-contained Windows build:

```powershell
dotnet publish SatoriInsight/SatoriInsight.csproj -c Release -r win-x64 --self-contained true -p:PublishTrimmed=true -o artifacts/publish
```

For NativeAOT, also install the Visual Studio C++ desktop build tools and Windows SDK:

```powershell
dotnet publish SatoriInsight/SatoriInsight.csproj -c Release -r win-x64 -p:PublishAot=true -o artifacts/publish-aot
```

### Static Avalonia graphics

Release builds link SkiaSharp and HarfBuzzSharp into the NativeAOT executable, plus ANGLE (D3D11) on Windows or Avalonia.Native on macOS. The linker removes unused sections. This is not a fully static OS binary: system libraries such as Fontconfig and FreeType on Linux are still required. Normal development builds keep the NuGet shared libraries.

Use Python 3, Git, Ninja and the platform toolchain from `.github/workflows/dotnet.yml`. Windows uses an x64 build host for both architectures; build musl targets inside the Alpine SDK container. For example, on Ubuntu 24.04 x64:

```sh
sudo apt-get install clang build-essential zlib1g-dev generate-ninja ninja-build libfontconfig-dev libfreetype-dev libexpat1-dev libpng-dev libjpeg-dev libwebp-dev
python3 .github/scripts/build-native.py linux-x64
dotnet publish SatoriInsight/SatoriInsight.csproj -c Release -r linux-x64 --self-contained true -p:PublishAot=true -p:StaticAvalonia=true -p:DebugType=None -p:DebugSymbols=false -o artifacts/publish/linux-x64
python3 .github/scripts/check-native.py linux-x64
```

Use a fresh publish directory. The check verifies linked entry points and absence of graphics sidecars, then reports the executable size, excluding symbols and documentation. PR builds use the unlicensed controls; tag builds use Avalonia Pro and may differ in size. Update the pinned native revisions in `build-native.py` when upgrading the corresponding managed packages.

## Start profiling

Choose **Attach process** or **Launch process**. Use **Memory activity** for live measurements and **Heap inspector** for captures.

See the [user guide](docs/user-guide.md) for the complete workflow and [troubleshooting](docs/troubleshooting.md) for connection, capture, and recording problems.

## Verify a source build

```powershell
dotnet test --solution SatoriInsight.slnx -c Release
```
