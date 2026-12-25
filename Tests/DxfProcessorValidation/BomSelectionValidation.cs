using InventorDxfExporter.Core;

internal static class BomSelectionValidation
{
    public static void Run()
    {
        var selection = new BomSelection();
        ExportItem[] items =
        [
            new(@"A\Tấm.ipt", "Nắp", "SS400", "T1.5", 4, PartNumber: "P-01"),
            new(@"B\Tấm.ipt", "Nắp", " ss400 ", "1,50", 3, PartNumber: "P-01"),
            new("C.ipt", "Đáy", "SS400", "T10", 2, PartNumber: "P-03"),
            new("D.ipt", "Gân", "SUS304", "T2", 1),
            new("E.ipt", "Lưng", "ZAM", "1.5", 5),
            new("F.ipt", "Khác", "Khong_Xac_Dinh", "T_Khong_Xac_Dinh", 1)
        ];
        selection.SetItems(items);
        void Expect(params int[] indexes)
        {
            if (!selection.SelectedItems.Select(item => item.DocumentPath)
                    .SequenceEqual(indexes.Select(i => items[i].DocumentPath)))
                throw new Exception("Unexpected BOM selection or export order.");
        }
        Expect(0, 1, 2, 3, 4, 5);
        if (!selection.Choices(BomColumn.Thickness).SequenceEqual(new[]
            { ("1,5", 3), ("2", 1), ("10", 1), ("Chưa xác định", 1) }))
            throw new Exception("BOM thickness choices should be normalized and sorted numerically.");
        selection.ToggleFilter(BomColumn.Material, "ss400");
        Expect(0, 1, 2);
        if (selection.Choices(BomColumn.Thickness).Any(choice => choice.Value == "2"))
            throw new Exception("BOM thickness choices should reflect the material filter.");
        selection.ToggleFilter(BomColumn.Thickness, "1,5 mm");
        Expect(0, 1);
        if (selection.SelectedItems.Sum(item => item.Quantity) != 7)
            throw new Exception("Filtering must retain occurrence quantities.");
        selection.SetChecked(items[0], false);
        selection.ToggleFilter(BomColumn.Material, "ZAM");
        Expect(1, 4);
        selection.ToggleFilter(BomColumn.Thickness, "T10");
        Expect(1, 2, 4);
        selection.SortBy(BomColumn.Quantity);
        Expect(2, 1, 4);
        selection.SortBy(BomColumn.Quantity);
        Expect(4, 1, 2);
        selection.UpdateSizes([
            items[1] with { DocumentPath = @"b\tấm.IPT", Quantity = 99, FlatPatternXmm = 200, FlatPatternYmm = 100 },
            items[2] with { FlatPatternSizeIssue = "Chưa có Flat Pattern" }
        ]);
        Expect(4, 1, 2);
        if (selection.SelectedItems[1] is not { Quantity: 3, FlatPatternXmm: 200, FlatPatternYmm: 100 }
            || selection.SelectedItems[2].FlatPatternSizeIssue is null || selection.VisibleItems.Count != 4)
            throw new Exception("Updating dimensions should preserve names, checks, filter and quantities.");
        selection.Search("p-01");
        Expect(1);
        selection.Search("đáy");
        Expect(2);
        selection.Search("Tấm.ipt");
        Expect(1);
        selection.Search("không khớp");
        Expect();
        selection.Search("");
        selection.SetVisibleChecked(false);
        Expect();
        selection.ClearFilters();
        Expect(3, 5);
        selection.SetVisibleChecked(true);
        selection.ToggleFilter(BomColumn.Thickness, "T1.5");
        Expect(4, 0, 1);
        selection.ToggleFilter(BomColumn.Thickness, "1.50");
        selection.ToggleFilter(BomColumn.Material, "Chưa xác định");
        Expect(5);
        selection.SetItems(items);
        Expect(0, 1, 2, 3, 4, 5);
        selection.SetItems([]);
        Expect();
        ValidateStages(items);
        Console.WriteLine("BOM selection validation passed.");
    }

