using System.Runtime.InteropServices;

namespace SatoriInsight.Services.Heap;

// PR #166 adds the concurrent worker polling sequence before the latency flag.
internal sealed class LayoutVariant18 : LayoutVariant16
{
    public override int PullRequest => 166;

    protected override (int Mode, int Clock) RecyclerOffsets(Architecture arch) =>
        arch == Architecture.Arm64 ? (1117, 1592) : (861, 1336);
}
