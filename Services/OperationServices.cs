using Inventor;
using InventorDxfExporter.Core;

namespace InventorDxfExporter.Services;

public interface IConvertService
{
    OperationResult Convert(AssemblyDocument assembly, ExportSettings settings);
}

public interface IDxfExportService
{
    OperationResult Export(Document document, ExportSettings settings);
    OperationResult Export(
        Document document,
        ExportSettings settings,
        IOperationMonitor? monitor,
        IReadOnlyCollection<string>? selectedDocumentPaths);
}

public interface IBomService
{
    string Export(
        IReadOnlyCollection<ExportItem> items,
        BomExportSettings settings,
        string projectName,
        IOperationMonitor? monitor = null,
        Func<string, bool>? confirmOverwrite = null);
}

public interface IPartInfoService
{
    PartInfo Read(PartDocument part);
}

public sealed record PartInfo(string PartNumber, string Description, string Thickness, string Material);
