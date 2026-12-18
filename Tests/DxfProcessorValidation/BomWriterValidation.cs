using ClosedXML.Excel;
using InventorDxfExporter.Core;
using InventorDxfExporter.Services;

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
        }
        finally
        {
            folder.Delete(recursive: true);
        }
        Console.WriteLine("BOM writer validation passed.");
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
