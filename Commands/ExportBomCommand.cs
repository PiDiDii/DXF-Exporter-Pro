using Inventor;
using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using InventorDxfExporter.Settings;
using InventorDxfExporter.UI.Forms;
using System.Windows.Forms;
using InventorApplication = Inventor.Application;

namespace InventorDxfExporter.Commands;

public sealed class ExportBomCommand
{
    private readonly InventorApplication _application;
    private readonly ServiceContainer _services;
    public ExportBomCommand(InventorApplication application) { _application = application; _services = new ServiceContainer(application); }

    public void Execute()
    {
        var owner = new InventorWindowOwner(_application.MainFrameHWND);
        var document = _application.ActiveDocument;
        if (document is not PartDocument && document is not AssemblyDocument)
        {
            MessageBox.Show(owner, "Xuất BOM chỉ hỗ trợ Part hoặc Assembly.", "Xuất BOM", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var bomSettingsStore = new BomExportSettingsStore();
        var bomSettings = bomSettingsStore.Load();
        IReadOnlyList<ExportItem>? items = null;
        using var form = new BomForm(bomSettings, bomSettingsStore.Save);
        form.PreviewRequested += (_, _) =>
        {
            try
            {
                items ??= CollectItems(document, form);
                if (items.Count == 0)
                {
                    MessageBox.Show(form, "Không tìm thấy part Sheet Metal hợp lệ để lập BOM.", "Xem trước BOM",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                using var preview = new BomPreviewForm(items);
                preview.ShowDialog(form);
            }
            catch (OperationCanceledException)
            {
                MessageBox.Show(form, "Đã hủy thu thập danh sách BOM.", "Xem trước BOM",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(form, "Không thể xem trước BOM: " + ex.Message, "Xem trước BOM",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        if (form.ShowDialog(owner) != DialogResult.OK) return;
        bomSettingsStore.Save(bomSettings);
        string path;
        using (var progress = new OperationProgressForm("Xuất BOM", owner))
        {
            progress.Show(owner);
            progress.Refresh();
            try
            {
                items ??= _services.DxfExport.CollectItems(document, progress);
                if (items.Count == 0)
                {
                    progress.MarkCompleted();
                    progress.Close();
                    MessageBox.Show(owner, "Không tìm thấy part Sheet Metal hợp lệ để lập BOM.", "Xuất BOM",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                path = _services.Bom.Export(items, bomSettings,
                    BomServiceImplementation.GetProjectName(document), progress,
                    existingPath => MessageBox.Show(progress,
                        $"Tệp BOM đã tồn tại.\r\n\r\n{existingPath}\r\n\r\nBạn có muốn ghi đè tệp này không?",
                        "Xác nhận ghi đè BOM", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2) == DialogResult.Yes);
                progress.MarkCompleted();
            }
            catch (OperationCanceledException)
            {
                progress.MarkCanceled();
                progress.Close();
                MessageBox.Show(owner, "Đã hủy xuất BOM.", "Xuất BOM", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            catch (Exception ex)
            {
                progress.Close();
                MessageBox.Show(owner, "Xuất BOM bị lỗi: " + ex.Message, "Xuất BOM",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }
        var summary = string.IsNullOrWhiteSpace(path) ? "Không xuất được BOM." : "Đã xuất tệp BOM.";
        var details = _services.Bom.Errors.Count == 0
            ? path
            : path + "\r\n\r\nLỗi:\r\n" + string.Join("\r\n", _services.Bom.Errors);
        UiStyles.ShowOperationResult(owner, "Kết quả xuất BOM", summary, details, System.IO.Path.GetDirectoryName(path));
    }

    private IReadOnlyList<ExportItem> CollectItems(Document document, IWin32Window owner)
    {
        using var progress = new OperationProgressForm("Chuẩn bị xem trước BOM", owner);
        progress.Show(owner);
        progress.Refresh();
        try
        {
            var items = _services.DxfExport.CollectItems(document, progress);
            progress.MarkCompleted();
            return items;
        }
        catch (OperationCanceledException)
        {
            progress.MarkCanceled();
            throw;
        }
        finally
        {
            progress.Close();
        }
    }
}
