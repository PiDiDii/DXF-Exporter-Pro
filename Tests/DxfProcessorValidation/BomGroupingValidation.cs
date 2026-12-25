using ClosedXML.Excel;
using InventorDxfExporter.Core;
using InventorDxfExporter.Services;

internal static class BomGroupingValidation
{
    public static void Run()
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        Check(BomGrouping.TryCabinetCount(" 005 ", out var count) && count == 5,
            "Stock Number should accept leading zeros.");
        foreach (var bad in new[] { "", "0", "-1", "1.5", "2,5", "10 tủ", "T-03", "999999999999" })
            Check(!BomGrouping.TryCabinetCount(bad, out _), $"Invalid cabinet count accepted: {bad}");

        var cut = new BomStage("CD01", "Cắt");
        var bend = new BomStage("CD02", "Chấn");
        var weld = new BomStage("CD03", "Hàn");
        ExportItem[] parts =
        [
            new(@"C:\A\Tam.ipt", "Nắp", "SS400", "T1.5", 3),
            new(@"C:\B\Tam.ipt", "Nắp", " ss400 ", "1,50 mm", 1),
            new(@"C:\C.ipt", "Vách", "SS400", "T2", 2),
            new(@"C:\D.ipt", "Đế", "SUS304", "T2", 4),
            new(@"C:\E.ipt", "Gờ", "SUS304", "T2", 1)
        ];
        var stages = BomStages.Parse("", @"C:\Tủ.iam");
        stages.SetCatalog([cut, bend, weld]);
        stages.SetFor(parts[0].DocumentPath, [bend, cut, cut]);
        foreach (var part in parts[1..4]) stages.SetFor(part.DocumentPath, [cut]);
        stages = BomStages.Parse(stages.Serialize(), @"C:\Tủ.iam");

        var selection = new BomSelection();
        selection.SetStages(stages);
        selection.SetItems(parts);
        IReadOnlyList<BomGroup> Group(bool split = true, bool material = false, bool thickness = false) =>
            BomGrouping.Build(selection.SelectedItems, stages, selection.FilteredStages, selection.HasStageFilter,
                split, material, thickness);

        var total = Group(false).Single();
        Check(total.Items.Count == 5 && total.Quantity == 11 && total.StageName == "Tổng hợp",
            "The overall BOM must not duplicate parts shared across stages.");
        var files = Group();
        Check(files.Count == 3 && files[0].StageName == "Cắt" && files[0].Quantity == 10 &&
              files[1].StageName == "Chấn" && files[1].Quantity == 3 &&
              files[2].Unassigned && files[2].Quantity == 1, "Stage order, membership or quantities lost.");
        Check(Group(material: true).Count == 4 && Group(thickness: true).Count == 4,
            "Independent material and thickness switches should split only nonempty groups.");
        var detail = Group(material: true, thickness: true);
        Check(detail.Count == 5 && detail[0].Items.SequenceEqual(parts[..2]) &&
              detail[0].Suffix == "CD01_Cắt_SS400_1,5mm", "Grouping should reuse normalized filter values.");
        selection.ToggleFilter(BomColumn.Stage, cut.Key);
        selection.ToggleFilter(BomColumn.Material, "SS400");
        selection.ToggleFilter(BomColumn.Thickness, "T1.5");
        selection.SortBy(BomColumn.Quantity);
        Check(Group().Single().Items.SequenceEqual(new[] { parts[1], parts[0] }) &&
            Group(false).Single().StageName == "Cắt", "A stage filter leaked other memberships or lost sorting.");
        selection.SetChecked(parts[1], false);
        Check(Group().Single().Quantity == 3, "Excluded parts must stay excluded.");
        selection.ClearFilters();
        selection.ToggleFilter(BomColumn.Stage, BomStages.Unassigned);
        Check(Group().Single().Unassigned && Group(false).Single().StageName == "Chưa gán",
            "Unassigned filter must keep exactly the missing items.");
        Check(BomGrouping.Build([parts[0]], null, [], false, true, true, true).Single().Suffix == "",
            "Standalone part export should remain unsplit.");

