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
        var (mode, clock) = RecyclerOffsets(heap.Architecture);
        latencyMode = default;
        return TryReadEmbeddedRecycler(heap, 9216, clock, out var recycler)
            && recycler.TryReadLatencyMode(mode, out latencyMode);
    }

    protected static bool TryReadEmbeddedRecycler(SatoriHeapProbe heap, int recyclerOffset, int clockOffset, out SatoriHeapProbe.Recycler recycler)
    {
        // The three clock frequencies are followed by the worker gate's 32-bit state.
        var headerSize = clockOffset + 3 * sizeof(long) + sizeof(uint);
        return heap.TryReadRecycler(recyclerOffset, out recycler, headerSize)
            && recycler.HasClocksWithEmbeddedGate(clockOffset)
            && recycler.HasEmbeddedRegionQueue(firstQueueOffset: 96, relocatedToHigherGenOffset: heap.Architecture == Architecture.Arm64 ? 384 : 320);
    }
}
