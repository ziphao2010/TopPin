using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

var output = Path.GetFullPath(Path.Combine(
    AppContext.BaseDirectory, "..", "..", "..", "..", "..", "TopPin", "Assets", "toppin.ico"));
Directory.CreateDirectory(Path.GetDirectoryName(output)!);

var sizes = new[] { 16, 32 };
var images = new List<(int Size, byte[] Png)>();

foreach (var size in sizes)
{
    using var bmp = new Bitmap(size, size);
    using (var g = Graphics.FromImage(bmp))
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        float pinHead = size * 0.66f;
        float headX = (size - pinHead) / 2f;
        float headY = size * 0.12f;
        var headRect = new RectangleF(headX, headY, pinHead, pinHead * 0.82f);

        using var needle = new Pen(Color.FromArgb(110, 110, 110), Math.Max(1f, size / 9f));
        g.DrawLine(needle, size / 2f, size, size / 2f, headRect.Bottom);

        using var headBrush = new LinearGradientBrush(
            headRect, Color.FromArgb(255, 210, 70), Color.FromArgb(255, 150, 20), 90f);
        g.FillEllipse(headBrush, headRect);

        using var outline = new Pen(Color.FromArgb(200, 120, 10), Math.Max(1f, size / 12f));
        g.DrawEllipse(outline, headRect);
    }

    using var ms = new MemoryStream();
    bmp.Save(ms, ImageFormat.Png);
    images.Add((size, ms.ToArray()));
}

using var ico = new MemoryStream();
using (var writer = new BinaryWriter(ico))
{
    writer.Write((ushort)0);
    writer.Write((ushort)1);
    writer.Write((ushort)images.Count);

    int offset = 6 + 16 * images.Count;
    foreach (var (size, png) in images)
    {
        writer.Write((byte)size);
        writer.Write((byte)size);
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write((uint)png.Length);
        writer.Write(offset);
        offset += png.Length;
    }

    foreach (var (_, png) in images)
        writer.Write(png);
}

File.WriteAllBytes(output, ico.ToArray());
Console.WriteLine($"Icon written: {output}");
