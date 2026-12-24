using System.Drawing.Imaging;

namespace WindowKeeper;

// Draws the WindowKeeper symbol: four corner marks around a window that sits
// in its place. All edges lie on whole pixels, so it stays sharp at 16 px.
// tools/create-icon.ps1 uses the same geometry for icon.ico.
internal static class IconRenderer
{
    internal static readonly Color NeutralGray = Color.FromArgb(128, 128, 128);

    public static Icon CreateTrayIcon(bool lightTaskbar, bool active)
    {
        Color corners = lightTaskbar ? Color.FromArgb(27, 27, 27) : Color.White;
        Color window = lightTaskbar ? Color.FromArgb(0, 103, 192) : Color.FromArgb(76, 194, 255);
        return active
            ? Create(corners, window, SystemInformation.SmallIconSize.Width)
            : Create(NeutralGray, NeutralGray, SystemInformation.SmallIconSize.Width);
    }

    public static Icon Create(Color corners, Color window, params int[] sizes)
    {
        byte[][] images = sizes.Select(size => RenderPng(size, corners, window)).ToArray();
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0);
        writer.Write((ushort)1); // icon
        writer.Write((ushort)images.Length);
        int offset = 6 + 16 * images.Length;
        for (int i = 0; i < images.Length; i++)
        {
            byte dimension = sizes[i] >= 256 ? (byte)0 : (byte)sizes[i];
            writer.Write(dimension);
            writer.Write(dimension);
            writer.Write((ushort)0); // color count, reserved
            writer.Write((ushort)1); // planes
            writer.Write((ushort)32); // bits per pixel
            writer.Write(images[i].Length);
            writer.Write(offset);
            offset += images[i].Length;
        }
        foreach (byte[] image in images)
            writer.Write(image);
        writer.Flush();
        stream.Position = 0;
        return new Icon(stream);
    }

    internal static Bitmap Render(int size, Color corners, Color window)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(bitmap);
        using (var brush = new SolidBrush(corners))
            graphics.FillRectangles(brush, Corners(size));
        using (var brush = new SolidBrush(window))
            graphics.FillRectangle(brush, Window(size));
        return bitmap;
    }

    internal static Rectangle Window(int size)
    {
        int width = Scale(6, size);
        if ((size - width) % 2 != 0)
            width++; // same distance on both sides
        int offset = (size - width) / 2;
        return new Rectangle(offset, offset, width, width);
    }

    internal static Rectangle[] Corners(int size)
    {
        int near = Scale(1, size);
        int arm = Scale(4, size);
        int thickness = Scale(2, size);
        int farArm = size - near - arm;
        int farEdge = size - near - thickness;
        return
        [
            new(near, near, arm, thickness), new(near, near, thickness, arm),
            new(farArm, near, arm, thickness), new(farEdge, near, thickness, arm),
            new(near, farEdge, arm, thickness), new(near, farArm, thickness, arm),
            new(farArm, farEdge, arm, thickness), new(farEdge, farArm, thickness, arm),
        ];
    }

    private static int Scale(int units, int size) =>
        Math.Max(1, (int)Math.Round(units * size / 16.0, MidpointRounding.ToZero));

    private static byte[] RenderPng(int size, Color corners, Color window)
    {
        using Bitmap bitmap = Render(size, corners, window);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
