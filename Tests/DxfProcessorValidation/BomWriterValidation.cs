using ClosedXML.Excel;
using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using InventorDxfExporter.Settings;
using System.Text.Json;

internal static class BomWriterValidation
{
    public static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("BomWriterValidation-");
        try
        {
            var date = new DateTime(2026, 12, 17);
            var settings = new BomExportSettings
            {
                TemplatePath = Path.Combine(folder.FullName, "Mẫu.xlsx"),
                OutputDirectory = folder.FullName,
                ProjectNameCell = "A2",
                StartRow = 5,
                Columns = [new("STT", true, "A"), new("Tên chi tiết", true, "B"), new("Số lượng", true, "g")]
            };
            using (var book = new XLWorkbook())
            {
                book.AddWorksheet("BOM").Cell("D5").Value = "Giữ nguyên";
                book.SaveAs(settings.TemplatePath);
            }
            const string project = "Cụm 5.2";
            var destination = Path.Combine(folder.FullName, BomTemplateWriter.OutputFileName(project, date));
            int prompts = 0;
            BomOutputPlan Prepare(int count) =>
                BomTemplateWriter.PrepareOutput(settings, count, project, date, path =>
                {
                    prompts++;
                    return path == destination;
                });

            Expect<InvalidOperationException>(() => Prepare(0));
            Expect<ArgumentOutOfRangeException>(() => Prepare(1_048_576));
            settings.Columns.Add(new("Hình ảnh", true, "G"));
            Expect<InvalidOperationException>(() => Prepare(1));
            foreach (var column in settings.Columns) column.Enabled = false;
            Expect<InvalidOperationException>(() => Prepare(1));
            foreach (var column in settings.Columns) column.Enabled = column.Field != "Hình ảnh";

            BomTemplateRow[] rows = [new(1, "PN-03", "", "SS400", 4), new(2, "PN-05", "", "SS400", 2)];
            var output = Prepare(rows.Length);
            if (output.IncludesImages || output.IncludesDimensions || prompts != 0)
                throw new Exception("Unexpected optional BOM processing or overwrite prompt.");
            File.WriteAllText(destination, "New file created after confirmation");
            Expect<IOException>(() => BomTemplateWriter.WritePrepared(output, rows, NullOperationMonitor.Instance));
            if (File.ReadAllText(destination) != "New file created after confirmation")
                throw new Exception("A new file must not be replaced without approval.");

            output = Prepare(rows.Length);
            File.WriteAllText(destination, "Modified outside the exporter");
            Expect<IOException>(() => BomTemplateWriter.WritePrepared(output, rows, NullOperationMonitor.Instance));
            output = Prepare(rows.Length);
            Expect<InvalidOperationException>(() => BomTemplateWriter.WritePrepared(output, rows[..1], NullOperationMonitor.Instance));
            foreach (var cancelAt in new[] { 1, rows.Length + 1 })
            {
                using var cancellation = new CancellationTokenSource();
                var monitor = new CancelAt(cancellation, cancelAt);
                Expect<OperationCanceledException>(() => BomTemplateWriter.WritePrepared(output, rows, monitor));
            }
            if (File.ReadAllText(destination) != "Modified outside the exporter" || folder.GetFiles().Length != 2)
                throw new Exception("A failed or cancelled BOM write must preserve the previous output and clean up temporary files.");

            // Changing settings after approval must not change the prepared workbook or its destination.
            settings.StartRow = 33;
            settings.Columns[2].Column = "F";
            settings.ProjectNameCell = "B2";
            var path = BomTemplateWriter.WritePrepared(output, rows, NullOperationMonitor.Instance);
            if (prompts != 2 || path != destination)
                throw new Exception("A prepared output must reuse the original confirmation and filename.");
            using var result = new XLWorkbook(path);
            var sheet = result.Worksheet(1);
            if (sheet.Cell("A2").GetString() != project || sheet.Cell("A5").GetDouble() != 1
                || sheet.Cell("A6").GetDouble() != 2 || sheet.Cell("B5").GetString() != "PN-03"
                || sheet.Cell("G5").GetDouble() != 4 || sheet.Cell("G6").GetDouble() != 2
                || sheet.Cell("D5").GetString() != "Giữ nguyên" || sheet.Pictures.Count != 0)
                throw new Exception("Filtered BOM data, row numbering, title cell or template preservation is incorrect.");

            CheckOrderTemplate(folder.FullName, settings.TemplatePath);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
        Console.WriteLine("BOM writer validation passed.");
    }