    private static void ValidateStages(ExportItem[] items)
    {
        const string assembly = @"D:\Projects\Panel.iam";
        var stages = BomStages.Parse("", assembly);
        var cut = new BomStage("CD01", "Cắt");
        var bend = new BomStage("CD02", "Chấn");
        stages.SetCatalog([cut, bend]);
        stages.SetFor(items[0].DocumentPath, [bend, cut, cut]);
        stages.SetFor(items[1].DocumentPath, [cut]);
        stages.SetFor(@"E:\Library\Suppressed.ipt", [bend]);
        var selection = new BomSelection();
        selection.SetStages(stages);
        selection.SetItems(items);
        if (!selection.Choices(BomColumn.Stage).SequenceEqual(new[]
            { (cut.Key, 2), (bend.Key, 1), (BomStages.Unassigned, 4) }))
            throw new Exception("Stage counts should deduplicate membership and omit suppressed parts.");
        selection.ToggleFilter(BomColumn.Stage, bend.Key);
        selection.ToggleFilter(BomColumn.Stage, cut.Key);
        if (!selection.SelectedItems.SequenceEqual(items.Take(2)) || selection.SelectedItems.Sum(item => item.Quantity) != 7)
            throw new Exception("Union of stage filters should count each part once.");
        selection.ToggleFilter(BomColumn.Stage, cut.Key);
        if (!selection.FilteredStages.SequenceEqual([bend]) || !selection.SelectedItems.SequenceEqual([items[0]]))
            throw new Exception("Selecting a stage must not pick up the part's other stages.");
        selection.ToggleFilter(BomColumn.Stage, null);
        selection.ToggleFilter(BomColumn.Stage, BomStages.Unassigned);
        selection.ToggleFilter(BomColumn.Material, "ss400");
        selection.ToggleFilter(BomColumn.Thickness, "10");
        if (!selection.SelectedItems.SequenceEqual([items[2]]) || selection.FilteredStages.Count != 0)
            throw new Exception("The unassigned filter must combine with material and thickness.");
        selection.SetChecked(items[2], false);
        stages.Edit(selection.VisibleItems, BomStageEdit.Add, [bend]);
        selection.RefreshStages();
        if (selection.VisibleItems.Count != 0 || !stages.For("C.ipt").Contains(bend) || stages.For("D.ipt").Count > 0)
            throw new Exception("Visible-only stage assignment must be independent of export ticks.");

        selection.ClearFilters();
        stages.Edit([items[0], items[1]], BomStageEdit.Add, [bend]);
        stages.Edit([items[1]], BomStageEdit.Remove, [cut]);
        stages.Edit([items[2]], BomStageEdit.Clear, []);
        stages.Edit([items[3]], BomStageEdit.Replace, [cut]);
        var renamed = cut with { Code = "CD03", Name = "Cắt laser" };
        selection.ToggleFilter(BomColumn.Stage, cut.Key);
        stages.SetCatalog([bend, renamed]);
        selection.RefreshStages();
        if (!selection.SelectedItems.SequenceEqual([items[0], items[3]]) || !selection.FilteredStages.SequenceEqual([renamed]))
            throw new Exception("Editing the catalog should retain stage identity.");
        selection.ClearFilters();
        if (selection.SelectedItems.Contains(items[2]) || stages.For("C.ipt").Count > 0)
            throw new Exception("Editing stages must preserve unchecked parts.");
        var json = stages.Serialize();
        var copy = BomStages.Parse(json, @"D:\Moved\Cabinet.iam");
        if (!copy.For(@"d:\moved\A\tấm.IPT").SequenceEqual([bend, renamed])
            || !copy.For(@"D:\Moved\B\Tấm.ipt").SequenceEqual([bend])
            || !copy.For(@"E:\Library\Suppressed.ipt").SequenceEqual([bend])
            || copy.For(@"D:\Projects\A\Tấm.ipt").Count > 0
            || BomStages.Parse(json, assembly).Serialize() != json)
            throw new Exception("Stage storage should round-trip relative paths and preserve absent references.");
        copy.SetCatalog([renamed]);
        if (copy.For(@"B\Tấm.ipt").Count > 0 || !copy.For(@"A\Tấm.ipt").SequenceEqual([renamed]))
            throw new Exception("Removing a stage should only remove its own memberships.");
        var unsaved = BomStages.Parse("", "");
        unsaved.SetCatalog([cut]);
        unsaved.SetFor(@"D:\Other\Part.ipt", [cut]);
        if (!BomStages.Parse(unsaved.Serialize(), assembly).For(@"D:\Other\Part.ipt").SequenceEqual([cut]))
            throw new Exception("New assemblies require absolute paths until saved.");
        try
        {
            stages.SetCatalog([bend, new BomStage(" cd02 ", "Gấp")]);
            throw new Exception("Duplicate stage code accepted.");
        }
        catch (ArgumentException) { }
        if (stages.Serialize() != json) throw new Exception("Invalid catalog changed assignments.");
        foreach (var invalid in new[] { "{", "null", "{}", json.Replace("\"Version\":1", "\"Version\":7"),
            json.Replace(bend.Id.ToString(), Guid.Empty.ToString()) })
        {
            try
            {
                BomStages.Parse(invalid, assembly);
                throw new Exception("Invalid stage information accepted.");
            }
            catch (InvalidDataException) { }
        }
    }
}
