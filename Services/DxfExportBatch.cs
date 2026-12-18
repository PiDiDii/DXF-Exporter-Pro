using InventorDxfExporter.Core;

namespace InventorDxfExporter.Services;

/// <summary>One command's source documents, keyed by the same paths used in the filter.</summary>
internal sealed class DxfExportBatch<TPart>
{
    internal sealed record WorkItem(ExportItem Item, TPart Document);

    private readonly Dictionary<string, WorkItem> _works = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyDictionary<string, WorkItem> Works => _works;
    public List<string> Skipped { get; } = [];
    public List<string> Errors { get; } = [];
    public IReadOnlyList<ExportItem> Items => _works.Values.Select(work => work.Item).ToArray();

    public void AddOccurrence(string path, TPart document, Func<ExportItem> readFilterRow)
    {
        if (_works.TryGetValue(path, out var work))
        {
            _works[path] = work with { Item = work.Item with { Quantity = work.Item.Quantity + 1 } };
            return;
        }
        _works.Add(path, new WorkItem(readFilterRow(), document));
    }

    public void KeepSelected(IEnumerable<string>? selectedPaths)
    {
        if (selectedPaths is null) return;
        var selected = selectedPaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in _works.Keys.Where(path => !selected.Contains(path)).ToArray())
            _works.Remove(path);
    }

    public IReadOnlyList<ExportItem> ReadDetails(
        Func<TPart, (double? Xmm, double? Ymm, string? Issue)> readSize,
        IOperationMonitor monitor, IReadOnlyList<ExportItem>? selectedRows = null)
    {
        KeepSelected(selectedRows?.Select(row => row.DocumentPath));
        return ReadSizes(selectedRows ?? Items, readSize, monitor, "Đang thu thập chi tiết");
    }

    // A BOM preview can be filtered repeatedly. Keep all documents and cache both
    // successful size reads and missing-flat-pattern messages until an explicit reload.
    public IReadOnlyList<ExportItem> ReadSizes(IReadOnlyList<ExportItem> rows,
        Func<TPart, (double? Xmm, double? Ymm, string? Issue)> readSize, IOperationMonitor monitor,
        string stage = "Đang đọc kích thước")
    {
        var result = new ExportItem[rows.Count];
        for (var i = 0; i < rows.Count; i++)
        {
            monitor.CancellationToken.ThrowIfCancellationRequested();
            var work = _works[rows[i].DocumentPath];
            var item = work.Item;
            if (item.FlatPatternSizeIssue is null && item.FlatPatternXmm is null)
            {
                var size = readSize(work.Document);
                item = item with
                {
                    FlatPatternXmm = size.Xmm,
                    FlatPatternYmm = size.Ymm,
                    FlatPatternSizeIssue = size.Issue
                };
                _works[item.DocumentPath] = work with { Item = item };
                monitor.Report(new OperationProgress(i + 1, rows.Count, item.DetailName, stage));
            }
            result[i] = item;
        }
        return result;
    }
}