        var directory = Directory.CreateTempSubdirectory("bom-groups-");
        try
        {
            var settings = new BomExportSettings
            {
                OutputDirectory = directory.FullName,
                TemplatePath = Path.Combine(directory.FullName, "Mẫu.xlsx"),
                StartRow = 5, ProjectNameCell = "B2", ExportDateCell = "G2",
                Columns = [new("STT", true, "A"), new("Tên chi tiết", true, "B"), new("Số lượng", true, "G")]
            };
            using (var book = new XLWorkbook())
            {
                var sheet = book.AddWorksheet("BOM");
                sheet.Range("D2:E2").Merge();
                sheet.Cell("H5").FormulaA1 = "G5*$J$2";
                book.SaveAs(settings.TemplatePath);
            }
            IReadOnlyList<BomExportFile> Prepare(IReadOnlyList<BomGroup> groups,
                Func<IReadOnlyList<BomExportFile>, bool> approve, int? cabinets = 5) =>
                BomExportBatch.Prepare(settings, "LV5.2", new DateTime(2026, 12, 22), groups, "Đơn hàng", cabinets, true, approve);

            var approvalCount = 0;
            var planned = Prepare(files, list => { approvalCount++; return list.All(f => !f.ReplacesFile); });
            Check(approvalCount == 1 && planned[0].FileName == "BOM_LV5.2_CD01_Cắt_22-12-26.xlsx",
                "Approval should cover the whole batch and keep the assembly stem.");
            foreach (var file in planned)
            {
                var output = BomTemplateWriter.WritePrepared(file.Output, file.Group.Items.Select((p, i) =>
                    new BomTemplateRow(i + 1, p.DetailName, "", p.Material, p.Quantity)), NullOperationMonitor.Instance);
                using var book = new XLWorkbook(output);
                var sheet = book.Worksheet(1);
                Check(sheet.Cell("B2").GetString() == "LV5.2" && sheet.Cell("D2").GetString() == "Đơn hàng"
                    && sheet.Cell("R2").GetString() == file.Group.StageName && sheet.Cell("J2").GetDouble() == 5
                    && sheet.Cell("A5").GetDouble() == 1 && sheet.Cell("G5").GetDouble() == file.Group.Items[0].Quantity
                    && sheet.Cell("H5").GetDouble() == file.Group.Items[0].Quantity * 5,
                    "Stage output should reset numbering, keep per-unit quantity and use the master multiplier once.");
            }
            var old = File.ReadAllBytes(planned[0].Output.OutputPath);
            try
            {
                Prepare(files, list => { Check(list.All(f => f.ReplacesFile), "Overwrite not flagged."); return false; });
                throw new Exception("Declining batch replacement should cancel.");
            }
            catch (OperationCanceledException) { }
            Check(File.ReadAllBytes(planned[0].Output.OutputPath).SequenceEqual(old), "Canceled export changed an existing file.");
            try
            {
                Prepare([total with { Suffix = "A/B" }, total with { Suffix = "A:B" }], _ => true);
                throw new Exception("Colliding sanitized file names should be rejected.");
            }
            catch (InvalidOperationException) { }
            try
            {
                Prepare(files, _ => true, null);
                throw new Exception("An enabled cabinet count requires a valid stock number.");
            }
            catch (InvalidOperationException) { }
            using var locked = File.OpenRead(planned[^1].Output.OutputPath);
            try
            {
                Prepare(files, _ => throw new Exception("Locked files should be detected before approval."));
                throw new Exception("A locked destination should stop the whole batch.");
            }
            catch (IOException) { }
        }
        finally { directory.Delete(recursive: true); }
        Console.WriteLine("BOM multi-stage grouping and batch validation passed.");
    }
}
