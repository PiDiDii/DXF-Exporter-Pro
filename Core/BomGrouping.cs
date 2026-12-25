using System.Globalization;

namespace InventorDxfExporter.Core;

internal sealed record BomGroup(string StageName, string Suffix, IReadOnlyList<ExportItem> Items,
    bool Unassigned = false)
{
    public long Quantity => Items.Sum(item => (long)item.Quantity);
}

internal static class BomGrouping
{
    public static bool TryCabinetCount(string value, out int count) =>
        int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out count) && count > 0;

    // Input rows have already been filtered, checked and sorted. Expand memberships only
    // for stage files. A single workbook always contains one row per selected part.
    public static IReadOnlyList<BomGroup> Build(IReadOnlyList<ExportItem> selected,
        BomStages? stages, IReadOnlyList<BomStage> allowed, bool stageFilter,
        bool splitStages, bool splitMaterial, bool splitThickness)
    {
        if (selected.Count == 0) return [];
        if (stages is null) return [new BomGroup("", "", selected)];
        const string unknown = BomStages.Unassigned;
        if (!splitStages)
        {
            if (!stageFilter) return [new BomGroup("Tổng hợp", "", selected)];
            if (allowed.Count == 0) return [new BomGroup(unknown, unknown, selected, true)];
            if (allowed.Count == 1 && selected.All(item => stages.For(item.DocumentPath).Contains(allowed[0])))
                return [new BomGroup(allowed[0].Name, StageFileName(allowed[0]), selected)];
            return [new BomGroup("Tổng hợp", "Đã lọc", selected)];
        }

        var members = allowed.ToDictionary(stage => stage, _ => new List<ExportItem>());
        var unassigned = new List<ExportItem>();
        foreach (var item in selected)
        {
            var assigned = stages.For(item.DocumentPath);
            if (assigned.Count == 0)
                unassigned.Add(item);
            else
            {
                var matched = false;
                foreach (var stage in assigned)
                {
                    if (!members.TryGetValue(stage, out var items)) continue;
                    items.Add(item);
                    matched = true;
                }
                if (!matched)
                    throw new InvalidOperationException($"Công đoạn của {item.DetailName} đã thay đổi. Hãy kiểm tra bộ lọc.");
            }
        }

        var groups = new List<BomGroup>();
        foreach (var stage in allowed)
            AddGroups(stage.Name, StageFileName(stage), members[stage], false);
        AddGroups(unknown, unknown, unassigned, true);
        return groups;

        void AddGroups(string name, string key, List<ExportItem> items, bool missing)
        {
            if (items.Count == 0) return;
            if (!splitMaterial && !splitThickness)
            {
                groups.Add(new BomGroup(name, key, items, missing));
                return;
            }

            // Use the same normalization as the filter, e.g. T1.5 and 1,50 mm.
            var rows = items.Select(item => new BomSelection.Row(item));
            foreach (var bucket in rows.GroupBy(row => (
                Material: splitMaterial ? row.Material.ToUpperInvariant() : "",
                Thickness: splitThickness ? row.Thickness : "")))
            {
                var first = bucket.First();
                var suffix = key;
                if (splitMaterial) suffix += "_" + first.Material;
                if (splitThickness) suffix += "_" + first.Thickness + (first.Millimetres.HasValue ? "mm" : "");
                groups.Add(new BomGroup(name, suffix, bucket.Select(row => row.Item).ToArray(), missing));
            }
        }
    }

    private static string StageFileName(BomStage stage) =>
        string.IsNullOrWhiteSpace(stage.Code) ? stage.Name : stage.Code + "_" + stage.Name;
}
