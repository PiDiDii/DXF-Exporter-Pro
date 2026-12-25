using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using InventorDxfExporter.Core;

namespace InventorDxfExporter.Settings;

public sealed class BomExportSettingsStore
{
    private const int CurrentSchemaVersion = 3;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string FilePath { get; }

    public BomExportSettingsStore() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Inventor_DXF_Exporter",
        "BomExportSettings.json"))
    {
    }

    internal BomExportSettingsStore(string filePath)
    {
        FilePath = Path.GetFullPath(filePath);
    }

    public BomExportSettings Load()
    {
        if (!File.Exists(FilePath))
            return new BomExportSettings { SchemaVersion = CurrentSchemaVersion };

        var settings = JsonSerializer.Deserialize<BomExportSettings>(File.ReadAllText(FilePath), JsonOptions)
            ?? throw new InvalidDataException($"Không đọc được cấu hình BOM: {FilePath}");
        MergeDefaultColumns(settings);
        if (settings.SchemaVersion < 1)
        {
            settings.Columns.First(column =>
                column.Field.Equals("Hình ảnh", StringComparison.OrdinalIgnoreCase)).Enabled = true;
        }
        if (settings.SchemaVersion < 3)
        {
            // Old workbooks may already use D2, J2 and R2 for unrelated data.
            if (!IsMainTemplateSettings(settings))
            {
                settings.OrderNameCell = settings.CabinetCountCell = settings.StageCell = string.Empty;
            }
            else
            {
                var image = settings.Columns.First(column => column.Field.Equals("Hình ảnh", StringComparison.OrdinalIgnoreCase));
                if (string.Equals(image.Column, "P", StringComparison.OrdinalIgnoreCase)
                    && !settings.Columns.Any(c => c.Enabled && string.Equals(c.Column, "Q", StringComparison.OrdinalIgnoreCase)))
                    image.Column = "Q";
            }
        }
        settings.SchemaVersion = CurrentSchemaVersion;
        return settings;
    }

    private static bool IsMainTemplateSettings(BomExportSettings settings)
    {
        bool Maps(string field, string column) => settings.Columns.Any(c =>
            string.Equals(c.Field, field, StringComparison.OrdinalIgnoreCase)
            && string.Equals(c.Column, column, StringComparison.OrdinalIgnoreCase));
        if (settings.StartRow != 5 || !Maps("STT", "A") || !Maps("Tên chi tiết", "B")
            || !Maps("Kích thước", "C") || !Maps("Độ dày", "D") || !Maps("Vật liệu", "E")
            || !Maps("Số lượng", "G") || !File.Exists(settings.TemplatePath)) return false;

        // Read only the title rows on migration, without loading a ClosedXML workbook on every startup.
        try
        {
            using var file = File.Open(settings.TemplatePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var document = SpreadsheetDocument.Open(file, false);
            var book = document.WorkbookPart;
            var id = book?.Workbook.Sheets?.Elements<Sheet>().FirstOrDefault()?.Id?.Value;
            if (book is null || id is null || book.GetPartById(id) is not WorksheetPart sheet) return false;
            var rows = sheet.Worksheet.GetFirstChild<SheetData>()?.Elements<Row>().Take(4);
            if (rows is null) return false;
            var labels = rows.SelectMany(row => row.Elements<Cell>())
                .ToDictionary(cell => cell.CellReference?.Value ?? string.Empty);
            bool Matches(string address, string label)
            {
                if (!labels.TryGetValue(address, out var cell)) return false;
                var text = cell.InnerText;
                if (cell.DataType?.Value == CellValues.SharedString && int.TryParse(text, out var index))
                    text = book.SharedStringTablePart?.SharedStringTable.ChildElements[index].InnerText;
                return string.Equals(text?.Trim().TrimEnd(':'), label, StringComparison.OrdinalIgnoreCase);
            }
            return Matches("C2", "Tên đơn hàng") && Matches("I2", "Số lượng")
                && Matches("Q2", "Công đoạn") && Matches("Q4", "Hình ảnh");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
            or OpenXmlPackageException or System.Xml.XmlException or ArgumentException or InvalidOperationException)
        {
            // Keep the original settings usable if the old template is locked or invalid.
            System.Diagnostics.Trace.TraceWarning($"Không thể nhận diện mẫu BOM cũ ({ex.GetType().Name}). Các ô mới đã tắt.");
            return false;
        }
    }

    public void Save(BomExportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        MergeDefaultColumns(settings);
        settings.SchemaVersion = CurrentSchemaVersion;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, JsonOptions));
    }

    private static void MergeDefaultColumns(BomExportSettings settings)
    {
        settings.Columns ??= [];
        settings.Columns.RemoveAll(column =>
            column.Field.Equals("Nhà cung cấp", StringComparison.OrdinalIgnoreCase));
        foreach (var defaultColumn in BomExportSettings.CreateDefaultColumns())
        {
            var existing = settings.Columns.FirstOrDefault(column =>
                column.Field.Equals(defaultColumn.Field, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
                settings.Columns.Add(defaultColumn);
        }
    }
}
