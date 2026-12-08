using System.Globalization;
using System.IO;
using IOPath = System.IO.Path;

namespace InventorDxfExporter.Core;

public static class DxfMergeLayout
{
    public static IReadOnlyList<ExportItem> SortItems(IEnumerable<ExportItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items
            .OrderBy(item => item.Material.Trim(), StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => ParseThickness(item.Thickness))
            .ThenBy(item => item.Quantity)
            .ThenBy(item => item.PartNumber ?? item.DetailName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.DocumentPath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static string CreateLayoutGroupKey(ExportItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var thickness = ParseThickness(item.Thickness);
        var thicknessKey = thickness == double.MaxValue
            ? item.Thickness.Trim().ToUpperInvariant()
            : thickness.ToString("R", CultureInfo.InvariantCulture);
        return item.Material.Trim().ToUpperInvariant() + "\0" + thicknessKey;
    }

    public static string CreateRowLabel(ExportItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var thickness = item.Thickness.Trim();
        if (thickness.StartsWith('T') || thickness.StartsWith('t'))
            thickness = thickness[1..];
        return "DO DAY: " + DxfProcessor.CleanTextForDxf(thickness)
            + "\nVAT LIEU: " + DxfProcessor.CleanTextForDxf(item.Material);
    }

    public static string CreateCenterLabel(ExportItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var partNumber = DxfProcessor.CleanTextForDxf(
            string.IsNullOrWhiteSpace(item.PartNumber) ? item.DetailName : item.PartNumber);
        return partNumber + " - " + item.Quantity.ToString("00", CultureInfo.InvariantCulture);
    }

    public static string CreatePartNumberLabel(ExportItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return DxfProcessor.CleanTextForDxf(
            string.IsNullOrWhiteSpace(item.PartNumber) ? item.DetailName : item.PartNumber);
    }

    public static string CreateMergedOutputName(string? documentFileName, IEnumerable<ExportItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var stem = string.IsNullOrWhiteSpace(documentFileName)
            ? "DXF"
            : IOPath.GetFileNameWithoutExtension(documentFileName);
        foreach (var invalid in IOPath.GetInvalidFileNameChars())
            stem = stem.Replace(invalid, '_');
        stem = stem.Trim();
        if (string.IsNullOrWhiteSpace(stem))
            stem = "DXF";

        var exportItems = items.ToArray();
        var material = GetMergedFileNamePart(exportItems.Select(item => item.Material));
        var thickness = GetMergedFileNamePart(exportItems.Select(item => item.Thickness));
        return string.Join("_", FileNameBuilder.CleanName(stem), material, thickness, "Merged") + ".dxf";
    }

    private static string GetMergedFileNamePart(IEnumerable<string> values)
    {
        var distinctValues = values.Select(value => value?.Trim())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return distinctValues.Length switch
        {
            0 => "Khong_Xac_Dinh",
            1 => FileNameBuilder.CleanName(distinctValues[0]),
            _ => "Mixed"
        };
    }

    private static double ParseThickness(string thickness)
    {
        var value = thickness.StartsWith('T') || thickness.StartsWith('t')
            ? thickness[1..]
            : thickness;
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : double.MaxValue;
    }
}
