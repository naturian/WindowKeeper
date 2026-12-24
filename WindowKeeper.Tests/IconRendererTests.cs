using System.Drawing;
using WindowKeeper;
using Xunit;

namespace WindowKeeper.Tests;

public sealed class IconRendererTests
{
    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(28)]
    [InlineData(32)]
    [InlineData(40)]
    [InlineData(48)]
    [InlineData(256)]
    public void SymbolIsSharpAndSymmetric(int size)
    {
        using Bitmap bitmap = IconRenderer.Render(size, Color.White, Color.Blue);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Color pixel = bitmap.GetPixel(x, y);
                Assert.True(pixel.A is 0 or 255);
                Assert.Equal(pixel, bitmap.GetPixel(size - 1 - x, y));
                Assert.Equal(pixel, bitmap.GetPixel(x, size - 1 - y));
            }
        }
        Assert.All(IconRenderer.Corners(size),
            corner => Assert.False(corner.IntersectsWith(IconRenderer.Window(size))));
    }

    [Fact]
    public void CreatedIconHasTheRequestedSizes()
    {
        using Icon icon = IconRenderer.Create(Color.White, Color.Blue, 16, 32);
        using var large = new Icon(icon, 32, 32);

        Assert.Equal(new Size(32, 32), large.Size);
    }
}
