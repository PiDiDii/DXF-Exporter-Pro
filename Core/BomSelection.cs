using System.Globalization;

namespace InventorDxfExporter.Core;

internal enum BomColumn { PartNumber, DetailName, Material, Thickness, Quantity, Size }

/// <summary>Filter and sort a single BOM snapshot without touching Inventor.</summary>
internal sealed class BomSelection
{
    private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private const string Unknown = "Chưa xác định";
    private readonly HashSet<string> _excludedPaths = new(IgnoreCase);
    private readonly HashSet<string> _materials = new(IgnoreCase);
    private readonly HashSet<string> _thicknesses = new(IgnoreCase);
    private Row[] _rows = [];
    private string _search = "";

    // Keep the export values separate from display names and filter keys.
    internal sealed class Row(ExportItem item)
    {
        public ExportItem Item { get; set; } = item;
        public string FileName { get; } = Path.GetFileName(item.DocumentPath);
        public string PartNumber => Item.PartNumber ?? Item.DetailName;
        public string Material { get; } = MaterialName(item.Material);
        public decimal? Millimetres { get; } = ParseThickness(item.Thickness);
        public string Thickness => FormatThickness(Millimetres);
    }

    public int Count => _rows.Length;
    public bool HasFilters => _search.Length > 0 || _materials.Count > 0 || _thicknesses.Count > 0;
    public IReadOnlyList<Row> VisibleRows { get; private set; } = [];
    public IReadOnlyList<ExportItem> VisibleItems { get; private set; } = [];
    public IReadOnlyList<ExportItem> SelectedItems { get; private set; } = [];
    public BomColumn? SortColumn { get; private set; }
    public bool Descending { get; private set; }

    public void SetItems(IReadOnlyList<ExportItem> items)
    {
        _rows = items.Select(item => new Row(item)).ToArray();
        _excludedPaths.Clear();
        SortColumn = null;
        Descending = false;
        ClearFilters();
    }

    public void UpdateSizes(IReadOnlyList<ExportItem> items)
    {
        var sizes = items.ToDictionary(item => item.DocumentPath, IgnoreCase);
        foreach (var row in _rows)
        {
            if (!sizes.TryGetValue(row.Item.DocumentPath, out var result)) continue;
            row.Item = row.Item with
            {
                FlatPatternXmm = result.FlatPatternXmm,
                FlatPatternYmm = result.FlatPatternYmm,
                FlatPatternSizeIssue = result.FlatPatternSizeIssue
            };
        }
        // Previewing sizes must not reorder the list or lose hidden rows.
        UpdateItems();
    }

    public void Search(string text)
    {
        _search = text.Trim();
        Refresh();
    }

    public void ClearFilters()
    {
        _search = "";
        _materials.Clear();
        _thicknesses.Clear();
        Refresh();
    }

    private HashSet<string> Filter(BomColumn field) => field switch
    {
        BomColumn.Material => _materials,
        BomColumn.Thickness => _thicknesses,
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };

    public IReadOnlySet<string> CheckedChoices(BomColumn field) => Filter(field);

    public void ToggleFilter(BomColumn field, string? value)
    {
        var selected = Filter(field);
        if (value is null) selected.Clear();
        else
        {
            var key = field == BomColumn.Material ? MaterialName(value) : FormatThickness(ParseThickness(value));
            if (!selected.Remove(key)) selected.Add(key);
        }
        Refresh();
    }

    // Facets apply to each other, never to themselves. Keep a checked choice
    // accessible even when a search or another filter gives it zero matches.
    public IEnumerable<(string Value, int Count)> Choices(BomColumn field)
    {
        var counts = new Dictionary<string, int>(IgnoreCase);
        foreach (var row in _rows.Where(row => Matches(row, except: field)))
        {
            var value = field == BomColumn.Material ? row.Material : row.Thickness;
            counts[value] = counts.GetValueOrDefault(value) + 1;
        }
        foreach (var value in Filter(field)) counts.TryAdd(value, 0);
        var ordered = field == BomColumn.Material
            ? counts.Keys.OrderBy(key => key == Unknown).ThenBy(key => key, IgnoreCase)
            : counts.Keys.OrderBy(key => ParseThickness(key) ?? decimal.MaxValue);
        return ordered.Select(key => (key, counts[key]));
    }

    public void SortBy(BomColumn column)
    {
        Descending = column == SortColumn && !Descending;
        SortColumn = column;
        Refresh();
    }

    public bool IsChecked(ExportItem item) => !_excludedPaths.Contains(item.DocumentPath);

    public void SetChecked(ExportItem item, bool value)
    {
        Check(item, value);
        UpdateSelection();
    }

    public void SetVisibleChecked(bool value)
    {
        foreach (var item in VisibleItems) Check(item, value);
        UpdateSelection();
    }

    private void Check(ExportItem item, bool value)
    {
        if (value) _excludedPaths.Remove(item.DocumentPath);
        else _excludedPaths.Add(item.DocumentPath);
    }

    private bool Matches(Row row, BomColumn? except = null) =>
        (except == BomColumn.Material || _materials.Count == 0 || _materials.Contains(row.Material))
        && (except == BomColumn.Thickness || _thicknesses.Count == 0 || _thicknesses.Contains(row.Thickness))
        && (_search.Length == 0 || row.PartNumber.Contains(_search, StringComparison.OrdinalIgnoreCase)
            || row.Item.DetailName.Contains(_search, StringComparison.OrdinalIgnoreCase)
            || row.FileName.Contains(_search, StringComparison.OrdinalIgnoreCase));

    private void Refresh()
    {
        var rows = _rows.Where(row => Matches(row));
        IEnumerable<Row> Sorted<T>(Func<Row, T> key, IComparer<T>? comparer = null) =>
            Descending ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer);

        VisibleRows = (SortColumn switch
        {
            BomColumn.PartNumber => Sorted(row => row.PartNumber, IgnoreCase),
            BomColumn.DetailName => Sorted(row => row.Item.DetailName, IgnoreCase),
            BomColumn.Material => Sorted(row => row.Material, IgnoreCase),
            BomColumn.Thickness => Sorted(row => row.Millimetres),
            BomColumn.Quantity => Sorted(row => row.Item.Quantity),
            BomColumn.Size => Sorted(row => (row.Item.FlatPatternXmm, row.Item.FlatPatternYmm, row.Millimetres)),
            _ => rows
        }).ToArray();
        UpdateItems();
    }

    private void UpdateItems()
    {
        VisibleItems = VisibleRows.Select(row => row.Item).ToArray();
        UpdateSelection();
    }

    private void UpdateSelection() =>
        SelectedItems = _excludedPaths.Count == 0 ? VisibleItems : VisibleItems.Where(IsChecked).ToArray();

    private static string MaterialName(string value) =>
        string.IsNullOrWhiteSpace(value) || IgnoreCase.Equals(value.Trim(), "Khong_Xac_Dinh")
            ? Unknown : value.Trim();

    private static string FormatThickness(decimal? mm) => mm?.ToString("G29", Vietnamese) ?? Unknown;

    private static decimal? ParseThickness(string value)
    {
        var text = value.Trim();
        if (text.StartsWith("T", StringComparison.OrdinalIgnoreCase)) text = text[1..].TrimStart();
        if (text.EndsWith("mm", StringComparison.OrdinalIgnoreCase)) text = text[..^2].TrimEnd();
        return decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var mm) && mm > 0 ? mm : null;
    }
}
