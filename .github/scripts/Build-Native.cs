using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

var rid = args.Single();
var cpu = rid.Split('-')[^1];
var host = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
if (!Regex.IsMatch(rid, @"^(linux(-musl)?|osx|win)-(x64|arm64)$") || !rid.StartsWith(host + "-") ||
    (host != "win" && !cpu.Equals(RuntimeInformation.ProcessArchitecture.ToString(), StringComparison.OrdinalIgnoreCase)))
{
    throw new ArgumentException($"Unsupported target on this host: {rid}");
}

var sources = Path.GetFullPath("artifacts/native-src");
var dest = Directory.CreateDirectory(Path.GetFullPath($"artifacts/native/{rid}")).FullName;
BuildSkia();
if (host == "osx")
{
    BuildAvaloniaNative();
}
else if (host == "win")
{
    BuildAngle();
}

void BuildSkia()
{
    // SkiaSharp 3.119.4's externals/skia gitlink, including the HarfBuzzSharp 8.3.1 ABI.
    var skia = Path.Combine(sources, "skia");
    Checkout(skia, "https://github.com/mono/skia.git", "7dbfc07dd33181f84e0958afb7ee805c6c769f0b");
    var external = Path.Combine(skia, "third_party/externals");
    var deps = File.ReadAllText(Path.Combine(skia, "DEPS"));
    var options = new List<string>
    {
        $"target_cpu=\"{cpu}\"", "is_official_build=true", "is_static_skiasharp=true",
        "skia_enable_tools=false", "skia_use_harfbuzz=false", "skia_use_icu=false",
        "skia_use_dng_sdk=false", "skia_use_piex=false", "skia_use_perfetto=false"
    };

    void FetchDependency(string name, string? mirror = null)
    {
        var match = Regex.Match(deps, $$"""(?m)^  "third_party/externals/{{name}}"\s*:\s*"([^"]+)@([a-f0-9]{40})""");
        if (!match.Success)
        {
            throw new InvalidDataException($"Missing Skia source pin for {name}.");
        }

        Checkout(Path.Combine(external, name), mirror ?? match.Groups[1].Value, match.Groups[2].Value);
    }

    FetchDependency("harfbuzz", "https://github.com/harfbuzz/harfbuzz.git");
    FetchDependency("wuffs", "https://github.com/google/wuffs-mirror-release-c.git");
    var gn = "gn";
    if (host != "linux")
    {
        foreach (var name in new[] { "expat", "libjpeg-turbo", "libpng", "libwebp", "zlib" })
        {
            FetchDependency(name);
            options.Add($"skia_use_system_{name.Replace('-', '_')}=false");
        }

        gn = FetchGn(skia);
    }

    if (host == "win")
    {
        // Disable DLL exports so they do not root unused APIs in the executable.
        options.Add("""extra_cflags=["/MT","/Gy","/Gw","/Os","/EHsc","/DSK_C_API="]""");
        options.Add("skia_enable_fontmgr_win_gdi=false");
    }
    else
    {
        options.AddRange(["cc=\"clang\"", "cxx=\"clang++\"", """extra_cflags=["-Os","-ffunction-sections","-fdata-sections"]"""]);
        if (host == "osx")
        {
            var sdk = Output(skia, "xcrun", "--sdk", "macosx", "--show-sdk-path");
            options.AddRange([$"xcode_sysroot=\"{sdk}\"", "min_macos_version=\"11.0\"",
                "skia_use_metal=true", """extra_cflags_c=["-DHAVE_ARC4RANDOM_BUF"]"""]);
        }
    }

    // Avoid Skia's Python helpers for counting CPUs and deleting old archives.
    var toolchain = Path.Combine(skia, "gn/toolchain/BUILD.gn");
    var original = File.ReadAllText(toolchain);
    var jobs = Environment.ProcessorCount.ToString();
    var output = $"out/{rid}";
    try
    {
        File.WriteAllText(toolchain, original
            .Replace("""exec_script("num_cpus.py", [], "value")""", jobs)
            .Replace("""rm_py = rebase_path("../rm.py")""", "")
            .Replace("""python3 \"$rm_py\" """, "rm -f "));
        Run(skia, gn, "gen", output, "--args=" + string.Join(' ', options));
        Run(skia, "ninja", "-C", output, "-j", jobs, "SkiaSharp", "HarfBuzzSharp");
    }
    finally
    {
        File.WriteAllText(toolchain, original);
    }

    Copy(Path.Combine(skia, "LICENSE"), "Skia.txt");
    Copy(Path.Combine(external, "harfbuzz/COPYING"), "HarfBuzz.txt");
    var directory = Path.Combine(skia, output);
    var archives = Directory.GetFiles(directory, host == "win" ? "*.lib" : "*.a").Order().ToArray();
    if (host == "linux")
    {
        // Merge GN's separate component archives so GNU ld can resolve circular references.
        const string graphics = "libAvaloniaGraphics.a";
        var commands = archives.Select(path => $"addlib {Path.GetFileName(path)}");
        Execute(directory, "ar", ["-M"], input: $"create {graphics}\n{string.Join('\n', commands)}\nsave\nend\n");
        File.Move(Path.Combine(directory, graphics), Path.Combine(dest, graphics), true);
    }
    else
    {
        foreach (var archive in archives)
        {
            Copy(archive, Path.GetFileName(archive));
        }
    }
}

