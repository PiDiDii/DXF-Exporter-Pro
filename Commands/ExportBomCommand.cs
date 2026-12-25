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

        // This modal command owns all document references and the dimension cache.
        // Do not narrow the source batch when the user previews a filtered selection.
        form.ReloadRequested += (_, _) => Run(form, "Lập danh sách BOM", monitor =>
        {
            var loaded = _services.DxfExport.ReadFilterRows(document, monitor);
            var rows = loaded.Items;
            if (document is AssemblyDocument assembly)
            {
                var source = new BomAssemblyService(assembly);
                var stages = BomStages.Parse(source.ReadAssignments(), assembly.FullFileName);
                form.SetItems(rows, Warnings(loaded, rows), stages, source.OrderName, source.StockNumber,
                    source.ApplyAssignments);
            }
            else form.SetItems(rows, Warnings(loaded, rows));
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
            IReadOnlyList<BomExportFile> files;
            try
            {
                files = BomExportBatch.Prepare(settings, project, form.ExportDate, form.Groups, form.OrderName,
                    form.CabinetCount, document is AssemblyDocument, outputs =>
                    {
                        if (form.SplitStages || form.HasDraft)
                        {
                            using var preview = new BomBatchPreviewForm(outputs, selected, form.CabinetCount, form.HasDraft);
                            return preview.ShowDialog(form) == DialogResult.OK;
                        }
                        return !outputs[0].ReplacesFile || MessageBox.Show(form,
                            $"Tệp BOM đã tồn tại.\r\n\r\n{outputs[0].Output.OutputPath}\r\n\r\nBạn có muốn ghi đè tệp này không?",
                            "Xác nhận ghi đè BOM", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                            MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                    });
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                MessageBox.Show(form, ex.Message, "Kiểm tra tệp BOM", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var written = new List<string>();
            var warnings = new List<string>();
            var success = Run(form, "Xuất BOM", monitor =>
            {
                var rows = selected;
                if (files[0].Output.IncludesDimensions)
                {
                    rows = _services.DxfExport.ReadBomSizes(batch, selected, monitor);
                    form.UpdateSizes(rows);
                }
                var byPath = rows.ToDictionary(row => row.DocumentPath, StringComparer.OrdinalIgnoreCase);
                var parts = new Dictionary<string, PartDocument>(StringComparer.OrdinalIgnoreCase);
                if (files[0].Output.IncludesImages)
                    foreach (var row in rows) parts.Add(row.DocumentPath, batch.Works[row.DocumentPath].Document);

                for (var i = 0; i < files.Count; i++)
                {
                    monitor.CancellationToken.ThrowIfCancellationRequested();
                    var file = files[i];
                    var groupRows = file.Group.Items.Select(item => byPath[item.DocumentPath]).ToArray();
                    try
                    {
                        var progress = new BomExportBatch.FileProgress(monitor, i, files.Count);
                        written.Add(_services.Bom.ExportSelected(groupRows, parts, progress, file.Output));
                        warnings.AddRange(_services.Bom.Errors.Select(error => $"{file.FileName} — {error}"));
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        throw new IOException($"Không xuất được {file.FileName}.\r\n{ex.Message}", ex);
                    }
                }
            });
            if (!success && written.Count == 0) return;
            var quantity = selected.Sum(row => (long)row.Quantity);
            var quantities = form.CabinetCount is int cabinets
                ? $"{quantity} cái/tủ, {cabinets} tủ cần {(decimal)quantity * cabinets:0} cái"
                : $"số lượng {quantity}";
            var summary = success
                ? $"Đã xuất {written.Count} tệp, {selected.Count} loại vật tư, {quantities}."
                : $"Đã dừng. Giữ lại {written.Count}/{files.Count} tệp đã xuất.";
            if (warnings.Count > 0) summary += $" Có {warnings.Count} cảnh báo.";
            var details = string.Join(IOEnvironment.NewLine, written);
            if (!success)
                details += "\r\n\r\nChưa xuất\r\n" + string.Join(IOEnvironment.NewLine, files.Skip(written.Count).Select(f => f.FileName));
            if (warnings.Count > 0) details += "\r\n\r\n" + string.Join(IOEnvironment.NewLine, warnings);
            UiStyles.ShowOperationResult(form, "Kết quả xuất BOM", summary, details, System.IO.Path.GetDirectoryName(written[0]));
            if (success && !form.HasDraft) form.DialogResult = DialogResult.OK;
        };
        form.ShowDialog(owner);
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
