using System.Text.Json;

namespace TopPin;

public sealed record PinnedWindow(string ProcessPath, string Title);

public sealed class PinnedSettings
{
    public List<PinnedWindow> Pinned { get; set; } = new();
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;

    public SettingsStore(string filePath) => _filePath = filePath;

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TopPin", "pinned.json");

    public List<PinnedWindow> Load()
    {
        if (!File.Exists(_filePath)) return new List<PinnedWindow>();

        try
        {
            var json = File.ReadAllText(_filePath);
            var settings = JsonSerializer.Deserialize<PinnedSettings>(json, JsonOptions);
            return settings?.Pinned ?? new List<PinnedWindow>();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            var backup = _filePath + ".bak";
            try
            {
                if (File.Exists(backup)) File.Delete(backup);
                File.Move(_filePath, backup);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return new List<PinnedWindow>();
        }
    }

    public bool Save(IReadOnlyList<PinnedWindow> pinned)
    {
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(new PinnedSettings { Pinned = pinned.ToList() }, JsonOptions);
            File.WriteAllText(_filePath, json);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
