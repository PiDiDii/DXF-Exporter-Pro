using System.Globalization;

namespace InventorDxfExporter.Core;

internal sealed record BulkDocumentKind(string Label, char Code)
{
    private const string SheetMetalSubtype = "{9C464203-9BAE-11D3-8BAD-0060B0CE6BB4}";

    public static readonly BulkDocumentKind Assembly = new("Cụm lắp ráp", 'A');
    public static readonly BulkDocumentKind Part = new("Chi tiết", 'P');
    public static readonly BulkDocumentKind SheetMetal = new("Tấm kim loại", 'T');

    public static BulkDocumentKind ForPart(string? subtype) =>
        string.Equals(subtype, SheetMetalSubtype, StringComparison.OrdinalIgnoreCase) ? SheetMetal : Part;

    public string FormatPartNumber(string prefix, int sequence, int digits, bool isLibrary) =>
        prefix + (isLibrary ? 'L' : Code) + sequence.ToString("D" + digits, CultureInfo.InvariantCulture);
}
