namespace TopPin;

public sealed class WindowInfo
{
    public required IntPtr Hwnd { get; init; }
    public required string Title { get; init; }
    public required uint ProcessId { get; init; }
    public required string ProcessPath { get; init; }
}