string FetchGn(string skia)
{
    // Use the same CIPD revision as Skia's bin/fetch-gn.
    const string revision = "fe330c0ae1ec29db30b6f830e50771a335e071fb";
    var platform = host == "win" ? "windows-amd64" : cpu == "x64" ? "mac-amd64" : "mac-arm64";
    var name = host == "win" ? "gn.exe" : "gn";
    var path = Path.Combine(skia, "bin", name);
    using var http = new HttpClient();
    using var stream = http.GetStreamAsync($"https://chrome-infra-packages.appspot.com/dl/gn/gn/{platform}/+/git_revision:{revision}").GetAwaiter().GetResult();
    using var archive = new ZipArchive(stream);
    archive.GetEntry(name)!.ExtractToFile(path, true);
    if (!OperatingSystem.IsWindows())
    {
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.UserWrite);
    }

    return path;
}

void BuildAvaloniaNative()
{
    var avalonia = Path.Combine(sources, "avalonia");
    Checkout(avalonia, "https://github.com/AvaloniaUI/Avalonia.git", "5d9e6d1b0e87337f74f233bead580db186412357");
    Copy(Path.Combine(avalonia, "licence.md"), "Avalonia.txt");
    var native = Path.Combine(avalonia, "native/Avalonia.Native");
    Run(native, "dotnet", "build", "Avalonia.Native.macOS.proj", "-c", "Release", "-t:GenerateMicroComItems");
    var arch = cpu == "x64" ? "x86_64" : cpu;
    Run(native, "xcodebuild", "-quiet", "-project", "src/OSX/Avalonia.Native.OSX.xcodeproj",
        "-configuration", "Release", $"ARCHS={arch}", "MACH_O_TYPE=staticlib",
        "EXECUTABLE_EXTENSION=a", "PRODUCT_NAME=AvaloniaNative", $"CONFIGURATION_BUILD_DIR={dest}");
}

