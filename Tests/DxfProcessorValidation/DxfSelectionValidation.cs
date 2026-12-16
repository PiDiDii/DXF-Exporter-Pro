using InventorDxfExporter.Core;
using InventorDxfExporter.Services;

internal static class DxfSelectionValidation
{
    public static void Run()
    {
        var batch = new DxfExportBatch<int>();
        batch.AddOccurrence("A.ipt", 1, () => new("A.ipt", "A", "Steel", "T2", 1));
        batch.AddOccurrence("a.IPT", 1, () => throw new Exception("A repeated part reread filter metadata."));
        batch.AddOccurrence("B.ipt", 2, () => new("B.ipt", "B", "Steel", "T2", 1));
        batch.AddOccurrence("C.ipt", 3, () => new("C.ipt", "C", "Brass", "T2", 1));
        batch.AddOccurrence("D.ipt", 4, () => new("D.ipt", "D", "Steel", "T2", 1));
        batch.Skipped.Add("Suppressed: Part");
        batch.Errors.Add("Missing reference");

        var visible = DxfExportFilter.FilterItems(batch.Items, ["Steel"], null);
        var selected = visible.Where(item => item.DetailName != "B").Reverse().ToArray();
        var reads = new List<int>();
        var prepared = batch.ReadDetails(part =>
        {
            reads.Add(part);
            return part == 1 ? (120.0, 45.0, null) : (null, null, "Chưa có Flat Pattern");
        }, NullOperationMonitor.Instance, selected);
        var check = new ExportPreflightService().Inspect(prepared, batch.Skipped, batch.Errors);
        if (reads.Count != 2 || !reads.Contains(1) || !reads.Contains(4)
            || batch.Works.Count != 2 || !ReferenceEquals(batch.Works["A.ipt"].Item, prepared[1])
            || prepared[1] is not { Quantity: 2, FlatPatternXmm: 120, FlatPatternYmm: 45 }
            || check.Items[0].HasFlatPattern != false || check.Warnings.Count != 3)
            throw new Exception("DXF selection did not reuse the chosen parts, quantities and warnings.");

        var empty = batch.ReadDetails(_ => throw new Exception("Empty selection read part details."),
            NullOperationMonitor.Instance, []);
        if (empty.Count != 0 || batch.Works.Count != 0)
            throw new Exception("An empty selection retained export work.");

        var bom = new DxfExportBatch<int>();
        bom.AddOccurrence("A.ipt", 1, () => new("A.ipt", "A", "Steel", "T2", 1));
        var all = bom.ReadDetails(_ => (23, 12, null), NullOperationMonitor.Instance);
        if (all.Single().FlatPatternXmm != 23)
            throw new Exception("A full collection for BOM must retain flat pattern dimensions.");
        Console.WriteLine("DXF selection validation passed.");
    }
}
