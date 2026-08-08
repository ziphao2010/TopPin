using Xunit;

namespace TopPin.Tests;

public class MatchResolverTests
{
    private static PinnedWindow Rec(string path, string title) => new(path, title);

    private static IReadOnlySet<PinnedWindow> InUse(params PinnedWindow[] records)
        => records.ToHashSet();

    [Fact]
    public void Resolve_ExactTitleMatch_Wins()
    {
        var records = new List<PinnedWindow>
        {
            Rec(@"C:\a.exe", "窗口A"),
            Rec(@"C:\a.exe", "窗口B"),
        };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\a.exe", "窗口B");
        Assert.Equal("窗口B", result!.Title);
    }

    [Fact]
    public void Resolve_ProcessPathCaseInsensitive_Matches()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\Windows\a.exe", "窗口A") };
        var result = MatchResolver.Resolve(records, InUse(), @"c:\windows\a.exe", "窗口A");
        Assert.Equal("窗口A", result!.Title);
    }

    [Fact]
    public void Resolve_ProcessPathMismatch_ReturnsNull()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\a.exe", "窗口A") };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\b.exe", "窗口A");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_NoSimilarTitle_ReturnsNull()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\a.exe", "窗口A") };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\a.exe", "完全无关的标题");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_AlreadyInUseRecord_Skipped()
    {
        var record = Rec(@"C:\a.exe", "窗口A");
        var result = MatchResolver.Resolve(new List<PinnedWindow> { record }, InUse(record), @"C:\a.exe", "窗口A");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_AllInUse_ReturnsNull()
    {
        var r1 = Rec(@"C:\a.exe", "窗口A");
        var r2 = Rec(@"C:\a.exe", "窗口B");
        var result = MatchResolver.Resolve(new List<PinnedWindow> { r1, r2 }, InUse(r1, r2), @"C:\a.exe", "窗口C");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_SimilarBySubstring_Matches()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\chrome.exe", "Gmail") };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\chrome.exe", "Gmail - Google Chrome");
        Assert.Equal("Gmail", result!.Title);
    }

    [Fact]
    public void Resolve_SimilarByAppSegment_Matches()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\notepad.exe", "文档 - 记事本") };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\notepad.exe", "文档1 - 记事本");
        Assert.Equal("文档 - 记事本", result!.Title);
    }

    [Fact]
    public void Resolve_NoSeparatorShortTitles_NotSimilar()
    {
        var records = new List<PinnedWindow> { Rec(@"C:\a.exe", "TestWin-A") };
        var result = MatchResolver.Resolve(records, InUse(), @"C:\a.exe", "TestWin-B");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_SimilarButInUse_Skipped()
    {
        var record = Rec(@"C:\chrome.exe", "Gmail");
        var result = MatchResolver.Resolve(new List<PinnedWindow> { record }, InUse(record), @"C:\chrome.exe", "Gmail - Google Chrome");
        Assert.Null(result);
    }

    [Fact]
    public void Resolve_AmbiguousSimilar_ReturnsNull()
    {
        var r1 = Rec(@"C:\a.exe", "文档 - 记事本");
        var r2 = Rec(@"C:\a.exe", "文档2 - 记事本");
        var result = MatchResolver.Resolve(new List<PinnedWindow> { r1, r2 }, InUse(), @"C:\a.exe", "文档1 - 记事本");
        Assert.Null(result);
    }
}
