using ClosedXML.Excel;
using ClosedXML.Excel.Drawings;
using InventorDxfExporter.Core;
using System.Globalization;
using System.Text.RegularExpressions;
using IOPath = System.IO.Path;

namespace InventorDxfExporter.Services;

// Freeze the path, mappings and overwrite decision before expensive Inventor reads.
internal sealed record BomOutputPlan(
    string TemplatePath,
    string OutputPath,
    (long Length, DateTime ModifiedUtc, DateTime CreatedUtc)? ApprovedFile,
    string ProjectName,
    DateTime ExportDate,
    string ProjectNameCell,
    string ExportDateCell,
    BomHeader? Header,
    string OrderNameCell,
    string CabinetCountCell,
    string StageCell,
    int StartRow,
    int RowCount,
    IReadOnlyList<(string Field, int Column)> Columns)
{
    public bool IncludesImages { get; } = Columns.Any(c => c.Field == "HÌNH ẢNH");
    public bool IncludesDimensions { get; } = Columns.Any(c => c.Field == "KÍCH THƯỚC");
}

public static class BomTemplateWriter
{
    public static string Write(
        BomExportSettings settings,
        IReadOnlyCollection<BomTemplateRow> rows,
        DateTime exportDate)
        => Write(settings, rows, string.Empty, exportDate);

    public static string Write(
        BomExportSettings settings,
        IReadOnlyCollection<BomTemplateRow> rows,
        string projectName,
        DateTime exportDate,
        IOperationMonitor? monitor = null,
        Func<string, bool>? confirmOverwrite = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        monitor ??= NullOperationMonitor.Instance;
        monitor.CancellationToken.ThrowIfCancellationRequested();
        // The original template API also supports writing just the two title cells.
        var output = PrepareOutputCore(settings, rows.Count, projectName, exportDate, confirmOverwrite);
        return WritePrepared(output, rows, monitor);
    }

    internal static BomOutputPlan PrepareOutput(
        BomExportSettings settings, int rowCount, string projectName, DateTime exportDate,
        Func<string, bool>? confirmOverwrite, BomHeader? header = null, string? fileName = null)
    {
        if (rowCount < 1)
            throw new InvalidOperationException("Chọn ít nhất một chi tiết để xuất BOM.");
        return PrepareOutputCore(settings, rowCount, projectName, exportDate, confirmOverwrite, header, fileName);
    }

