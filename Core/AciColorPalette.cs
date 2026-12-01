using System.Drawing;

namespace InventorDxfExporter.Core;

public static class AciColorPalette
{
    public static Color GetPreviewColor(int colorIndex)
    {
        if (colorIndex is < 1 or > 255)
            throw new ArgumentOutOfRangeException(nameof(colorIndex));

        if (colorIndex <= 9)
        {
            return colorIndex switch
            {
                1 => Color.FromArgb(255, 0, 0),
                2 => Color.FromArgb(255, 255, 0),
                3 => Color.FromArgb(0, 255, 0),
                4 => Color.FromArgb(0, 255, 255),
                5 => Color.FromArgb(0, 0, 255),
                6 => Color.FromArgb(255, 0, 255),
                7 => Color.White,
                8 => Color.FromArgb(128, 128, 128),
                _ => Color.FromArgb(192, 192, 192)
            };
        }

        if (colorIndex >= 250)
        {
            var grayLevels = new[] { 51, 80, 105, 130, 190, 255 };
            var gray = grayLevels[colorIndex - 250];
            return Color.FromArgb(gray, gray, gray);
        }

        var offset = colorIndex - 10;
        var hue = (offset / 10) * 15.0;
        var variant = offset % 10;
        var value = new[] { 1.0, 1.0, 0.8, 0.8, 0.6, 0.6, 0.5, 0.5, 0.3, 0.3 }[variant];
        var saturation = variant % 2 == 0 ? 1.0 : 0.5;
        return FromHsv(hue, saturation, value);
    }

    public static Color GetContrastColor(Color color) =>
        (color.R * 299 + color.G * 587 + color.B * 114) / 1000 >= 140
            ? Color.Black
            : Color.White;

    private static Color FromHsv(double hue, double saturation, double value)
    {
        var chroma = value * saturation;
        var x = chroma * (1 - Math.Abs(hue / 60 % 2 - 1));
        var match = value - chroma;
        var (red, green, blue) = hue switch
        {
            < 60 => (chroma, x, 0.0),
            < 120 => (x, chroma, 0.0),
            < 180 => (0.0, chroma, x),
            < 240 => (0.0, x, chroma),
            < 300 => (x, 0.0, chroma),
            _ => (chroma, 0.0, x)
        };
        return Color.FromArgb(
            (int)Math.Round((red + match) * 255),
            (int)Math.Round((green + match) * 255),
            (int)Math.Round((blue + match) * 255));
    }
}
