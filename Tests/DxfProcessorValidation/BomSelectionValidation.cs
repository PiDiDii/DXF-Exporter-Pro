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
        Console.WriteLine("BOM selection validation passed.");
    }
}
