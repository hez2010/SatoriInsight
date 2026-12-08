using System.Runtime.InteropServices;

namespace SatoriInsight.Services.Heap;

// PR #165 places the full GC notification state before the clocks.
internal sealed class LayoutVariant17 : LayoutVariant16
{
    public override int PullRequest => 165;

    protected override (int Mode, int Clock) RecyclerOffsets(Architecture arch) =>
        arch == Architecture.Arm64 ? (1109, 1584) : (853, 1328);
}
