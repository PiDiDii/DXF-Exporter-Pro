using InventorDxfExporter.Core;

namespace InventorDxfExporter.Services;

internal sealed record BomExportFile(BomGroup Group, BomOutputPlan Output)
{
    public string FileName => Path.GetFileName(Output.OutputPath);
    public bool ReplacesFile => Output.ApprovedFile is not null;
}

internal static class BomExportBatch
{
    public static string FileName(string documentName, BomGroup group, DateTime date) =>
        BomTemplateWriter.OutputFileName(group.Suffix.Length == 0 ? documentName : $"{documentName}_{group.Suffix}", date);

    // Capture each existing file's version before asking once for the entire batch.
    // No writable plan leaves this method until the user has approved the list.
    public static IReadOnlyList<BomExportFile> Prepare(BomExportSettings settings,
        string documentName, DateTime date, IReadOnlyList<BomGroup> groups, string orderName, int? cabinetCount,
        bool isAssembly, Func<IReadOnlyList<BomExportFile>, bool> confirm)
    {
        if (groups.Count == 0) throw new InvalidOperationException("Chọn ít nhất một chi tiết để xuất BOM.");
        if (isAssembly && !string.IsNullOrWhiteSpace(settings.CabinetCountCell) && cabinetCount is not > 0)
            throw new InvalidOperationException("Hãy nhập số lượng tủ là số nguyên dương.");

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<BomExportFile>();
        foreach (var group in groups)
        {
            var name = FileName(documentName, group, date);
            if (name.Length > 255)
                throw new InvalidOperationException($"Tên tệp vượt quá 255 ký tự. Hãy rút ngắn tên công đoạn.\r\n{name}");
            if (!paths.Add(name))
                throw new InvalidOperationException($"Các nhóm có cùng tên tệp sau khi thay ký tự đặc biệt. Hãy đổi mã hoặc tên.\r\n{name}");
            var header = isAssembly ? new BomHeader(orderName, cabinetCount, group.StageName) : null;
            var plan = BomTemplateWriter.PrepareOutput(settings, group.Items.Count, documentName, date,
                _ => true, header, name);
            if (plan.ApprovedFile is not null)
            {
                try
                {
                    using var check = File.Open(plan.OutputPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new IOException($"Không thể ghi đè {name}. Hãy đóng tệp và kiểm tra quyền ghi.\r\n{ex.Message}", ex);
                }
            }
            files.Add(new BomExportFile(group, plan));
        }
        if (!confirm(files)) throw new OperationCanceledException();
        return files;
    }

    internal sealed class FileProgress(IOperationMonitor parent, int index, int count) : IOperationMonitor
    {
        public CancellationToken CancellationToken => parent.CancellationToken;
        public void Report(OperationProgress progress) => parent.Report(count == 1 ? progress : progress with
        {
            Stage = $"Tệp {index + 1}/{count} · {progress.Stage}"
        });
    }
}
