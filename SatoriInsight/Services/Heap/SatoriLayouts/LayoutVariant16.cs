using System.Runtime.InteropServices;

namespace SatoriInsight.Services.Heap;

// PR #163 widens the relocation candidate index and embeds the deferred handle work list.
internal class LayoutVariant16 : LayoutVariant15
{
    public override int PullRequest => 163;

    protected override int CandidateIndexSize => sizeof(ushort);

    protected override (int Mode, int Clock) RecyclerOffsets(Architecture arch) =>
        arch == Architecture.Arm64 ? (1109, 1520) : (853, 1264);
}
