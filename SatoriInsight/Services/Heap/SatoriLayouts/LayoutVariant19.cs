using System.Runtime;
using System.Runtime.InteropServices;

namespace SatoriInsight.Services.Heap;

// PR #167 stores the configured latency mode independently of the no-GC region state.
internal sealed class LayoutVariant19 : LayoutVariant16
{
    public override int PullRequest => 167;

    public override bool TryMatch(SatoriHeapProbe heap, out GCLatencyMode latencyMode)
    {
        var (clockOffset, modeOffset, stateOffset) = heap.Architecture == Architecture.Arm64
            ? (1704, 1224, 916) : (1448, 968, 660);
        latencyMode = default;
        if (!TryReadEmbeddedRecycler(heap, 9344, clockOffset, out var recycler)
            || !recycler.TryReadInt32(modeOffset, out var mode) || mode is < 0 or > 3
            || !recycler.TryReadInt32(stateOffset, out var state) || state is < 0 or > 4)
        {
            return false;
        }

        // GetGcLatencyMode overrides the configured mode only in NOGC_ACTIVE.
        latencyMode = state == 2 ? GCLatencyMode.NoGCRegion : (GCLatencyMode)mode;
        return true;
    }
}
