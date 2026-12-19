using System.Runtime;
using SatoriInsight.Models;

namespace SatoriInsight.Services.Heap;

// PR #156 (.NET 10: #157): twelve relocation-target queues and separate allocation and marking pin flags.
internal class LayoutVariant13 : LayoutVariant12
{
    public override int PullRequest => 156;

    protected virtual int CandidateIndexSize => sizeof(byte);

    public override bool TryMatch(SatoriHeapProbe heap, out GCLatencyMode latencyMode)
    {
        latencyMode = default;
        return heap.TryReadRecycler(9216, out var recycler)
            && recycler.HasShardedRegionQueues(relocatedToHigherGenOffset: 200)
            && recycler.HasIndependentTimeStampClock(osTicksPerMillisecondOffset: 784)
            && recycler.TryReadLatencyMode(offset: 404, out latencyMode);
    }

    public override RegionHeaderInfo? Read(SatoriRegionProbe region) =>
        WithMarkPins(region, base.Read(region), pinnedByMarkOffset: 264);

    protected static RegionHeaderInfo? WithMarkPins(SatoriRegionProbe region, RegionHeaderInfo? metadata, int pinnedByMarkOffset)
    {
        // m_wasPinnedByMark is historical. Only the allocation flag and current mark describe present pins.
        if (metadata is null || !region.TryReadFlag(pinnedByMarkOffset, out var pinnedByMark))
        {
            return null;
        }

        return pinnedByMark && !metadata.HasPinnedObjects ? metadata with { HasPinnedObjects = true } : metadata;
    }

    public override long? ReadCandidateOccupancy(IEnumerable<SatoriRegionProbe> regions)
    {
        long bytes = 0;
        foreach (var region in regions)
        {
            if (region.ReadTaggedOccupancy(tagOffset: 20, tagSize: CandidateIndexSize, occupancyOffset: 168) is not { } occupancy)
            {
                return null;
            }

            bytes += occupancy;
        }

        return bytes;
    }
}
