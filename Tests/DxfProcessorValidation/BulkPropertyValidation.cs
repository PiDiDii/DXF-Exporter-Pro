using InventorDxfExporter.Core;
using System.Globalization;

internal static class BulkPropertyValidation
{
    public static void Run()
    {
        const string prefix = "DB-X3-CAN-";
        var sheet = BulkDocumentKind.ForPart("{9C464203-9BAE-11D3-8BAD-0060B0CE6BB4}");
        var part = BulkDocumentKind.ForPart("{4D29B490-49B2-11D0-93C3-7E0706000000}");
        Assert(sheet.Label == "Tấm kim loại" && sheet.FormatPartNumber(prefix, 10, 2, false) == "DB-X3-CAN-T10",
            "Sheet metal must use T in the bulk editor.");
        Assert(BulkDocumentKind.ForPart("{9c464203-9bae-11d3-8bad-0060b0ce6bb4}") == sheet,
            "Sheet metal subtype matching must ignore GUID casing.");
        Assert(part.Label == "Chi tiết" && part.FormatPartNumber(prefix, 2, 2, false) == "DB-X3-CAN-P02",
            "Regular parts must use P and respect the suffix width.");
        Assert(BulkDocumentKind.Assembly.FormatPartNumber(prefix, 3, 3, false) == "DB-X3-CAN-A003",
            "Assemblies must use A regardless of depth.");
        Assert(sheet.FormatPartNumber(prefix, 4, 2, true) == "DB-X3-CAN-L04"
            && part.FormatPartNumber(prefix, 5, 2, true) == "DB-X3-CAN-L05",
            "The library marker must take priority over the part subtype.");

        var columns = BulkPropertyColumn.Standard;
        string[] headers =
        [
            "Part Number", "Description", "Stock Number", "Vendor", "Revision Number", "Material",
            "Designer", "Project", "Cost Center", "Title", "Subject", "Author", "Comments",
            "Keywords", "Manager", "Company", "Thickness (mm)"
        ];
        Assert(columns.Select(item => item.Header).SequenceEqual(headers), "Unexpected standard iProperty labels.");
        Assert(columns.Single(item => item.Key == "RevisionNumber").SetName == "Inventor Summary Information",
            "Revision Number must use the Summary set.");
        var custom = BulkPropertyColumn.Custom("Part Number");
        Assert(custom.Header == "Part Number (Custom)" && custom.IsCustom &&
            columns.All(item => item.Key != custom.Key), "A custom column must not mask a built-in iProperty.");
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        object Parse(string text, object? original) => BulkPropertyColumn.ParseCustomValue(text, original, vi);
        Assert(Parse("0012", null) is "0012", "A new column must keep leading zeros.");
        Assert(Parse("0021", "") is "0021", "An existing text property must stay text.");
        Assert(Parse("1,25", 0d) is 1.25d && Parse("1.25", 2d) is 1.25d, "Invalid decimal conversion.");
        Assert(Parse("16/12/2026", DateTime.MinValue) is DateTime date && date == new DateTime(2026, 12, 16),
            "Invalid date conversion.");
        Assert(Parse("Có", false) is true && Parse("False", true) is false, "Invalid Boolean conversion.");
        foreach (var original in new object[] { 1d, DateTime.MinValue, true })
        {
            try { Parse("không hợp lệ", original); }
            catch (FormatException) { continue; }
            throw new InvalidOperationException("Invalid edits must not turn typed properties into text.");
        }
        Console.WriteLine("Bulk iProperty validation passed.");
    }
}
