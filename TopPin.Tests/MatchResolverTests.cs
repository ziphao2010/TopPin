using Xunit;

namespace TopPin.Tests;

public class MatchResolverTests
{
    private static PinnedWindow Rec(string path, string title) => new(path, title);

    private static Dictionary<PinnedWindow, IntPtr> Mapped(params PinnedWindow[] records)
        => records.ToDictionary(r => r, _ => new IntPtr(1));

    [Fact]
    public void Resolve_ExactTitleMatch_Wins()
    {
        var records = new List<PinnedWindow>
        {
            Rec(@"C:\a.exe", "窗口A"),
            Rec(@"C:\a.exe", "窗口B"),
        };
        var result = MatchResolver.Resolve(records, new Dictionary<PinnedWindow, IntPtr>(), @"C:\a.exe", "窗口B");
        Assert.Equal("窗口B", result!.Title);
    }

    [Fact]
    public void Resolve_NoExactMatch_FallsBackToFirstUnmapped()
    {
        var records = new List<PinnedWindow>
        {
            Rec(@"C:\a.exe", "窗口A"),
            Rec(@"C:\a.exe", "窗口B"),
        };
        var result = MatchResolver.Resolve(records, new Dictionary<PinnedWindow, IntPtr>(), @"C:\a.exe", "窗口C");
        Assert.Equal("窗口A", result!.Title);
    }

    [Fact]
    public void Resolve_ProcessPathMismatch_ReturnsNull()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\a.exe", "窗口A") };
        var result = MatchResolver.Resolve(records, new Dictionary<PinnedWindow, IntPtr>(), @"C:\b.exe", "窗口A");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_AlreadyMappedRecord_Skipped()
    {
        var record = Rec(@"C:\a.exe", "窗口A");
        var result = MatchResolver.Resolve(
            new List<PinnedWindow> { record }, Mapped(record), @"C:\a.exe", "窗口A");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_AllCandidatesMapped_ReturnsNull()
    {
        var r1 = Rec(@"C:\a.exe", "窗口A");
        var r2 = Rec(@"C:\a.exe", "窗口B");
        var result = MatchResolver.Resolve(
            new List<PinnedWindow> { r1, r2 }, Mapped(r1, r2), @"C:\a.exe", "窗口C");
        Assert.Null(result);
    }
}
