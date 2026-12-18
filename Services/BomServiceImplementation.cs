using InventorDxfExporter.Core;
using Inventor;
using System.Drawing.Imaging;
using InventorApplication = Inventor.Application;
using IOPath = System.IO.Path;

namespace InventorDxfExporter.Services;

public sealed class BomServiceImplementation : IBomService
{
    private readonly InventorApplication _application;
    private readonly List<string> _errors = new();

    public BomServiceImplementation(InventorApplication application)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
    }

    public IReadOnlyList<string> Errors => _errors;

    public static string GetProjectName(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var documentName = string.IsNullOrWhiteSpace(document.FullFileName)
            ? document.DisplayName
            : document.FullFileName;
        return IOPath.GetFileNameWithoutExtension(documentName);
    }

    public string Export(
        IReadOnlyCollection<ExportItem> items,
        BomExportSettings settings,
        string projectName,
        IOperationMonitor? monitor = null,
        Func<string, bool>? confirmOverwrite = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(settings);
        monitor ??= NullOperationMonitor.Instance;
        _errors.Clear();

        try
        {
            monitor.CancellationToken.ThrowIfCancellationRequested();
            var output = BomTemplateWriter.PrepareOutput(settings, items.Count, projectName, DateTime.Now, confirmOverwrite);
            return BomTemplateWriter.WritePrepared(output, BuildRows(items, null, monitor, output), monitor);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _errors.Add("Xuất BOM Excel: " + ex.Message);
            return string.Empty;
        }
    }

    internal string ExportSelected(
        IReadOnlyList<ExportItem> items,
        IReadOnlyDictionary<string, PartDocument> parts,
        IOperationMonitor monitor,
        BomOutputPlan output)
    {
        _errors.Clear();
        if (items.Count != output.RowCount)
            throw new InvalidOperationException("Danh sách chi tiết đã thay đổi. Hãy chọn lại trước khi xuất BOM.");
        return BomTemplateWriter.WritePrepared(output, BuildRows(items, parts, monitor, output), monitor);
    }

    // Enumerated synchronously by the writer on Inventor's STA. Do not hold a second
    // set of PNGs for all rows while ClosedXML builds the workbook in memory.
    private IEnumerable<BomTemplateRow> BuildRows(
        IReadOnlyCollection<ExportItem> items,
        IReadOnlyDictionary<string, PartDocument>? parts,
        IOperationMonitor monitor,
        BomOutputPlan output)
    {
        var openDocuments = new Lazy<Dictionary<string, Document>>(
            () => IndexOpenDocuments(monitor.CancellationToken), LazyThreadSafetyMode.None);
        int number = 0;
        foreach (var item in items)
        {
            monitor.CancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(item);
            var dimensions = string.Empty;
            if (output.IncludesDimensions)
            {
                dimensions = BomDimensionFormatter.Format(item.FlatPatternXmm, item.FlatPatternYmm, item.Thickness);
                if (dimensions.Length == 0 && !string.IsNullOrWhiteSpace(item.FlatPatternSizeIssue))
                    _errors.Add($"{item.DetailName} (Kích thước): {item.FlatPatternSizeIssue}");
            }

            byte[]? imageData = null;
            if (output.IncludesImages)
            {
                try
                {
                    imageData = parts is not null && parts.TryGetValue(item.DocumentPath, out var part)
                        ? ReadThumbnail(part)
                        : ReadThumbnailByPath(item.DocumentPath, openDocuments.Value);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _errors.Add($"{item.DetailName} (Hình ảnh): {ex.Message}");
                }
            }

            yield return new BomTemplateRow(
                ++number, item.PartNumber ?? item.DetailName, dimensions, item.Material, item.Quantity, imageData,
                IOPath.GetFileName(item.DocumentPath), item.DocumentPath,
                BomDimensionFormatter.FormatThicknessDisplay(item.Thickness));
        }
    }

    private static byte[] ReadThumbnail(PartDocument part)
    {
        var thumbnail = part.Thumbnail
            ?? throw new InvalidDataException("Tài liệu không có ảnh xem trước.");
        using var image = PictureDispBridge.ToImage(thumbnail);
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    private byte[] ReadThumbnailByPath(string documentPath, IReadOnlyDictionary<string, Document> openDocuments)
    {
        var fullPath = IOPath.GetFullPath(documentPath);
        if (openDocuments.TryGetValue(fullPath, out var existing))
            return existing is PartDocument part
                ? ReadThumbnail(part)
                : throw new InvalidDataException("Tài liệu không phải Part.");

        var openedDocument = _application.Documents.Open(fullPath, false);
        try
        {
            return openedDocument is PartDocument openedPart
                ? ReadThumbnail(openedPart)
                : throw new InvalidDataException("Tài liệu không phải Part.");
        }
        finally
        {
            ((Document)openedDocument).Close(true);
        }
    }

    private Dictionary<string, Document> IndexOpenDocuments(CancellationToken token)
    {
        var byPath = new Dictionary<string, Document>(StringComparer.OrdinalIgnoreCase);
        var documents = _application.Documents;
        int count = documents.Count;
        for (var index = 1; index <= count; index++)
        {
            token.ThrowIfCancellationRequested();
            var document = documents[index];
            var path = document.FullFileName;
            if (!string.IsNullOrWhiteSpace(path))
                byPath.TryAdd(IOPath.GetFullPath(path), document);
        }
        return byPath;
    }
}