    private static BomOutputPlan PrepareOutputCore(
        BomExportSettings settings, int rowCount, string projectName, DateTime exportDate,
        Func<string, bool>? confirmOverwrite, BomHeader? header = null, string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var columns = ValidateColumnsAndPaths(settings);
        if (rowCount > 1_048_576 - settings.StartRow + 1)
            throw new ArgumentOutOfRangeException(nameof(rowCount), "Số dòng BOM vượt quá giới hạn worksheet Excel.");
        if (header?.CabinetCount is <= 0)
            throw new InvalidOperationException("Số tủ phải là số nguyên dương.");
        ValidateMetadataCells(settings, rowCount, header);

        var templatePath = IOPath.GetFullPath(settings.TemplatePath);
        var outputDirectory = IOPath.GetFullPath(settings.OutputDirectory);
        fileName ??= OutputFileName(projectName, exportDate);
        if (fileName.Length > 255 || fileName != fileName.Trim()
            || !string.Equals(IOPath.GetExtension(fileName), ".xlsx", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(IOPath.GetFileNameWithoutExtension(fileName).Trim('.'))
            || fileName.IndexOfAny(IOPath.GetInvalidFileNameChars()) >= 0
            || Regex.IsMatch(fileName, @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *\.",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new InvalidOperationException($"Tên tệp BOM không hợp lệ: {fileName}");
        var outputPath = IOPath.Combine(outputDirectory, fileName);
        if (string.Equals(templatePath, outputPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Tên tệp BOM trùng với tệp mẫu. Hãy chọn thư mục lưu khác.");
        if (Directory.Exists(outputPath))
            throw new InvalidOperationException("Tên tệp BOM trùng với tên thư mục đã có.");

        Directory.CreateDirectory(outputDirectory);
        var output = new BomOutputPlan(templatePath, outputPath, FileVersion(outputPath), projectName, exportDate,
            settings.ProjectNameCell?.Trim() ?? "", settings.ExportDateCell?.Trim() ?? "", header,
            settings.OrderNameCell?.Trim() ?? "", settings.CabinetCountCell?.Trim() ?? "",
            settings.StageCell?.Trim() ?? "", settings.StartRow, rowCount, columns);
        if (output.ApprovedFile is not null && confirmOverwrite?.Invoke(outputPath) != true)
            throw new OperationCanceledException("Đã hủy ghi đè tệp BOM.");
        return output;
    }

    private static (long Length, DateTime ModifiedUtc, DateTime CreatedUtc)? FileVersion(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? (file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc) : null;
    }

    internal static string WritePrepared(BomOutputPlan output, IEnumerable<BomTemplateRow> rows, IOperationMonitor monitor)
    {
        monitor.CancellationToken.ThrowIfCancellationRequested();
        var total = output.RowCount + 2;
        monitor.Report(new OperationProgress(0, total, output.TemplatePath, "Đang mở tệp Excel mẫu"));
        monitor.CancellationToken.ThrowIfCancellationRequested();
        using var workbook = new XLWorkbook(output.TemplatePath);
        var worksheet = workbook.Worksheets.FirstOrDefault()
            ?? throw new InvalidDataException("File mẫu không có worksheet.");

        WriteHeader(worksheet, output);
        EnsureDetailRows(worksheet, output, monitor.CancellationToken);

        var completed = 0;
        var imageColumnSized = false;
        foreach (var row in rows)
        {
            monitor.CancellationToken.ThrowIfCancellationRequested();
            if (completed >= output.RowCount)
                throw new InvalidOperationException("Số dòng xuất khác với danh sách BOM đã chọn.");
            int rowNumber = output.StartRow + completed;
            foreach (var (field, column) in output.Columns)
            {
                var cell = worksheet.Cell(rowNumber, column);
                switch (field)
                {
                    case "STT":
                        if (!cell.HasFormula) cell.Value = row.Number;
                        break;
                    case "TÊN CHI TIẾT": cell.Value = row.DetailName; break;
                    case "HÌNH ẢNH":
                        if (row.ImageData is { Length: > 0 } imageData)
                        {
                            if (!imageColumnSized)
                            {
                                var imageColumn = worksheet.Column(column);
                                if (imageColumn.Width < 14) imageColumn.Width = 14;
                                imageColumnSized = true;
                            }
                            var imageRow = worksheet.Row(rowNumber);
                            if (imageRow.Height < 50) imageRow.Height = 50;
                            using var imageStream = new MemoryStream(imageData, writable: false);
                            var picture = worksheet.AddPicture(imageStream, XLPictureFormat.Png);
                            var scale = Math.Min(90d / picture.OriginalWidth, 60d / picture.OriginalHeight);
                            var imageWidth = Math.Max(1, (int)Math.Round(picture.OriginalWidth * scale));
                            var imageHeight = Math.Max(1, (int)Math.Round(picture.OriginalHeight * scale));
                            picture.MoveTo(cell, 3, 3).WithSize(imageWidth, imageHeight);
                        }
                        break;
                    case "KÍCH THƯỚC": cell.Value = row.Dimensions; break;
                    case "VẬT LIỆU": cell.Value = row.Material; break;
                    case "SỐ LƯỢNG": cell.Value = row.Quantity; break;
                    case "TÊN FILE": cell.Value = row.FileName ?? string.Empty; break;
                    case "ĐƯỜNG DẪN FILE": cell.Value = row.DocumentPath ?? string.Empty; break;
                    case "ĐỘ DÀY": cell.Value = row.Thickness ?? string.Empty; break;
                    default: throw new InvalidOperationException($"Trường BOM không được hỗ trợ: {field}");
                }
            }
            monitor.Report(new OperationProgress(++completed, total, row.DetailName,
                output.IncludesImages ? "Đang đọc ảnh và ghi dữ liệu BOM" : "Đang ghi dữ liệu BOM"));
        }

        monitor.CancellationToken.ThrowIfCancellationRequested();
        if (completed != output.RowCount)
            throw new InvalidOperationException("Số dòng xuất khác với danh sách BOM đã chọn.");
        monitor.Report(new OperationProgress(completed, total, output.OutputPath, "Đang ghi tệp Excel"));
        monitor.CancellationToken.ThrowIfCancellationRequested();
        // Save beside the destination so a failed or cancelled write leaves the previous BOM intact.
        var temporaryPath = IOPath.Combine(IOPath.GetDirectoryName(output.OutputPath)!, $"{Guid.NewGuid():N}.xlsx");
        var temporaryFile = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using (temporaryFile)
                workbook.SaveAs(temporaryFile);
            // SaveAs is synchronous. Let the UI dispatch any queued cancellation before publishing the file.
            monitor.Report(new OperationProgress(completed + 1, total, output.OutputPath, "Đang hoàn tất tệp BOM"));
            monitor.CancellationToken.ThrowIfCancellationRequested();
            if (FileVersion(output.OutputPath) != output.ApprovedFile)
                throw new IOException("Tệp BOM đã thay đổi trong khi xuất. Hãy kiểm tra lại trước khi ghi.");
            File.Move(temporaryPath, output.OutputPath, overwrite: output.ApprovedFile is not null);
            return output.OutputPath;
        }
        catch
        {
            File.Delete(temporaryPath);
            throw;
        }
    }

    public static void ValidateCellAddress(string address)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        var match = Regex.Match(address.Trim(), "^([A-Za-z]{1,3})([1-9][0-9]{0,6})$");
        if (!match.Success
            || ColumnNumber(match.Groups[1].Value) > 16_384
            || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var row)
            || row > 1_048_576)
            throw new ArgumentException($"Địa chỉ ô Excel không hợp lệ: {address}", nameof(address));
    }

    public static int ColumnNumber(string column)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(column);
        column = column.Trim();
        if (column.Length > 3)
            throw new ArgumentOutOfRangeException(nameof(column), $"Cột Excel vượt XFD: {column}");
        var result = 0;
        foreach (var character in column.ToUpperInvariant())
        {
            if (character is < 'A' or > 'Z')
                throw new ArgumentException($"Tên cột Excel không hợp lệ: {column}", nameof(column));
            result = checked(result * 26 + character - 'A' + 1);
        }
        if (result > 16384)
            throw new ArgumentOutOfRangeException(nameof(column), $"Cột Excel vượt XFD: {column}");
        return result;
    }

    private static IReadOnlyList<(string Field, int Column)> ValidateColumnsAndPaths(BomExportSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.TemplatePath)
            || !IOPath.GetExtension(settings.TemplatePath).Equals(".xlsx", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(settings.TemplatePath))
            throw new FileNotFoundException("Chọn một file Excel mẫu (.xlsx) tồn tại.", settings.TemplatePath);
        if (string.IsNullOrWhiteSpace(settings.OutputDirectory))
            throw new InvalidOperationException("Chọn thư mục lưu file BOM.");
        if (settings.StartRow < 1 || settings.StartRow > 1_048_576)
            throw new ArgumentOutOfRangeException(nameof(settings.StartRow), "Dòng bắt đầu phải từ 1 đến 1048576.");

        var columns = new List<(string Field, int Column)>();
        foreach (var mapping in settings.Columns.Where(c => c.Enabled))
        {
            var field = mapping.Field.Trim().ToUpperInvariant();
            if (!BomExportSettings.SupportedFields.Contains(field, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Trường BOM chưa được hỗ trợ: {mapping.Field}");
            var index = ColumnNumber(mapping.Column);
            if (columns.Any(c => c.Column == index))
                throw new InvalidOperationException("Mỗi trường BOM phải được gán vào một cột Excel khác nhau.");
            if (columns.Any(c => c.Field == field))
                throw new InvalidOperationException($"Trường BOM được chọn nhiều lần: {mapping.Field}");
            columns.Add((field, index));
        }
        if (columns.Count == 0)
            throw new InvalidOperationException("Chọn ít nhất một cột để xuất BOM.");
        return columns;
    }

    private static void WriteHeader(IXLWorksheet sheet, BomOutputPlan output)
    {
        void Put(string address, XLCellValue value)
        {
            if (address.Length == 0) return;
            var cell = sheet.Cell(address);
            if (cell.IsMerged() && !cell.MergedRange().FirstCell().Address.Equals(cell.Address))
                throw new InvalidOperationException($"Chọn ô đầu tiên của vùng gộp thay cho ô {address}.");
            cell.Value = value;
        }
        Put(output.ProjectNameCell, output.ProjectName);
        Put(output.ExportDateCell, output.ExportDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        if (output.Header is not { } header) return;
        Put(output.OrderNameCell, header.OrderName);
        if (header.CabinetCount is int count) Put(output.CabinetCountCell, count);
        Put(output.StageCell, header.StageName);
    }

    private static void EnsureDetailRows(IXLWorksheet sheet, BomOutputPlan output, CancellationToken token)
    {
        // This template has a subtotal, a per-cabinet multiplier and a progress formula on every detail row.
        bool IsDetail(int row) => sheet.Cell(row, 1).HasFormula && sheet.Cell(row, 8).HasFormula
            && sheet.Cell(row, 16).HasFormula;
        if (output.StartRow != 5 || !IsDetail(5)
            || !sheet.Cell("A5").FormulaA1.Contains("SUBTOTAL", StringComparison.OrdinalIgnoreCase)
            || !sheet.Cell("H5").FormulaA1.Contains("$J$2", StringComparison.OrdinalIgnoreCase)) return;
        if (output.Columns.Any(mapping => mapping.Column is 8 or 16 || mapping.Column == 1 && mapping.Field != "STT"))
            throw new InvalidOperationException("Cột A, H và P chứa công thức của mẫu. Hãy chọn cột khác cho dữ liệu hoặc hình ảnh.");

        var targetEnd = output.StartRow + output.RowCount - 1;
        var detailEnd = output.StartRow;
        while (detailEnd < targetEnd && IsDetail(detailEnd + 1)) detailEnd++;
        if (detailEnd >= targetEnd) return;

        var lastRow = sheet.LastRowUsed(XLCellsUsedOptions.Contents | XLCellsUsedOptions.MergedRanges)?.RowNumber() ?? detailEnd;
        var extra = targetEnd - detailEnd;
        if (lastRow - detailEnd > 3 || lastRow + extra > 1_048_576
            || !sheet.Row(detailEnd + 1).IsEmpty(XLCellsUsedOptions.Contents)
            || sheet.MergedRanges.Any(range => range.LastRow().RowNumber() >= detailEnd && range.RowCount() > 1))
            throw new InvalidOperationException("Không thể mở rộng vùng BOM an toàn. Kiểm tra các dòng công thức và phần ký duyệt trong mẫu.");

        // ClosedXML's InsertRows rewrites all defined names, including invalid names imported by this template.
        // Copy bottom-up to keep the spacer and signature rows, including their merges, intact.
        for (var row = lastRow; row > detailEnd; row--)
        {
            var source = sheet.Row(row);
            source.CopyTo(sheet.Row(row + extra));
            source.Clear();
        }
        var prototype = sheet.Row(detailEnd);
        for (var row = detailEnd + 1; row <= targetEnd; row++)
        {
            token.ThrowIfCancellationRequested();
            var copy = sheet.Row(row);
            prototype.CopyTo(copy);
            foreach (var cell in copy.CellsUsed(XLCellsUsedOptions.Contents).Where(c => !c.HasFormula && c.Address.ColumnNumber != 6).ToArray())
                cell.Clear(XLClearOptions.Contents); // Only carry over the unit in F.
        }

        var printAreas = sheet.PageSetup.PrintAreas;
        var areas = printAreas.Select(area => area.RangeAddress).ToArray();
        printAreas.Clear();
        foreach (var area in areas)
        {
            var first = area.FirstAddress;
            var last = area.LastAddress;
            printAreas.Add(first.RowNumber > detailEnd ? first.RowNumber + extra : first.RowNumber, first.ColumnNumber,
                last.RowNumber >= detailEnd ? last.RowNumber + extra : last.RowNumber, last.ColumnNumber);
        }
    }

    private static void ValidateMetadataCells(BomExportSettings settings, int rowCount, BomHeader? header)
    {
        var cells = new[] { settings.ProjectNameCell, settings.ExportDateCell,
                header is null ? null : settings.OrderNameCell, header is null ? null : settings.StageCell,
                header?.CabinetCount is null ? null : settings.CabinetCountCell }
            .Where(address => !string.IsNullOrWhiteSpace(address))
            .Select(address => address!.Trim())
            .ToArray();
        foreach (var cell in cells)
            ValidateCellAddress(cell);
        if (cells.Distinct(StringComparer.OrdinalIgnoreCase).Count() != cells.Length)
            throw new InvalidOperationException("Mỗi thông tin đầu bảng BOM cần được ghi vào một ô Excel riêng.");

        foreach (var address in cells)
        {
            var match = Regex.Match(address, "^([A-Za-z]{1,3})([1-9][0-9]{0,6})$");
            var row = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            if (row >= settings.StartRow && row < settings.StartRow + rowCount)
                throw new InvalidOperationException($"Ô {address} nằm trong vùng ghi bảng kê. Hãy chọn ô khác.");
        }
    }

    public static string OutputFileName(string projectName, DateTime exportDate)
    {
        var name = string.IsNullOrWhiteSpace(projectName) ? "Khong_Xac_Dinh" : projectName.Trim();
        foreach (var invalid in IOPath.GetInvalidFileNameChars())
            name = name.Replace(invalid, '_');
        var date = exportDate.ToString("dd-MM-yy", CultureInfo.InvariantCulture);
        return $"BOM_{name}_{date}.xlsx";
    }
}
