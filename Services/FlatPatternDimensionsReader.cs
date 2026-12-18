using Inventor;

namespace InventorDxfExporter.Services;

internal static class FlatPatternDimensionsReader
{
    public static (double LongSideMm, double ShortSideMm) Read(
        PartDocument part,
        SheetMetalComponentDefinition sheetMetal)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(sheetMetal);

        var bounds = sheetMetal.FlatPattern.RangeBox;
        var min = bounds.MinPoint;
        var max = bounds.MaxPoint;
        var mmPerUnit = part.UnitsOfMeasure.ConvertUnits(1.0,
            UnitsTypeEnum.kDatabaseLengthUnits, UnitsTypeEnum.kMillimeterLengthUnits);
        var extents = new[]
        {
            Math.Abs(max.X - min.X) * mmPerUnit,
            Math.Abs(max.Y - min.Y) * mmPerUnit,
            Math.Abs(max.Z - min.Z) * mmPerUnit
        }.OrderByDescending(extent => extent).Take(2).ToArray();

        if (extents.Any(extent => !double.IsFinite(extent) || extent <= 0))
            throw new InvalidDataException("Kích thước Flat Pattern không hợp lệ.");

        return (extents[0], extents[1]);
    }
}
