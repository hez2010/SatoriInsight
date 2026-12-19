using System.Runtime;
using SatoriInsight.Models;

namespace SatoriInsight.Services.Heap;

internal interface ISatoriLayoutVariant
{
    // The pull request number that introduced this layout variant.
    int PullRequest { get; }

    // Independent heap features, beyond the region header itself.
    bool TryMatch(SatoriHeapProbe heap, out GCLatencyMode latencyMode);

    SatoriPageInfo? ReadPage(SatoriPageProbe page);

    // Returns null when this interpretation is invalid or the metadata changed.
    RegionHeaderInfo? Read(SatoriRegionProbe region);

    long? ReadCandidateOccupancy(IEnumerable<SatoriRegionProbe> regions);
}

internal static class SatoriLayouts
{
    // Latest validated match wins. Keep new variants first; never infer a
    // Satori layout from the CLR version or persist a match across samples.
    internal static readonly ISatoriLayoutVariant[] All =
    [
        new LayoutVariant20(), new LayoutVariant19(), new LayoutVariant18(),
        new LayoutVariant17(), new LayoutVariant16(), new LayoutVariant15(),
        new LayoutVariant14(), new LayoutVariant13(),
        new LayoutVariant12(), new LayoutVariant11(), new LayoutVariant10(),
        new LayoutVariant09(), new LayoutVariant08(), new LayoutVariant07(),
        new LayoutVariant06(), new LayoutVariant05(), new LayoutVariant04(),
        new LayoutVariant03(), new LayoutVariant02(), new LayoutVariant01()
    ];

    internal static int AllMask => (1 << All.Length) - 1;
}
