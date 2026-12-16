using InventorDxfExporter.Core;
using System.Globalization;

internal static class BulkPropertyValidation
{
    public static void Run()
    {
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
