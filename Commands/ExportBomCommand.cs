using Inventor;
using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using InventorDxfExporter.Settings;
using InventorDxfExporter.UI.Forms;
using System.Windows.Forms;
using InventorApplication = Inventor.Application;
using IOEnvironment = System.Environment;

namespace InventorDxfExporter.Commands;

public sealed class ExportBomCommand
{
    private readonly InventorApplication _application;
    private readonly ServiceContainer _services;

    public ExportBomCommand(InventorApplication application)
    {
        _application = application;
        _services = new ServiceContainer(application);
    }

    public void Execute()
    {
        var owner = new InventorWindowOwner(_application.MainFrameHWND);
        var document = _application.ActiveDocument;
        if (document is not PartDocument && document is not AssemblyDocument)
        {
            MessageBox.Show(owner, "Xuất BOM chỉ hỗ trợ Part hoặc Assembly.", "Xuất BOM",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var store = new BomExportSettingsStore();
        var settings = store.Load();
        var project = BomServiceImplementation.GetProjectName(document);
        using var form = new BomForm(settings, project, store.Save);
        DxfExportBatch<PartDocument>? batch = null;
        string? path = null;
        int exported = 0;
        long total = 0;

        // This modal command owns all document references and the dimension cache.
        // Do not narrow the source batch when the user previews a filtered selection.
        form.ReloadRequested += (_, _) => Run(form, "Lập danh sách BOM", monitor =>
        {
            var loaded = _services.DxfExport.ReadFilterRows(document, monitor);
            var rows = loaded.Items;
            form.SetItems(rows, Warnings(loaded, rows));
            batch = loaded;
        });
        form.SizesRequested += (_, _) =>
        {
            if (batch is null) return;
            var visible = form.VisibleItems;
            Run(form, "Xem kích thước", monitor =>
                form.UpdateSizes(_services.DxfExport.ReadBomSizes(batch, visible, monitor)));
        };
        form.ExportRequested += (_, _) =>
        {
            var selected = form.SelectedItems;
            if (batch is null || selected.Count == 0) return;
            BomOutputPlan output;
            try
            {
                output = BomTemplateWriter.PrepareOutput(settings, selected.Count, project, form.ExportDate,
                    existing => MessageBox.Show(form,
                        $"Tệp BOM đã tồn tại.\r\n\r\n{existing}\r\n\r\nBạn có muốn ghi đè tệp này không?",
                        "Xác nhận ghi đè BOM", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2) == DialogResult.Yes);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                MessageBox.Show(form, ex.Message, "Kiểm tra tệp BOM", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (Run(form, "Xuất BOM", monitor =>
            {
                var rows = selected;
                if (output.IncludesDimensions)
                {
                    rows = _services.DxfExport.ReadBomSizes(batch, selected, monitor);
                    form.UpdateSizes(rows);
                }
                var parts = new Dictionary<string, PartDocument>(StringComparer.OrdinalIgnoreCase);
                if (output.IncludesImages)
                    foreach (var row in rows) parts.Add(row.DocumentPath, batch.Works[row.DocumentPath].Document);
                path = _services.Bom.ExportSelected(rows, parts, monitor, output);
                exported = rows.Count;
                total = rows.Sum(row => (long)row.Quantity);
            }))
                form.DialogResult = DialogResult.OK;
        };

        if (form.ShowDialog(owner) != DialogResult.OK || path is null) return;
        var messages = _services.Bom.Errors;
        var summary = $"Đã xuất {exported} loại chi tiết, tổng số lượng {total}.";
        if (messages.Count > 0) summary += $" Có {messages.Count} cảnh báo.";
        var details = messages.Count == 0 ? path : path + "\r\n\r\n" + string.Join(IOEnvironment.NewLine, messages);
        UiStyles.ShowOperationResult(owner, "Kết quả xuất BOM", summary, details, System.IO.Path.GetDirectoryName(path));
    }

    private static IEnumerable<string> Warnings(DxfExportBatch<PartDocument> batch, IReadOnlyList<ExportItem> rows)
    {
        foreach (var message in batch.Errors) yield return message;
        foreach (var message in batch.Skipped)
            yield return message.StartsWith("Suppressed: ", StringComparison.Ordinal)
                ? $"Đã tắt trong cụm lắp ráp: {message[12..]}" : message;
        foreach (var item in rows)
        {
            if (string.IsNullOrWhiteSpace(item.Material) || item.Material == "Khong_Xac_Dinh")
                yield return $"{item.DetailName} — chưa xác định vật liệu.";
            if (string.IsNullOrWhiteSpace(item.Thickness) || item.Thickness == "T_Khong_Xac_Dinh")
                yield return $"{item.DetailName} — chưa xác định độ dày.";
        }
    }

    private static bool Run(Form owner, string title, Action<IOperationMonitor> work)
    {
        using var progress = new OperationProgressForm(title, owner, showElapsed: true);
        progress.Show(owner);
        progress.Refresh();
        try
        {
            work(progress);
            progress.MarkCompleted();
            return true;
        }
        catch (OperationCanceledException)
        {
            progress.MarkCanceled();
            return false;
        }
        catch (Exception ex)
        {
            progress.Close();
            MessageBox.Show(owner, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }
}
