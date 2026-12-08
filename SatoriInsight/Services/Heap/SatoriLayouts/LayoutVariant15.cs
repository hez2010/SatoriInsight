using System.Runtime;
using System.Runtime.InteropServices;

namespace SatoriInsight.Services.Heap;

// PR #159 embeds the trimmer, the higher-generation queue and the worker gate in the recycler.
internal class LayoutVariant15 : LayoutVariant13
{
    public override int PullRequest => 159;

    protected virtual (int Mode, int Clock) RecyclerOffsets(Architecture arch) =>
        arch == Architecture.Arm64 ? (836, 1224) : (644, 1032);

    public override bool TryMatch(SatoriHeapProbe heap, out GCLatencyMode latencyMode)
    {
        var arch = heap.Architecture;
        var (mode, clock) = RecyclerOffsets(arch);
        latencyMode = default;
        return heap.TryReadRecycler(9216, out var recycler, headerSize: 1616)
            && recycler.HasClocksWithEmbeddedGate(clock)
            && recycler.HasEmbeddedRegionQueue(firstQueueOffset: 96, relocatedToHigherGenOffset: arch == Architecture.Arm64 ? 384 : 320)
            && recycler.TryReadLatencyMode(mode, out latencyMode);
    }
}
