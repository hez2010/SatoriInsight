using System.Runtime;

namespace SatoriInsight.Services.Heap;

// PR #158 (.NET 10: #160) places the ephemeral marking estimate before the clocks.
internal sealed class LayoutVariant14 : LayoutVariant13
{
    public override int PullRequest => 158;

    public override bool TryMatch(SatoriHeapProbe heap, out GCLatencyMode latencyMode)
    {
        latencyMode = default;
        return heap.TryReadRecycler(9216, out var recycler)
            && recycler.HasIndependentTimeStampClock(792)
            && recycler.HasShardedRegionQueues(relocatedToHigherGenOffset: 200)
            && recycler.TryReadLatencyMode(404, out latencyMode);
    }
}
