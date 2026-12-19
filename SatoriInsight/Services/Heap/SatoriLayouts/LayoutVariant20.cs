using System.Runtime.InteropServices;
using SatoriInsight.Models;

namespace SatoriInsight.Services.Heap;

// PR #170 adds heap limit accounting to the recycler and swept occupancy to each region.
internal sealed class LayoutVariant20 : LayoutVariant19
{
    public override int PullRequest => 170;

    internal const int PinnedByMarkOffset = 272;

    protected override (int Mode, int Clock) RecyclerOffsets(Architecture arch) =>
        arch == Architecture.Arm64 ? (1224, 1800) : (968, 1544);

    public override RegionHeaderInfo? Read(SatoriRegionProbe region)
    {
        if (!region.IsSizeWithinRegion(184) || !region.IsSizeWithinRegion(216)) // m_sweptOccupancy, m_usableAtAttach
        {
            return null;
        }

        var metadata = region.Read(
            usedEndOffset: 88,
            committedEndOffset: 96,
            containingQueueOffset: 160,
            occupancyOffset: 168,
            objectCountOffset: 248,
            hasPinnedObjectsOffset: 260);
        return WithMarkPins(region, metadata, PinnedByMarkOffset);
    }
}
