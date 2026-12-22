using System.Globalization;

var rid = args.Single();
var publish = Path.Combine("artifacts", "publish", rid);
var executable = new FileInfo(Path.Combine(publish, rid.StartsWith("win-") ? "SatoriInsight.exe" : "SatoriInsight"));
var sidecars = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "libSkiaSharp", "libHarfBuzzSharp", "libAvaloniaNative", "av_libGLESv2"
};

foreach (var path in Directory.EnumerateFiles(publish, "*", SearchOption.AllDirectories))
{
    if (sidecars.Contains(Path.GetFileNameWithoutExtension(path)))
    {
        throw new InvalidDataException($"Unexpected native sidecar: {path}");
    }
}

var missing = new HashSet<string> { "sk_bitmap_new", "hb_buffer_create" };
if (rid.StartsWith("osx-"))
{
    missing.Add("CreateAvaloniaNative");
}
else if (rid.StartsWith("win-"))
{
    missing.Add("EGL_GetProcAddress");
}

// Stream the large map, excluding discarded sections from GNU ld and Apple ld.
var map = Path.Combine("SatoriInsight", "obj", "Release", "net11.0", rid, "static-native", "graphics.map");
var symbols = missing.GetAlternateLookup<ReadOnlySpan<char>>();
var discarded = false;
foreach (var line in File.ReadLines(map))
{
    if (line.StartsWith("# Dead Stripped Symbols:"))
    {
        break;
    }

    if (line == "Discarded input sections")
    {
        discarded = true;
    }
    else if (line == "Linker script and memory map")
    {
        discarded = false;
    }

    if (discarded)
    {
        continue;
    }

    foreach (var field in line.AsSpan().SplitAny(" \t"))
    {
        var symbol = line.AsSpan()[field].TrimStart('_');
        if (symbol.SequenceEqual("KeepSkiaCSymbols"))
        {
            throw new InvalidDataException("Skia's unused DLL export keeper was linked.");
        }

        symbols.Remove(symbol);
    }
}

if (missing.Count != 0)
{
    throw new InvalidDataException($"Missing linked symbols: {string.Join(", ", missing)}");
}

var result = string.Create(CultureInfo.InvariantCulture,
    $"{rid}: {executable.Length:N0} bytes ({executable.Length / 1048576d:F2} MiB) - {executable.Name}");
Console.WriteLine(result);
if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
{
    File.AppendAllText(summary, result + Environment.NewLine);
}
