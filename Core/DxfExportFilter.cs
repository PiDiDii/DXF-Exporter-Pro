namespace InventorDxfExporter.Core;

public static class DxfExportFilter
{
    public static IReadOnlyList<DxfFilterChoice> GetMaterialChoices(IEnumerable<ExportItem> items) =>
        GetChoices(items, item => item.Material);

    public static IReadOnlyList<DxfFilterChoice> GetThicknessChoices(IEnumerable<ExportItem> items) =>
        GetChoices(items, item => item.Thickness);

    public static IReadOnlyList<ExportItem> FilterItems(
        IEnumerable<ExportItem> items,
        IReadOnlyCollection<string>? materials,
        IReadOnlyCollection<string>? thicknesses)
    {
        ArgumentNullException.ThrowIfNull(items);
        var materialSet = materials is null ? null : ToSet(materials);
        var thicknessSet = thicknesses is null ? null : ToSet(thicknesses);
        return items.Where(item =>
                (materialSet is null || materialSet.Contains(Normalize(item.Material)))
                && (thicknessSet is null || thicknessSet.Contains(Normalize(item.Thickness))))
            .ToArray();
    }

    private static IReadOnlyList<DxfFilterChoice> GetChoices(
        IEnumerable<ExportItem> items,
        Func<ExportItem, string> selector)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items.GroupBy(item => Normalize(selector(item)), StringComparer.OrdinalIgnoreCase)
            .Select(group => new DxfFilterChoice(group.Key, string.IsNullOrWhiteSpace(group.Key) ? "(Trống)" : group.Key, group.Count()))
            .OrderBy(choice => choice.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static HashSet<string> ToSet(IEnumerable<string> values) =>
        values.Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static string Normalize(string? value) => value?.Trim() ?? string.Empty;
}

public sealed record DxfFilterChoice(string Value, string DisplayName, int Count)
{
    public override string ToString() => $"{DisplayName} ({Count})";
}