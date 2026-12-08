using System.Diagnostics;
using System.Globalization;
using System.Text;
using Inventor;
using InventorDxfExporter.Core;
using IOEnvironment = System.Environment;
using IOFile = System.IO.File;
using IOPath = System.IO.Path;
using IODirectory = System.IO.Directory;

namespace InventorDxfExporter.Services;

/// <summary>DXF export pipeline, isolated from UI; COM operations stay on Inventor's STA.</summary>
public sealed class DxfExportServiceImplementation : IDxfExportService
{
    private readonly Inventor.Application? _application;
    private readonly DxfProcessor _processor = new();

    public DxfExportServiceImplementation() { }
    public DxfExportServiceImplementation(Inventor.Application application)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
    }

    public OperationResult Export(Document document, ExportSettings settings) =>
        Export(document, settings, NullOperationMonitor.Instance, null);

    public IReadOnlyList<ExportItem> CollectItems(Document document) =>
        CollectItems(document, NullOperationMonitor.Instance);

    public IReadOnlyList<ExportItem> CollectItems(Document document, IOperationMonitor? monitor)
    {
        ArgumentNullException.ThrowIfNull(document);
        monitor ??= NullOperationMonitor.Instance;
        var items = new Dictionary<string, WorkItem>(StringComparer.OrdinalIgnoreCase);
        var skipped = new List<string>();
        var errors = new List<string>();
        CollectDocumentItems(document, items, skipped, errors, monitor);
        return items.Values.Select(x => x.Item).ToArray();
    }

    public IReadOnlyList<ExportItem> CollectItems(
        Document document,
        out IReadOnlyList<string> skippedItems,
        out IReadOnlyList<string> collectionErrors)
    {
        ArgumentNullException.ThrowIfNull(document);
        var items = new Dictionary<string, WorkItem>(StringComparer.OrdinalIgnoreCase);
        var skipped = new List<string>(); var errors = new List<string>();
        CollectDocumentItems(document, items, skipped, errors, NullOperationMonitor.Instance);
        skippedItems = skipped;
        collectionErrors = errors;
        return items.Values.Select(x => x.Item).ToArray();
    }

    public OperationResult Export(Document document, ExportSettings settings, IOperationMonitor? monitor)
        => Export(document, settings, monitor, null);

    public OperationResult Export(
        Document document,
        ExportSettings settings,
        IOperationMonitor? monitor,
        IReadOnlyCollection<string>? selectedDocumentPaths)
    {
        ArgumentNullException.ThrowIfNull(document); ArgumentNullException.ThrowIfNull(settings);
        monitor ??= NullOperationMonitor.Instance;
        var items = new Dictionary<string, WorkItem>(StringComparer.OrdinalIgnoreCase);
        var skipped = new List<string>(); var errors = new List<string>();
        var log = new StringBuilder(); var outputLines = new StringBuilder();
        var totalTimer = Stopwatch.StartNew();
        var dxfTimer = new Stopwatch(); var postTimer = new Stopwatch();
        bool oldScreen = true, oldSilent = false, fastApplied = false;
        int exported = 0, skippedExisting = 0, bendCount = 0;
        string reportPath = string.Empty;
        var mergedInputs = new List<string>();
        var mergedLayoutGroups = new List<string>();
        var mergedPartNumberLabels = new List<string>();
        var mergedRowLabels = new List<string>();
        var layerWarnings = new List<string>();
        var mergedOutputPath = string.Empty;
        var individualDxfPaths = new List<string>();

        try
        {
            if (settings.FastMode && _application is not null)
            {
                oldScreen = _application.ScreenUpdating; oldSilent = _application.SilentOperation;
                fastApplied = true;
                _application.ScreenUpdating = false; _application.SilentOperation = true;
            }

            CollectDocumentItems(document, items, skipped, errors, monitor);
            if (selectedDocumentPaths is not null)
            {
                var selectedPaths = new HashSet<string>(selectedDocumentPaths, StringComparer.OrdinalIgnoreCase);
                foreach (var path in items.Keys.Where(path => !selectedPaths.Contains(path)).ToArray())
                    items.Remove(path);
            }
            if (items.Count == 0)
                return new OperationResult(0, skipped.Count, errors.Count, string.Empty,
                    skipped.Concat(errors).Append("Không tìm thấy part Sheet Metal hợp lệ trong tài liệu.").ToArray());
            if (string.IsNullOrWhiteSpace(settings.OutputRoot)) throw new InvalidOperationException("Chưa chọn thư mục xuất.");
            var exportWorks = items.Values.ToArray();
            if (settings.MergeDxfFiles)
            {
                var sortedItems = DxfMergeLayout.SortItems(exportWorks.Select(work => work.Item));
                exportWorks = sortedItems.Select(item => items[item.DocumentPath]).ToArray();
                mergedOutputPath = IOPath.Combine(
                    settings.OutputRoot,
                    BuildMergedOutputName(document, exportWorks.Select(work => work.Item)));
            }
            var mergeBlocked = false;
            if (settings.MergeDxfFiles)
            {
                Directory.CreateDirectory(settings.OutputRoot);
                if (IOFile.Exists(mergedOutputPath))
                {
                    if (settings.OverwriteMode == "Bỏ qua file đã có")
                    {
                        skippedExisting++;
                        mergeBlocked = true;
                        outputLines.AppendLine("BỎ QUA FILE ĐÃ CÓ: " + mergedOutputPath);
                    }
                    else if (settings.OverwriteMode == "Hỏi từng file")
                    {
                        var answer = System.Windows.Forms.MessageBox.Show("File đã tồn tại:" + IOEnvironment.NewLine + mergedOutputPath + IOEnvironment.NewLine + "Ghi đè?", "Xác nhận", System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question);
                        if (answer != System.Windows.Forms.DialogResult.Yes)
                        {
                            skippedExisting++;
                            mergeBlocked = true;
                        }
                    }
                }
            }

            int index = 0;
            foreach (var work in exportWorks)
            {
                monitor.CancellationToken.ThrowIfCancellationRequested();
                if (mergeBlocked) break;
                var item = work.Item; index++;
                monitor.Report(new OperationProgress(index - 1, items.Count, item.DetailName, "Đang xuất DXF"));
                try
                {
                    string folder = IOPath.Combine(settings.OutputRoot, FileNameBuilder.CleanName(item.Material), FileNameBuilder.CleanName(item.Thickness));
                    var individualDxfPath = IOPath.Combine(folder, FileNameBuilder.BuildFileName(item.Thickness, item.Quantity, item.Material, item.PartNumber ?? item.DetailName));
                    var writeIndividualDxf = settings.ShouldWriteIndividualDxf;
                    string path = individualDxfPath;
                    if (writeIndividualDxf)
                        Directory.CreateDirectory(folder);
                    if (!settings.MergeDxfFiles && IOFile.Exists(path))
                    {
                        if (settings.OverwriteMode == "Bỏ qua file đã có") { skippedExisting++; outputLines.AppendLine("BỎ QUA FILE ĐÃ CÓ: " + path); continue; }
                        if (settings.OverwriteMode == "Hỏi từng file")
                        {
                            var answer = System.Windows.Forms.MessageBox.Show("File đã tồn tại:" + IOEnvironment.NewLine + path + IOEnvironment.NewLine + "Ghi đè?", "Xác nhận", System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question);
                            if (answer != System.Windows.Forms.DialogResult.Yes) { skippedExisting++; continue; }
                        }
                    }
                    var temporaryDxfPath = writeIndividualDxf
                        ? path + ".tmp_" + Guid.NewGuid().ToString("N") + ".dxf"
                        : IOPath.Combine(settings.OutputRoot, ".dxf_source_" + Guid.NewGuid().ToString("N") + ".tmp.dxf");
                    var postProcessedDxfPath = settings.MergeDxfFiles
                        ? IOPath.Combine(settings.OutputRoot, ".dxf_merge_" + Guid.NewGuid().ToString("N") + ".dxf")
                        : path;
                    try
                    {
                        dxfTimer.Start();
                        string? fallbackWarning;
                        try
                        {
                            ExportOnePart(work.Document, temporaryDxfPath, BuildDxfOptions(settings), out fallbackWarning);
                            var refreshedSize = GetFlatPatternSize(work.Document,
                                (SheetMetalComponentDefinition)work.Document.ComponentDefinition);
                            item = item with
                            {
                                FlatPatternXmm = refreshedSize.Xmm,
                                FlatPatternYmm = refreshedSize.Ymm,
                                FlatPatternSizeIssue = refreshedSize.Issue
                            };
                            items[item.DocumentPath] = work with { Item = item };
                        }
                        finally { dxfTimer.Stop(); }
                        postTimer.Start();
                        try
                        {
                            var options = new DxfProcessOptions(BuildDxfOptions(settings), settings.BendMode, settings.BendUpLen, settings.BendUpInset,
                                settings.BendDownLen, settings.BendDownInset,
                                settings.AddInfoText && DxfLayerOptionsBuilder.IsLayerEnabled(settings, "DXF_INFO", true), settings.TextAlignment,
                                settings.TextHeight, settings.TextLineGap, settings.TextYOffset,
                                DxfLayerOptionsBuilder.GetInvisibleLayers(settings), DxfLayerOptionsBuilder.GetLayerColors(settings),
                                DxfLayerOptionsBuilder.GetOutputName(settings, "DXF_INFO"),
                                DxfLayerOptionsBuilder.GetOutputName(settings, "TEXT_MARK"),
                                settings.InsertTextMarkAtCenter);
                            bendCount += _processor.Process(temporaryDxfPath, postProcessedDxfPath, options, item).BendLinesProcessed;
                            if (settings.MergeDxfFiles)
                            {
                                if (writeIndividualDxf && CopyIndividualDxf(postProcessedDxfPath, individualDxfPath, settings))
                                    individualDxfPaths.Add(individualDxfPath);
                                mergedInputs.Add(postProcessedDxfPath);
                                mergedLayoutGroups.Add(DxfMergeLayout.CreateLayoutGroupKey(item));
                                mergedPartNumberLabels.Add(DxfMergeLayout.CreatePartNumberLabel(item));
                                if (settings.DxfMergeOrientation == "Kết hợp ngang + dọc"
                                    && DxfLayerOptionsBuilder.IsLayerEnabled(settings, "DXF_INFO", true))
                                    mergedRowLabels.Add(DxfMergeLayout.CreateRowLabel(item));
                            }
                        }
                        finally { postTimer.Stop(); }
                        exported++;
                        if (!string.IsNullOrWhiteSpace(fallbackWarning))
                            outputLines.AppendLine("CẢNH BÁO: " + item.DetailName + ": " + fallbackWarning);
                        var successMessage = settings.MergeDxfFiles && !writeIndividualDxf
                            ? "đã xử lý để gộp: " + item.DetailName
                            : path;
                        var successPrefix = string.IsNullOrWhiteSpace(fallbackWarning)
                            ? "OK: "
                            : "OK (DataIO thay thế): ";
                        outputLines.AppendLine(successPrefix + successMessage);
                    }
                    finally
                    {
                        if (IOFile.Exists(temporaryDxfPath)) IOFile.Delete(temporaryDxfPath);
                    }
                }
                catch (Exception ex) { errors.Add(item.DetailName + ": " + ex.Message); }
                monitor.Report(new OperationProgress(index, items.Count, item.DetailName, "Đang xuất DXF"));
            }

            if (settings.MergeDxfFiles && mergedInputs.Count > 0 && !mergeBlocked)
            {
                postTimer.Start();
                try
                {
                    var mergeWarnings = _processor.Merge(
                        mergedInputs,
                        mergedOutputPath,
                        settings.DxfMergeSpacingX,
                        settings.DxfMergeSpacingY,
                        settings.DxfMergeOrientation,
                        settings.DxfMergeSheetsPerRow,
                        settings.DxfMergeOrientation == "Kết hợp ngang + dọc"
                            ? mergedLayoutGroups
                            : null,
                        settings.DxfMergeOrientation == "Kết hợp ngang + dọc"
                            && DxfLayerOptionsBuilder.IsLayerEnabled(settings, "DXF_INFO", true)
                                ? mergedRowLabels
                                : null,
                        DxfLayerOptionsBuilder.GetLayerColors(settings),
                        null,
                        DxfLayerOptionsBuilder.IsLayerEnabled(settings, "TEXT_MARK", true)
                            ? mergedPartNumberLabels
                            : null,
                        DxfLayerOptionsBuilder.GetOutputName(settings, "DXF_INFO"),
                        DxfLayerOptionsBuilder.GetOutputName(settings, "TEXT_MARK"));
                    outputLines.AppendLine("OK (GỘP): " + mergedOutputPath);
                    foreach (var warning in mergeWarnings)
                    {
                        layerWarnings.Add(warning);
                        outputLines.AppendLine("CẢNH BÁO GHÉP LAYER: " + warning);
                    }
                    if (settings.DeleteIndividualDxfAfterMerge)
                    {
                        foreach (var individualDxfPath in individualDxfPaths.Distinct(StringComparer.OrdinalIgnoreCase))
                        {
                            try
                            {
                                if (IOFile.Exists(individualDxfPath))
                                    IOFile.Delete(individualDxfPath);
                            }
                            catch (Exception ex)
                            {
                                errors.Add("Xóa DXF lẻ: " + individualDxfPath + ": " + ex.Message);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    errors.Add("Gộp DXF: " + ex.Message);
                }
                finally
                {
                    postTimer.Stop();
                    foreach (var mergedInput in mergedInputs)
                    {
                        if (IOFile.Exists(mergedInput)) IOFile.Delete(mergedInput);
                    }
                }
            }

            monitor.CancellationToken.ThrowIfCancellationRequested();
            totalTimer.Stop();
            if (settings.WriteDxfReport)
            {
                var report = new StringBuilder();
                report.AppendLine("HOÀN TẤT XUẤT DXF");
                report.AppendLine("Thời gian (giây): Tổng " + Seconds(totalTimer) + " | Xuất DXF (Unfold+DataIO) " + Seconds(dxfTimer) +
                    " | Xử lý file DXF " + Seconds(postTimer));
                report.AppendLine("Part duy nhất: " + items.Count); report.AppendLine("Đã xuất: " + exported); report.AppendLine("Bỏ qua file đã có: " + skippedExisting);
                if (settings.MergeDxfFiles)
                {
                    report.AppendLine("Chế độ gộp: Có");
                    report.AppendLine("File gộp: " + mergedOutputPath);
                    report.AppendLine("Khoảng cách X (mm): " + settings.DxfMergeSpacingX.ToString("0.###", CultureInfo.InvariantCulture));
                    report.AppendLine("Khoảng cách Y (mm): " + settings.DxfMergeSpacingY.ToString("0.###", CultureInfo.InvariantCulture));
                    report.AppendLine("Hướng sắp xếp: " + settings.DxfMergeOrientation);
                    report.AppendLine("Số sheet tối đa mỗi hàng ngang: " + settings.DxfMergeSheetsPerRow);
                }
                report.AppendLine("Bỏ qua khi duyệt: " + skipped.Count); if (settings.BendMode == "Chỉ đánh dấu 2 đầu") report.AppendLine("Đường chấn đã đánh dấu: " + bendCount);
                report.AppendLine("Lỗi: " + errors.Count);
                if (skipped.Count > 0) { report.AppendLine("\nBỎ QUA:"); foreach (var line in skipped) report.AppendLine(line); }
                if (errors.Count > 0) { report.AppendLine("\nLỖI:"); foreach (var line in errors) report.AppendLine(line); }
                report.AppendLine(); report.Append(outputLines);
                var reportFolder = string.IsNullOrWhiteSpace(settings.DxfReportFolder)
                    ? settings.OutputRoot
                    : settings.DxfReportFolder;
                Directory.CreateDirectory(reportFolder);
                reportPath = IOPath.Combine(reportFolder,
                    "BaoCao_Export_DXF_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) + ".txt");
                IOFile.WriteAllText(reportPath, report.ToString(), new UTF8Encoding(true));
            }
            monitor.Report(new OperationProgress(items.Count, items.Count, reportPath, "Hoàn tất"));
            var messages = new List<string>
            {
                $"Part duy nhất: {items.Count}; đã xuất: {exported}; bỏ qua: {skipped.Count + skippedExisting}; lỗi: {errors.Count}."
            };
            if (!string.IsNullOrWhiteSpace(reportPath))
                messages.Add("Báo cáo: " + reportPath);
            messages.AddRange(layerWarnings.Select(warning => "Cảnh báo ghép layer: " + warning));
            messages.AddRange(errors);
            return new OperationResult(exported, skipped.Count + skippedExisting, errors.Count, reportPath, messages);
        }
        catch (OperationCanceledException)
        {
            totalTimer.Stop();
            return new OperationResult(exported, skipped.Count + skippedExisting, errors.Count, reportPath,
                new[] { "Đã hủy theo yêu cầu. Các file đã xuất trước thời điểm hủy được giữ nguyên.", "Đã hoàn tất: " + exported }
                    .Concat(layerWarnings.Select(warning => "Cảnh báo ghép layer: " + warning))
                    .Concat(errors).ToArray());
        }
        catch (Exception ex)
        {
            return new OperationResult(exported, skipped.Count + skippedExisting, errors.Count + 1, reportPath,
                new[] { "Lỗi tổng quát: " + ex.Message }
                    .Concat(layerWarnings.Select(warning => "Cảnh báo ghép layer: " + warning))
                    .Concat(errors).ToArray());
        }
        finally
        {
            if (fastApplied && _application is not null)
            {
                try { _application.SilentOperation = oldSilent; }
                catch (Exception ex) { Trace.TraceError($"Không khôi phục được SilentOperation: {ex}"); }
                try { _application.ScreenUpdating = oldScreen; }
                catch (Exception ex) { Trace.TraceError($"Không khôi phục được ScreenUpdating: {ex}"); }
            }
        }
    }

    private static void CollectDocumentItems(
        Document document,
        Dictionary<string, WorkItem> items,
        List<string> skipped,
        List<string> errors,
        IOperationMonitor monitor)
    {
        if (document.DocumentType == DocumentTypeEnum.kPartDocumentObject)
        {
            monitor.CancellationToken.ThrowIfCancellationRequested();
            AddPartItem(document as PartDocument, 1, items, skipped, errors);
            monitor.Report(new OperationProgress(1, 1, document.DisplayName, "Đang thu thập chi tiết BOM"));
        }
        else if (document.DocumentType == DocumentTypeEnum.kAssemblyDocumentObject)
            ScanOccurrences(((AssemblyDocument)document).ComponentDefinition.Occurrences,
                items, skipped, errors, monitor);
        else skipped.Add("Chỉ hỗ trợ Part Sheet Metal hoặc Assembly.");
    }

    private static void ScanOccurrences(
        ComponentOccurrences occurrences,
        Dictionary<string, WorkItem> items,
        List<string> skipped,
        List<string> errors,
        IOperationMonitor monitor)
    {
        var count = occurrences.Count;
        for (var index = 1; index <= count; index++)
        {
            monitor.CancellationToken.ThrowIfCancellationRequested();
            var occurrence = (ComponentOccurrence)occurrences[index];
            ScanOccurrence(occurrence, items, skipped, errors, monitor);
            monitor.Report(new OperationProgress(index, count, occurrence.Name, "Đang thu thập chi tiết BOM"));
        }
    }

    private static void ScanOccurrence(
        ComponentOccurrence occurrence,
        Dictionary<string, WorkItem> items,
        List<string> skipped,
        List<string> errors,
        IOperationMonitor monitor)
    {
        monitor.CancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (occurrence.Suppressed)
            {
                skipped.Add("Suppressed: " + occurrence.Name);
                return;
            }

            if (occurrence.DefinitionDocumentType == DocumentTypeEnum.kAssemblyDocumentObject)
            {
                var subOccurrences = occurrence.SubOccurrences;
                for (var index = 1; index <= subOccurrences.Count; index++)
                    ScanOccurrence((ComponentOccurrence)subOccurrences[index], items, skipped, errors, monitor);
            }
            else if (occurrence.DefinitionDocumentType == DocumentTypeEnum.kPartDocumentObject)
                AddPartItem(occurrence.Definition.Document as PartDocument, 1, items, skipped, errors);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            errors.Add(occurrence.Name + ": " + ex.Message);
        }
    }

    private static void AddPartItem(PartDocument? part, int quantity, Dictionary<string, WorkItem> items, List<string> skipped, List<string> errors)
    {
        if (part is null) { skipped.Add("Part không thể mở"); return; }
        try
        {
            if (part.ComponentDefinition is not SheetMetalComponentDefinition sm) { skipped.Add(part.DisplayName + " - không phải Sheet Metal"); return; }
            if (string.IsNullOrEmpty(part.FullFileName)) { skipped.Add(part.DisplayName + " - chưa lưu"); return; }
            if (items.TryGetValue(part.FullFileName, out var existing))
                items[part.FullFileName] = existing with { Item = existing.Item with { Quantity = existing.Item.Quantity + quantity } };
            else
            {
                var (xMm, yMm, sizeIssue) = GetFlatPatternSize(part, sm);
                items.Add(part.FullFileName, new WorkItem(
                    new ExportItem(part.FullFileName, IOPath.GetFileNameWithoutExtension(part.FullFileName),
                        GetMaterial(part), GetThickness(sm), quantity, xMm, yMm, sizeIssue,
                        new PartInfoServiceImplementation().Read(part).PartNumber),
                    part));
            }
        }
        catch (Exception ex) { errors.Add(part.DisplayName + ": " + ex.Message); }
    }

    private static (double? Xmm, double? Ymm, string? Issue) GetFlatPatternSize(
        PartDocument part,
        SheetMetalComponentDefinition sheetMetal)
    {
        try
        {
            if (!sheetMetal.HasFlatPattern)
                return (null, null, "Chưa có Flat Pattern");
            var dimensions = FlatPatternDimensionsReader.Read(part, sheetMetal);
            return (dimensions.LongSideMm, dimensions.ShortSideMm, null);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidDataException)
        {
            return (null, null, "Không đọc được kích thước Flat Pattern: " + ex.Message);
        }
    }

    private static string GetMaterial(PartDocument part)
    {
        try { return part.ActiveMaterial?.DisplayName ?? "Khong_Xac_Dinh"; } catch { return "Khong_Xac_Dinh"; }
    }
    private static string GetThickness(SheetMetalComponentDefinition sheetMetal)
    {
        try { return "T" + Math.Round(System.Convert.ToDouble(sheetMetal.Thickness.Value, CultureInfo.InvariantCulture) * 10.0, 3).ToString("0.###", CultureInfo.InvariantCulture); }
        catch { return "T_Khong_Xac_Dinh"; }
    }

    private void ExportOnePart(PartDocument part, string path, string options, out string? fallbackWarning)
    {
        fallbackWarning = null;
        if (part.ComponentDefinition is not SheetMetalComponentDefinition sm) throw new InvalidOperationException("Không phải Sheet Metal.");
        if (!sm.HasFlatPattern) sm.Unfold();
        if (!sm.HasFlatPattern) throw new InvalidOperationException("Không tạo được Flat Pattern.");
        var exportErrors = new List<Exception>();
        if (TryWriteDxf(sm.DataIO, options, path, "SheetMetal.DataIO", exportErrors)) return;
        if (TryWriteDxf(sm.FlatPattern.DataIO, options, path, "FlatPattern.DataIO", exportErrors))
        {
            fallbackWarning = "SheetMetal.DataIO không xuất được; đã xuất qua FlatPattern.DataIO. " +
                string.Join(" | ", exportErrors.Select(error => error.Message));
            return;
        }

        throw new InvalidOperationException("Không thể xuất DXF hợp lệ bằng SheetMetal.DataIO hoặc FlatPattern.DataIO. " +
            string.Join(" | ", exportErrors.Select(error => error.Message)), new AggregateException(exportErrors));
    }

    private bool TryWriteDxf(DataIO dataIO, string format, string path, string context, List<Exception> errors)
    {
        try
        {
            dataIO.WriteDataToFile(format, path);
            if (!_processor.Validate(path))
                throw new InvalidDataException("DXF được tạo nhưng sai cấu trúc hoặc không có entity hợp lệ.");
            return true;
        }
        catch (Exception ex)
        {
            errors.Add(new InvalidOperationException(context + ": " + ex.Message, ex));
            if (IOFile.Exists(path)) IOFile.Delete(path);
            return false;
        }
    }

    private static string BuildDxfOptions(ExportSettings settings) => DxfLayerOptionsBuilder.Build(settings);
    private static string BuildMergedOutputName(Document document, IEnumerable<ExportItem> items)
    {
        ArgumentNullException.ThrowIfNull(document);
        return DxfMergeLayout.CreateMergedOutputName(document.FullFileName, items);
    }
    private static bool CopyIndividualDxf(string postProcessedDxfPath, string individualDxfPath, ExportSettings settings)
    {
        if (!IOFile.Exists(postProcessedDxfPath))
            throw new FileNotFoundException("Không tìm thấy DXF lẻ đã xử lý.", postProcessedDxfPath);
        var folder = IOPath.GetDirectoryName(individualDxfPath);
        if (!string.IsNullOrWhiteSpace(folder))
            IODirectory.CreateDirectory(folder);
        if (IOFile.Exists(individualDxfPath))
        {
            if (settings.OverwriteMode == "Bỏ qua file đã có")
                return false;
            if (settings.OverwriteMode == "Hỏi từng file")
            {
                var answer = System.Windows.Forms.MessageBox.Show(
                    "File DXF lẻ đã tồn tại:" + IOEnvironment.NewLine + individualDxfPath + IOEnvironment.NewLine + "Ghi đè?",
                    "Xác nhận",
                    System.Windows.Forms.MessageBoxButtons.YesNo,
                    System.Windows.Forms.MessageBoxIcon.Question);
                if (answer != System.Windows.Forms.DialogResult.Yes)
                    return false;
            }
        }
        IOFile.Copy(postProcessedDxfPath, individualDxfPath, true);
        return true;
    }
    private static string Seconds(Stopwatch timer) => (timer.ElapsedMilliseconds / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);
    private sealed record WorkItem(ExportItem Item, PartDocument Document);
}
