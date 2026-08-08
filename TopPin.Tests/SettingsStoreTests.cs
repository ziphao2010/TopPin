using Xunit;

namespace TopPin.Tests;

public class SettingsStoreTests : IDisposable
{
    private readonly string _dir;

    public SettingsStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "toppin-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private SettingsStore NewStore(string name = "pinned.json")
        => new(Path.Combine(_dir, name));

    [Fact]
    public void Load_MissingFile_ReturnsEmpty()
    {
        var store = NewStore();
        var result = store.Load();
        Assert.Empty(result);
    }

    [Fact]
    public void SaveThenLoad_Roundtrips()
    {
        var store = NewStore();
        store.Save(new List<PinnedWindow>
        {
            new(@"C:\app\notepad.exe", "文档 - 记事本")
        });
        var loaded = store.Load();
        Assert.Single(loaded);
        Assert.Equal(@"C:\app\notepad.exe", loaded[0].ProcessPath);
        Assert.Equal("文档 - 记事本", loaded[0].Title);
    }

    [Fact]
    public void Load_CorruptFile_BacksUpAndReturnsEmpty()
    {
        var path = Path.Combine(_dir, "pinned.json");
        File.WriteAllText(path, "{not valid json!!!");
        var store = new SettingsStore(path);
        var result = store.Load();
        Assert.Empty(result);
        Assert.True(File.Exists(path + ".bak"));
    }

    [Fact]
    public void Save_WritesCamelCaseJson()
    {
        var store = NewStore();
        store.Save(new List<PinnedWindow> { new(@"C:\app\a.exe", "窗口A") });
        var json = File.ReadAllText(Path.Combine(_dir, "pinned.json"));
        Assert.Contains("\"pinned\"", json);
        Assert.Contains("\"processPath\"", json);
        Assert.Contains("\"title\"", json);
    }

    [Fact]
    public void Load_CaseInsensitive_ReadsCamelCaseFile()
    {
        var path = Path.Combine(_dir, "pinned.json");
        File.WriteAllText(path, """{"pinned":[{"processPath":"C:\\app\\a.exe","title":"窗口A"}]}""");
        var store = new SettingsStore(path);
        var loaded = store.Load();
        Assert.Single(loaded);
        Assert.Equal(@"C:\app\a.exe", loaded[0].ProcessPath);
        Assert.Equal("窗口A", loaded[0].Title);
    }

    [Fact]
    public void Save_ReadOnlyFile_ReturnsFalse()
    {
        var path = Path.Combine(_dir, "pinned.json");
        File.WriteAllText(path, "{}");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            var store = new SettingsStore(path);
            var result = store.Save(new List<PinnedWindow> { new(@"C:\app\a.exe", "窗口A") });
            Assert.False(result);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }
}
