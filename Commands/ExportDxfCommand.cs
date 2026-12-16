using Inventor;
using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using InventorDxfExporter.Settings;
using InventorDxfExporter.UI.Forms;
using System.Windows.Forms;
using InventorApplication = Inventor.Application;
using IOEnvironment = System.Environment;
using IOPath = System.IO.Path;

namespace InventorDxfExporter.Commands;

public sealed class ExportDxfCommand
{
    private readonly InventorApplication _application;
    private readonly ExportSettingsStore _settingsStore = new();
    private readonly ServiceContainer _services;
    public ExportDxfCommand(InventorApplication application) { _application = application; _services = new ServiceContainer(application); }

    public void Execute()
    {
        var owner = new InventorWindowOwner(_application.MainFrameHWND);
        var document = _application.ActiveDocument;
        if (document is not PartDocument && document is not AssemblyDocument)
        {
            MessageBox.Show(owner, "Xuất DXF chỉ hỗ trợ Part hoặc Assembly.", "Xuất DXF", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var settings = _settingsStore.Load();
        using (var form = new DxfExportForm(settings))
        {
            form.SettingsRequested += (_, _) =>
            {
                using var settingsForm = new ExportSettingsForm(settings);
                if (settingsForm.ShowDialog(form) != DialogResult.OK)
                    return;

                settingsForm.ApplyTo(settings);
                _settingsStore.Save(settings);
            };
            if (form.ShowDialog(owner) != DialogResult.OK) return;
            form.ApplyTo(settings); _settingsStore.Save(settings);
        }
        DxfExportBatch<PartDocument>? batch = null;
        IReadOnlyList<ExportItem> selectedRows;
        using (var filter = new DxfExportFilterForm(monitor =>
        {
            batch = _services.DxfExport.ReadFilterRows(document, monitor);
            return batch.Items;
        }))
        {
            var choice = filter.ShowDialog(owner);
            if (choice == DialogResult.Abort && batch is not null)
                UiStyles.ShowOperationResult(owner, "Xuất DXF", "Không tìm thấy Part Sheet Metal hợp lệ.",
                    string.Join(IOEnvironment.NewLine, batch.Errors.Concat(batch.Skipped)));
            if (choice != DialogResult.OK || batch is null) return;
            selectedRows = filter.SelectedItems;
        }

        OperationResult result;
        using (var progress = new OperationProgressForm("Xuất DXF", owner))
        {
            progress.Show(owner); progress.Refresh();
            try
            {
                var selectedItems = _services.DxfExport.PrepareSelection(batch, selectedRows, progress);
                var preflight = InspectSelection(selectedItems, batch.Skipped, batch.Errors, settings);
                if (preflight.Warnings.Count > 0 || preflight.UncheckedChecks.Count > 0)
                {
                    progress.Hide();
                    using var review = new PreflightReviewForm(preflight);
                    if (review.ShowDialog(owner) != DialogResult.OK) return;
                    progress.Show(owner);
                }
                result = _services.DxfExport.ExportPrepared(document, settings, progress, batch);
                progress.MarkCompleted();
            }
            catch (OperationCanceledException)
            {
                progress.MarkCanceled();
                progress.Close();
                MessageBox.Show(owner, "Đã hủy xuất DXF.", "Xuất DXF", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            catch (Exception ex)
            {
                progress.Close();
                MessageBox.Show(owner, "Xuất DXF bị lỗi: " + ex.Message, "Xuất DXF", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            progress.Close();
        }
        UiStyles.ShowOperationResult(owner, "Kết quả xuất DXF",
            $"Đã xuất: {result.Success}   ·   Bỏ qua: {result.Skipped}   ·   Lỗi: {result.Errors}",
            string.Join(IOEnvironment.NewLine, result.Messages), settings.OutputRoot);
    }

    private static ExportPreflightResult InspectSelection(
        IReadOnlyList<ExportItem> selectedItems, IReadOnlyList<string> skippedItems,
        IReadOnlyList<string> collectionErrors, ExportSettings settings)
    {
        var preflight = new ExportPreflightService().Inspect(selectedItems, skippedItems, collectionErrors);
        var warnings = preflight.Warnings.ToList();
        foreach (var item in selectedItems)
        {
            if (string.IsNullOrWhiteSpace(item.Material) || item.Material == "Khong_Xac_Dinh") warnings.Add($"'{item.DetailName}' thiếu/không xác định vật liệu.");
            if (string.IsNullOrWhiteSpace(item.Thickness) || item.Thickness == "T_Khong_Xac_Dinh") warnings.Add($"'{item.DetailName}' thiếu/không xác định độ dày.");
        }
        var duplicateFiles = selectedItems.GroupBy(item => IOPath.Combine(settings.OutputRoot, FileNameBuilder.CleanName(item.Material),
                FileNameBuilder.CleanName(item.Thickness), FileNameBuilder.BuildFileName(item.Thickness, item.Quantity, item.Material, item.PartNumber ?? item.DetailName)),
                StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
        warnings.AddRange(duplicateFiles.Select(path => "Trùng tên file DXF dự kiến: " + path));
        return preflight with { Warnings = warnings.Distinct(StringComparer.OrdinalIgnoreCase).ToArray() };
    }
}
