using System.Globalization;

namespace InventorDxfExporter.Core;

internal sealed record BulkPropertyColumn(string Key, string SetName, string Name, bool ReadOnly = false)
{
    private const string Tracking = "Design Tracking Properties";
    private const string Summary = "Inventor Summary Information";
    private const string DocumentSummary = "Inventor Document Summary Information";
    internal const string CustomSet = "{D5CDD505-2E9C-101B-9397-08002B2CF9AE}";

    public static IReadOnlyList<BulkPropertyColumn> Standard { get; } =
    [
        new("PartNumber", Tracking, "Part Number"),
        new("Description", Tracking, "Description"),
        new("StockNumber", Tracking, "Stock Number"),
        new("Vendor", Tracking, "Vendor"),
        new("RevisionNumber", Summary, "Revision Number"),
        new("Material", Tracking, "Material", ReadOnly: true),
        new("Designer", Tracking, "Designer"),
        new("Project", Tracking, "Project"),
        new("CostCenter", Tracking, "Cost Center"),
        new("Title", Summary, "Title"),
        new("Subject", Summary, "Subject"),
        new("Author", Summary, "Author"),
        new("Comments", Summary, "Comments"),
        new("Keywords", Summary, "Keywords"),
        new("Manager", DocumentSummary, "Manager"),
        new("Company", DocumentSummary, "Company"),
        new("Thickness", "", "Thickness (mm)", ReadOnly: true)
    ];

    public bool IsCustom => SetName == CustomSet;
    public string Header => IsCustom ? $"{Name} (Custom)" : Name;
    public override string ToString() => Header;

    public static BulkPropertyColumn Custom(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new BulkPropertyColumn("Custom:" + name, CustomSet, name);
    }

    // New text columns must preserve identifiers such as 0012. Existing custom
    // properties can have different types in different files for the same column.
    public static object ParseCustomValue(string text, object? original, CultureInfo culture)
    {
        if (original is null or string) return text;
        if (original is bool)
        {
            if (bool.TryParse(text, out var boolean)) return boolean;
            return text.Trim().ToLowerInvariant() switch
            {
                "1" or "có" => true,
                "0" or "không" => false,
                _ => throw new FormatException("Hãy nhập True hoặc False.")
            };
        }
        if (original is DateTime)
        {
            if (DateTime.TryParse(text, culture, DateTimeStyles.None, out var date)) return date;
            throw new FormatException("Ngày không hợp lệ.");
        }
        if (original is decimal) return UiNumberParser.ParseDecimal(text, culture);
        if (original is double or float)
        {
            var parsed = double.TryParse(text, NumberStyles.Float, culture, out var number)
                || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
            if (!parsed || !double.IsFinite(number))
                throw new FormatException("Số không hợp lệ.");
            if (original is float)
                return float.IsFinite((float)number) ? (float)number : throw new OverflowException("Số quá lớn.");
            return number;
        }
        if (original is short or int or long or byte)
            return Convert.ChangeType(text, original.GetType(), culture);
        throw new NotSupportedException($"Không hỗ trợ sửa thuộc tính kiểu {original.GetType().Name}.");
    }
}