void BuildAngle()
{
    var angle = Path.Combine(sources, "angle");
    Checkout(angle, "https://github.com/AvaloniaUI/angle.git", "1c89805903c1482166356d3b950d474973180e61");
    Copy(Path.Combine(angle, "LICENSE"), "ANGLE.txt");
    var tools = Path.Combine(sources, "depot_tools");
    Checkout(tools, "https://chromium.googlesource.com/chromium/tools/depot_tools.git",
        "442cbd6d584d2c992ca9bcc19ecbd2235bea772e");
    Environment.SetEnvironmentVariable("DEPOT_TOOLS_UPDATE", "0");
    Environment.SetEnvironmentVariable("DEPOT_TOOLS_WIN_TOOLCHAIN", "0");
    Environment.SetEnvironmentVariable("PATH", tools + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));
    File.WriteAllText(Path.Combine(angle, ".gclient"),
        "solutions = [{'name': '.', 'url': 'https://chromium.googlesource.com/angle/angle.git', 'managed': False}]\n");
    Run(angle, "cmd.exe", "/d", "/c", "gclient.bat", "sync", "--no-history");

    // The upstream static target is thin: collect its transitive object files too.
    var build = Path.Combine(angle, "BUILD.gn");
    const string target = """
        static_library("satori_angle") {
          complete_static_lib = true
          deps = [ ":libGLESv2_static" ]
        }
        """;
    var output = $"out/{cpu}";
    Directory.CreateDirectory(Path.Combine(angle, output));
    File.WriteAllText(Path.Combine(angle, output, "args.gn"), $"""
        target_cpu = "{cpu}"
        is_debug = false
        is_component_build = false
        symbol_level = 0
        angle_enable_vulkan = false
        angle_enable_gl = false
        angle_enable_gl_desktop_backend = false
        angle_enable_null = false
        angle_enable_d3d9 = false
        angle_enable_metal = false
        angle_enable_wgpu = false
        angle_enable_swiftshader = false
        """);
    var original = File.ReadAllText(build);
    try
    {
        File.AppendAllText(build, $"\n{target}\n");
        Run(angle, "cmd.exe", "/d", "/c", "gn.bat", "gen", output);
        Run(angle, "cmd.exe", "/d", "/c", "autoninja.bat", "-C", output, "satori_angle");
        Copy(Path.Combine(angle, output, "obj/satori_angle.lib"), "satori_angle.lib");
        var libs = Output(angle, "cmd.exe", "/d", "/c", "gn.bat", "desc", output, "//:satori_angle", "libs", "--format=json");
        using var json = JsonDocument.Parse(libs);
        var names = json.RootElement.GetProperty("//:satori_angle").GetProperty("libs").EnumerateArray();
        File.WriteAllLines(Path.Combine(dest, "angle.rsp"), names.Select(name => name.GetString()!));
    }
    finally
    {
        File.WriteAllText(build, original);
    }
}

void Copy(string from, string name) => File.Copy(from, Path.Combine(dest, name), true);

static void Checkout(string path, string url, string revision)
{
    Directory.CreateDirectory(path);
    if (!Path.Exists(Path.Combine(path, ".git")))
    {
        Run(path, "git", "init", "-q");
    }
    else if (Execute(path, "git", ["rev-parse", "--verify", "--quiet", "HEAD"], capture: true, allowMissingRef: true) == revision)
    {
        return;
    }

    Run(path, "git", "fetch", "--depth=1", url, revision);
    Run(path, "git", "checkout", "-q", "--detach", revision);
}

static void Run(string cwd, string file, params string[] arguments) => Execute(cwd, file, arguments);
static string Output(string cwd, string file, params string[] arguments) => Execute(cwd, file, arguments, capture: true);

static string Execute(string cwd, string file, string[] arguments, string? input = null, bool capture = false,
    bool allowMissingRef = false)
{
    var start = new ProcessStartInfo(file)
    {
        WorkingDirectory = cwd,
        RedirectStandardInput = input != null,
        RedirectStandardOutput = capture
    };
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start)!;
    if (input != null)
    {
        process.StandardInput.Write(input);
        process.StandardInput.Close();
    }

    var output = capture ? process.StandardOutput.ReadToEnd().Trim() : "";
    process.WaitForExit();
    if (process.ExitCode != 0 && !(allowMissingRef && process.ExitCode == 1))
    {
        throw new InvalidOperationException($"{file} {string.Join(' ', arguments)} exited with {process.ExitCode} in {cwd}.");
    }

    return output;
}