    private static void CheckOrderTemplate(string directory, string genericTemplate)
    {
        var template = Path.Combine(directory, "Vật tư.xlsx");
        using (var book = new XLWorkbook())
        {
            var sheet = book.AddWorksheet("BOM");
            sheet.Cell("C2").Value = "Tên đơn hàng:";
            sheet.Range("D2:E2").Merge();
            sheet.Cell("D2").Value = "Đơn cũ";
            sheet.Cell("I2").Value = "Số lượng:";
            sheet.Cell("J2").Value = 1;
            sheet.Cell("Q2").Value = "Công đoạn:";
            sheet.Cell("R2").Value = "Cũ";
            sheet.Cell("Q4").Value = "Hình ảnh";
            for (var row = 5; row <= 84; row++)
            {
                sheet.Row(row).Height = 39;
                sheet.Cell(row, 1).FormulaA1 = $"IF(B{row}=\"\",\"\",SUBTOTAL(103,$B$5:B{row}))";
                sheet.Cell(row, 6).Value = "Cái";
                sheet.Cell(row, 8).FormulaA1 = $"G{row}*$J$2";
                sheet.Cell(row, 16).FormulaA1 = $"IF(H{row}=0,\"\",SUM(I{row}:O{row})/H{row})";
                sheet.Cell(row, 16).Style.NumberFormat.Format = "0%";
            }
            sheet.Row(85).Height = 18;
            sheet.Range("E86:F86").Merge().FirstCell().Value = "Ký duyệt";
            sheet.Range("E87:F87").Merge().FirstCell().Value = "Chữ ký";
            sheet.Row(87).Height = 106.5;
            sheet.PageSetup.PrintAreas.Add("A1:R87");
            book.SaveAs(template);
        }

        var store = new BomExportSettingsStore(Path.Combine(directory, "bom-v2.json"));
        BomExportSettings LoadLegacy(string path)
        {
            BomColumnMapping[] columns = [new("STT", true, "A"), new("Tên chi tiết", true, "B"),
                new("Kích thước", true, "C"), new("Độ dày", true, "D"), new("Vật liệu", true, "E"),
                new("Số lượng", true, "G"), new("Hình ảnh", false, "P")];
            File.WriteAllText(store.FilePath, JsonSerializer.Serialize(new
            {
                SchemaVersion = 2, StartRow = 5, ProjectNameCell = "B2", ExportDateCell = "G2",
                TemplatePath = path, OutputDirectory = directory, Columns = columns
            }));
            return store.Load();
        }
        var generic = LoadLegacy(genericTemplate);
        if (generic is not { OrderNameCell: "", StageCell: "", CabinetCountCell: "" }
            || generic.Columns.Single(c => c.Field == "Hình ảnh").Column != "P")
            throw new Exception("Migrating an unrelated template should not overwrite header cells or move its images.");
        var settings = LoadLegacy(template);
        if (settings is not { SchemaVersion: 3, OrderNameCell: "D2", StageCell: "R2", CabinetCountCell: "J2" }
            || settings.Columns.Single(c => c.Field == "Hình ảnh") is not { Column: "Q", Enabled: false })
            throw new Exception("Expected the order template to use its three header cells and its image column.");

        var header = new BomHeader("Đơn 001", 3, "Chấn");
        BomOutputPlan Plan(int n, string file, BomHeader? value) =>
            BomTemplateWriter.PrepareOutput(settings, n, "Tủ 2.1", new DateTime(2026, 12, 22), null, value, file);
        foreach (var invalid in new[] { "../escape.xlsx", @"sub\file.xlsx", "BOM.xls", "CON.xlsx", ".xlsx" })
            Expect<InvalidOperationException>(() => Plan(1, invalid, header));
        Expect<InvalidOperationException>(() => Plan(1, "bad.xlsx", header with { CabinetCount = 0 }));
        settings.StageCell = "d2";
        Expect<InvalidOperationException>(() => Plan(1, "bad.xlsx", header));
        settings.StageCell = "R5";
        Expect<InvalidOperationException>(() => Plan(1, "bad.xlsx", header));
        settings.StageCell = "R2";

        BomTemplateRow[] rows = Enumerable.Range(1, 83).Select(i => new BomTemplateRow(i, $"PN{i}", "", "ZAM", 2)).ToArray();
        var output = Plan(rows.Length, "BOM_Tủ 2.1_Chấn.xlsx", header);
        settings.OrderNameCell = "L2";
        settings.StageCell = "";
        settings.CabinetCountCell = "M2";
        store.Save(settings);
        if (store.Load() is not { OrderNameCell: "L2", StageCell: "", CabinetCountCell: "M2" })
            throw new Exception("Saving custom addresses should preserve disabled fields too.");
        using (var result = new XLWorkbook(BomTemplateWriter.WritePrepared(output, rows, NullOperationMonitor.Instance)))
        {
            var sheet = result.Worksheet(1);
            if (sheet.Cell("B2").GetString() != "Tủ 2.1" || sheet.Cell("G2").GetString() != "22/12/2026"
                || sheet.Cell("D2").GetString() != header.OrderName || sheet.Cell("R2").GetString() != header.StageName
                || !sheet.Cell("D2").IsMerged() || sheet.Cell("J2").GetDouble() != 3 || sheet.Cell("G87").GetDouble() != 2
                || !sheet.Cell("A5").HasFormula || !sheet.Cell("A87").FormulaA1.Contains("$B$5:B87")
                || sheet.Cell("H87").FormulaA1 != "G87*$J$2" || !sheet.Cell("P87").FormulaA1.Contains("SUM(I87:O87)/H87")
                || sheet.Cell("P87").Style.NumberFormat.Format != "0%" || sheet.Cell("F87").GetString() != "Cái"
                || sheet.Row(87).Height != 39 || sheet.Row(88).Height != 18 || sheet.Row(90).Height != 106.5
                || !sheet.Cell("E89").IsMerged() || sheet.Cell("E90").GetString() != "Chữ ký"
                || sheet.PageSetup.PrintAreas.Single().RangeAddress.LastAddress.RowNumber != 90)
                throw new Exception("Order header, formulas, row format or signature area was lost during expansion.");
        }
        var noCount = Plan(1, "BOM_no_count.xlsx", header with { CabinetCount = null });
        using var partial = new XLWorkbook(BomTemplateWriter.WritePrepared(noCount, rows[..1], NullOperationMonitor.Instance));
        var first = partial.Worksheet(1);
        if (first.Cell("L2").GetString() != header.OrderName || first.Cell("D2").GetString() != "Đơn cũ"
            || first.Cell("R2").GetString() != "Cũ" || !first.Cell("M2").IsEmpty() || first.Cell("J2").GetDouble() != 1)
            throw new Exception("Disabled or missing fields must not change the template.");
    }

    private sealed class CancelAt(CancellationTokenSource source, int completed) : IOperationMonitor
    {
        public CancellationToken CancellationToken => source.Token;
        public void Report(OperationProgress progress)
        {
            if (progress.Completed == completed) source.Cancel();
        }
    }

    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name} from the BOM writer.");
    }
}
