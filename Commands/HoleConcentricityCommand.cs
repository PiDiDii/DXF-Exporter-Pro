using Inventor;
using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using InventorDxfExporter.UI.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using InventorApplication = Inventor.Application;

namespace InventorDxfExporter.Commands;

internal sealed class HoleConcentricityCommand(InventorApplication application) : IDisposable
{
    private const string InspectionViewName = "KiemTraLo";
    private const string InspectionViewOwner = "DXFExporterPro_HoleInspection";
    private const string Caption = "Kiểm tra lỗ và đếm bu lông";
    private const int HighlightBatchSize = 256;
    private readonly InventorApplication _application = application;
    private readonly List<HighlightSet> _highlights = [];
    private HighlightSet? _focusHighlight;
    private bool _allColorsShown;
    private ApplicationEventsSink_Event? _applicationEvents;
    private ModelStateEventsSink_Event? _modelStateEvents;
    private DocumentEventsSink_Event? _documentEvents;
    private AssemblyDocument? _document;
    private HoleConcentricityForm? _form;
    private HoleGeometryReadResult? _geometry;
    private HoleInspectionResult? _result;
    private HoleInspectionOptions? _lastOptions;
    private IReadOnlyDictionary<int, HoleGeometry> _holesById = new Dictionary<int, HoleGeometry>();
    private IReadOnlyDictionary<int, BoltPosition> _positionsById = new Dictionary<int, BoltPosition>();
    private bool _changingDesignView;
    private int _revision;

    public void Execute()
    {
        if (_application.ActiveDocument is not AssemblyDocument document)
        {
            MessageBox.Show(new InventorWindowOwner(_application.MainFrameHWND),
                "Hãy mở Assembly (.iam) để kiểm tra lỗ.", Caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!SameDocument(document, _document))
        {
            CloseSession();
            SubscribeApplicationEvents();
            _documentEvents = (DocumentEventsSink_Event)document.DocumentEvents;
            _documentEvents.OnChange += OnAssemblyChanged;
            _document = document;
        }

        if (_form is { IsDisposed: false } existing)
        {
            existing.Activate();
            return;
        }

        var form = new HoleConcentricityForm();
        _form = form;
        form.Activated += (_, _) => RunUiAction(() => UpdateSelection(form, document));
        form.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_form, form))
                _form = null;
        };
        form.InspectionRequested += (selectedOnly, options) => RunUiAction(() => Inspect(form, document, selectedOnly, options));
        form.DesignViewRequested += () => RunUiAction(() => OpenInspectionView(form, document));
        form.ClearColorsRequested += () => RunUiAction(ClearColors);
        form.ShowColorsRequested += () => RunUiAction(() => PaintAll(form, document));
        form.FocusRequested += row => RunUiAction(() => FocusPair(form, document, row));

        UpdateSelection(form, document);
        if (_result is not null && _geometry is not null && _lastOptions is { } options)
        {
            form.SetInspectionOptions(options);
            form.ShowResult(_result, _geometry.Warnings, options);
        }
        form.Show(new InventorWindowOwner(_application.MainFrameHWND));
    }

    public void ClearColors()
    {
        DeleteHighlights();
        _form?.SetStatus("Đã xóa màu kiểm tra. Báo cáo vẫn có thể xem hoặc xuất.");
    }

    private void Inspect(HoleConcentricityForm form, AssemblyDocument document, bool selectedOnly, HoleInspectionOptions options)
    {
        EnsureActive(document);
        if (selectedOnly && GetSelectionCount(document) is not (2 or 3))
            throw new InvalidOperationException("Hãy chọn đúng 2 hoặc 3 tấm cấp chi tiết trong Inventor hoặc chọn quét toàn Assembly.");

        var revision = _revision;
        var timing = Stopwatch.StartNew();
        long geometryMs;
        long matchingMs;
        form.SetBusy(true);
        try
        {
            HoleGeometryReadResult geometry;
            HoleInspectionResult result;
            var owner = new InventorWindowOwner(_application.MainFrameHWND);
            using (var monitor = new OperationProgressForm(Caption, owner))
            {
                monitor.Show(form);
                var stableMonitor = new InspectionMonitor(monitor, () => revision == _revision && !form.IsDisposed);
                geometry = HoleGeometryReader.Read(document, selectedOnly, stableMonitor);
                geometryMs = timing.ElapsedMilliseconds;
                var holes = geometry.Holes.Select(item => item.Hole).ToArray();
                var token = stableMonitor.CancellationToken;
                // Only the numeric snapshot crosses threads. Keep COM and the progress UI on the caller's STA.
                var matching = Task.Run(() => HoleMatcher.Inspect(holes, options, token), token);
                var pending = new Task[] { matching };
                while (Task.WaitAny(pending, 75) < 0)
                    stableMonitor.Report(new OperationProgress(0, 1, "Đang ghép các vị trí lỗ", "Phân tích kết quả"));
                result = matching.GetAwaiter().GetResult();
                matchingMs = timing.ElapsedMilliseconds - geometryMs;
                token.ThrowIfCancellationRequested();
                monitor.MarkCompleted();
            }

            EnsureActive(document);
            if (revision != _revision)
                throw new InvalidOperationException("Assembly đã thay đổi trong lúc quét. Hãy chạy kiểm tra lại.");
            DeleteHighlights();
            _geometry = geometry;
            _result = result;
            _lastOptions = options;
            _holesById = geometry.Holes.ToDictionary(item => item.Hole.Id);
            _positionsById = result.Positions.ToDictionary(position => position.Id);
            form.ShowResult(result, geometry.Warnings, options);
            Trace.TraceInformation($"Kiểm tra lỗ ({geometry.Holes.Count} lỗ, {result.Rows.Count} dòng): " +
                $"hình học {geometryMs} ms, ghép {matchingMs} ms, trình bày và dọn màu {timing.ElapsedMilliseconds - geometryMs - matchingMs} ms.");
        }
        catch (OperationCanceledException)
        {
            if (!form.IsDisposed)
                form.SetStatus("Đã dừng kiểm tra.");
        }
        finally
        {
            if (!form.IsDisposed)
                form.SetBusy(false);
        }
    }

    private void OpenInspectionView(HoleConcentricityForm form, AssemblyDocument document)
    {
        EnsureActive(document);
        var manager = document.ComponentDefinition.RepresentationsManager;
        var views = manager.DesignViewRepresentations;
        DesignViewRepresentation? target = null;
        var nameTaken = false;
        for (var index = 1; index <= views.Count; index++)
        {
            var view = views[index];
            if (!string.Equals(view.Name, InspectionViewName, StringComparison.OrdinalIgnoreCase))
                continue;
            nameTaken = true;
            if (view.AttributeSets.NameIsUsed[InspectionViewOwner])
                target = view;
            break;
        }

        if (target is null && nameTaken)
            throw new InvalidOperationException("Tên Design View KiemTraLo đã được dùng trong Assembly. Hãy đổi tên View đang có để tạo View riêng.");
        if (target is null && !document.IsModifiable)
            throw new InvalidOperationException("Assembly hiện không cho phép thêm Design View.");

        _changingDesignView = true;
        try
        {
            if (target is null)
            {
                target = views.Add(InspectionViewName, false);
                target.AttributeSets.Add(InspectionViewOwner, false).Add("Purpose", ValueTypeEnum.kStringType, "HoleInspectionView");
            }
            if (!string.Equals(manager.ActiveDesignViewRepresentation.Name, target.Name, StringComparison.OrdinalIgnoreCase))
                target.Activate();
        }
        finally
        {
            _changingDesignView = false;
        }

        form.SetStatus(_result is null
            ? "Đã mở Design View KiemTraLo. Bấm Chạy kiểm tra để xem kết quả."
            : "Đã mở Design View KiemTraLo. Có thể tìm từng cặp hoặc bấm Hiện màu để tô báo cáo.");
    }

    private void FocusPair(HoleConcentricityForm form, AssemblyDocument document, HoleMatchRow row)
    {
        EnsureActive(document);
        if (!_holesById.TryGetValue(row.First.Id, out var first))
            return;

        var status = row.Status;
        if (row.PositionId is { } id && _positionsById.TryGetValue(id, out var position)
            && ColorPriority(position.Status) > ColorPriority(status))
            status = position.Status;

        var firstFocus = _focusHighlight is null;
        var set = _focusHighlight ??= document.CreateHighlightSet();
        if (!firstFocus)
            set.Clear();
        SetColor(set, status, 1);
        var holes = row.Second is { } second && _holesById.TryGetValue(second.Id, out var secondGeometry)
            ? new[] { first, secondGeometry } : [first];
        var count = AddBatch(set, _application.TransientObjects, holes);
        form.SetStatus(count == holes.Length
            ? "Đã làm nổi bật lỗ của dòng đang xem."
            : $"Đã làm nổi bật {count}/{holes.Length} lỗ. Một số cạnh không hiển thị được.");
    }

    private void PaintAll(HoleConcentricityForm form, AssemblyDocument document)
    {
        EnsureActive(document);
        if (_result is null)
        {
            form.SetStatus("Chạy kiểm tra để hiển thị màu lỗ.");
            return;
        }

        if (_allColorsShown)
        {
            form.SetStatus("Màu của báo cáo đang hiển thị.");
            return;
        }

        var statuses = new Dictionary<int, HoleMatchStatus>();
        foreach (var row in _result.Rows)
        {
            Mark(row.First.Id, row.Status);
            if (row.Second is not null)
                Mark(row.Second.Id, row.Status);
        }
        foreach (var position in _result.Positions)
            foreach (var hole in position.Holes)
                Mark(hole.Id, position.Status);
        if (statuses.Count == 0)
        {
            form.SetStatus("Không tìm thấy vị trí lỗ có thể hiển thị màu.");
            return;
        }

        var elapsed = Stopwatch.StartNew();
        var lastReport = 0L;
        var revision = _revision;
        var painted = 0;
        var completed = 0;
        form.SetBusy(true);
        try
        {
            DeleteHighlights();
            var owner = new InventorWindowOwner(_application.MainFrameHWND);
            using var monitor = new OperationProgressForm("Tô màu báo cáo lỗ", owner);
            monitor.Show(form);
            var transient = _application.TransientObjects;
            foreach (var group in statuses.GroupBy(item => item.Value))
            {
                var set = document.CreateHighlightSet();
                _highlights.Add(set);
                SetColor(set, group.Key, 0.65);
                foreach (var batch in group.Select(item => _holesById[item.Key]).Chunk(HighlightBatchSize))
                {
                    monitor.CancellationToken.ThrowIfCancellationRequested();
                    painted += AddBatch(set, transient, batch);
                    completed += batch.Length;
                    if (elapsed.ElapsedMilliseconds - lastReport >= 120)
                    {
                        monitor.Report(new OperationProgress(completed, statuses.Count, string.Empty, "Đang tô màu lỗ"));
                        lastReport = elapsed.ElapsedMilliseconds;
                        EnsureActive(document);
                        if (revision != _revision)
                            throw new InvalidOperationException("Assembly đã thay đổi. Hãy chạy kiểm tra lại.");
                    }
                }
            }
            monitor.MarkCompleted();
            _allColorsShown = painted == statuses.Count;
            form.SetStatus(painted == statuses.Count
                ? $"Đã tô màu {painted} lỗ trên Assembly."
                : $"Đã tô màu {painted}/{statuses.Count} lỗ. Một số cạnh không hiển thị được.");
            Trace.TraceInformation($"Tô màu kiểm tra lỗ ({painted}/{statuses.Count}): {elapsed.ElapsedMilliseconds} ms.");
        }
        catch (OperationCanceledException)
        {
            DeleteHighlights();
            if (!form.IsDisposed)
                form.SetStatus("Đã dừng tô màu. Báo cáo vẫn có thể xem hoặc xuất.");
        }
        finally
        {
            if (!form.IsDisposed)
                form.SetBusy(false);
        }

        void Mark(int id, HoleMatchStatus status)
        {
            if (!statuses.TryGetValue(id, out var previous) || ColorPriority(status) > ColorPriority(previous))
                statuses[id] = status;
        }
    }

    private static int AddBatch(HighlightSet set, TransientObjects transient, IReadOnlyList<HoleGeometry> holes)
    {
        try
        {
            var entities = transient.CreateObjectCollection(Type.Missing);
            var available = 0;
            foreach (var hole in holes)
            {
                if (hole.HighlightEntities.Count > 0)
                    available++;
                foreach (var entity in hole.HighlightEntities)
                    entities.Add(entity);
            }
            if (available > 0)
                set.AddMultipleItems(entities);
            return available;
        }
        catch (COMException ex)
        {
            Trace.TraceWarning($"Inventor không tô được theo lô, thử từng cạnh: {ex.Message}");
            var painted = 0;
            foreach (var hole in holes)
            {
                var highlighted = false;
                foreach (var entity in hole.HighlightEntities)
                {
                    try
                    {
                        set.AddItem(entity);
                        highlighted = true;
                    }
                    catch (COMException edgeError)
                    {
                        Trace.TraceWarning($"Không thể tô màu lỗ {hole.Hole.Id}: {edgeError.Message}");
                    }
                }
                if (highlighted)
                    painted++;
            }
            return painted;
        }
    }

    private void SetColor(HighlightSet set, HoleMatchStatus status, double opacity)
    {
        var (r, g, b) = ColorFor(status);
        set.Color = _application.TransientObjects.CreateColor(r, g, b, opacity);
    }

    private void DeleteHighlights()
    {
        _allColorsShown = false;
        List<Exception> failures = [];
        if (_focusHighlight is not null)
        {
            try
            {
                _focusHighlight.Delete();
                _focusHighlight = null;
            }
            catch (COMException ex)
            {
                failures.Add(ex);
            }
        }
        for (var index = _highlights.Count - 1; index >= 0; index--)
        {
            try
            {
                _highlights[index].Delete();
                _highlights.RemoveAt(index);
            }
            catch (COMException ex)
            {
                failures.Add(ex);
            }
        }
        if (failures.Count > 0)
            throw new InvalidOperationException("Inventor chưa xóa được toàn bộ màu kiểm tra. Hãy thử lại.", new AggregateException(failures));
    }

    private static int ColorPriority(HoleMatchStatus status) => status switch
    {
        HoleMatchStatus.Aligned => 0,
        HoleMatchStatus.Offset => 1,
        HoleMatchStatus.Unmatched => 2,
        _ => 3
    };

    private static (byte Red, byte Green, byte Blue) ColorFor(HoleMatchStatus status) => status switch
    {
        HoleMatchStatus.Aligned => (24, 128, 75),
        HoleMatchStatus.Offset => (186, 91, 17),
        HoleMatchStatus.Unmatched => (187, 47, 58),
        _ => (89, 98, 123)
    };

    private static int GetSelectionCount(AssemblyDocument document)
    {
        var selection = document.SelectSet;
        var partCount = selection.Cast<object>().OfType<ComponentOccurrence>()
            .Count(occurrence => !occurrence.Suppressed && occurrence.DefinitionDocumentType == DocumentTypeEnum.kPartDocumentObject);
        return partCount == selection.Count ? partCount : 0;
    }

    private void UpdateSelection(HoleConcentricityForm form, AssemblyDocument document)
    {
        EnsureActive(document);
        form.SetSelectionCount(GetSelectionCount(document));
        form.SetDesignViewAvailable(true);
    }

    private void EnsureActive(AssemblyDocument document)
    {
        if (!SameDocument(document, _document) || !SameDocument(document, _application.ActiveDocument))
            throw new InvalidOperationException("Assembly đang mở đã thay đổi. Hãy mở lại cửa sổ kiểm tra lỗ.");
    }

    private static bool SameDocument(object? first, object? second)
    {
        if (first is null || second is null)
            return false;
        if (ReferenceEquals(first, second))
            return true;
        var firstIdentity = Marshal.GetIUnknownForObject(first);
        try
        {
            var secondIdentity = Marshal.GetIUnknownForObject(second);
            try { return firstIdentity == secondIdentity; }
            finally { Marshal.Release(secondIdentity); }
        }
        finally { Marshal.Release(firstIdentity); }
    }

    private void RunUiAction(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            Trace.TraceError($"{Caption}: {ex}");
            if (_form is { IsDisposed: false } form)
            {
                form.SetStatus(ex.Message);
                MessageBox.Show(form, ex.Message, Caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                MessageBox.Show(new InventorWindowOwner(_application.MainFrameHWND),
                    ex.Message, Caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private void SubscribeApplicationEvents()
    {
        if (_applicationEvents is null)
        {
            _applicationEvents = (ApplicationEventsSink_Event)_application.ApplicationEvents;
            _applicationEvents.OnActivateDocument += OnDocumentActivated;
            _applicationEvents.OnCloseDocument += OnDocumentClosing;
        }
        if (_modelStateEvents is null)
        {
            _modelStateEvents = (ModelStateEventsSink_Event)_application.ModelStateEvents;
            _modelStateEvents.OnActivateModelState += OnModelStateActivated;
        }
    }

    private void OnDocumentActivated(_Document document, EventTimingEnum timing, NameValueMap context, out HandlingCodeEnum handlingCode)
    {
        handlingCode = HandlingCodeEnum.kEventNotHandled;
        if (timing == EventTimingEnum.kAfter && _document is not null)
            RunLifecycleAction(() =>
            {
                if (!SameDocument(document, _document))
                    CloseSession();
            });
    }

    private void OnDocumentClosing(_Document document, string fileName, EventTimingEnum timing,
        NameValueMap context, out HandlingCodeEnum handlingCode)
    {
        handlingCode = HandlingCodeEnum.kEventNotHandled;
        if (timing == EventTimingEnum.kBefore && _document is not null)
            RunLifecycleAction(() =>
            {
                if (SameDocument(document, _document))
                    CloseSession();
            });
    }

    private void OnModelStateActivated(_Document document, ModelState state, EventTimingEnum timing,
        NameValueMap context, out HandlingCodeEnum handlingCode)
    {
        handlingCode = HandlingCodeEnum.kEventNotHandled;
        if (timing == EventTimingEnum.kAfter && _document is not null)
            RunLifecycleAction(() =>
            {
                if (SameDocument(document, _document))
                    InvalidateResults("Model State đã thay đổi. Hãy chạy kiểm tra lại.");
            });
    }

    private void OnAssemblyChanged(CommandTypesEnum reasons, EventTimingEnum timing, NameValueMap context,
        out HandlingCodeEnum handlingCode)
    {
        handlingCode = HandlingCodeEnum.kEventNotHandled;
        if (timing == EventTimingEnum.kAfter && !_changingDesignView && reasons != CommandTypesEnum.kViewRepSmudgeCmdType)
            RunLifecycleAction(() => InvalidateResults("Assembly đã thay đổi. Hãy chạy kiểm tra lại."));
    }

    private void InvalidateResults(string message)
    {
        _revision++;
        if (_result is not null)
        {
            _geometry = null;
            _result = null;
            _holesById = new Dictionary<int, HoleGeometry>();
            _positionsById = new Dictionary<int, BoltPosition>();
            _form?.ClearResult();
            _form?.SetStatus(message);
        }
        DeleteHighlights();
    }

    private void CloseSession()
    {
        RunLifecycleAction(() => InvalidateResults("Đã đóng phiên kiểm tra Assembly."));
        _highlights.Clear();
        _focusHighlight = null;
        if (_documentEvents is not null)
        {
            RunLifecycleAction(() => _documentEvents.OnChange -= OnAssemblyChanged);
            _documentEvents = null;
        }
        _document = null;
        _lastOptions = null;
        var form = _form;
        _form = null;
        if (form is { IsDisposed: false })
        {
            form.SetBusy(false);
            form.Close();
        }
    }

    private void RunLifecycleAction(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            Trace.TraceError($"{Caption}: {ex}");
            _form?.SetStatus($"Kiểm tra lỗ: {ex.Message}");
        }
    }

    private sealed class InspectionMonitor(OperationProgressForm progress, Func<bool> isCurrent) : IOperationMonitor
    {
        public CancellationToken CancellationToken { get; } = progress.CancellationToken;

        public void Report(OperationProgress update)
        {
            EnsureCurrent();
            progress.Report(update);
            EnsureCurrent();
        }

        private void EnsureCurrent()
        {
            if (!isCurrent())
                throw new InvalidOperationException("Assembly đã thay đổi trong lúc quét. Hãy chạy kiểm tra lại.");
        }
    }

    public void Dispose()
    {
        CloseSession();
        if (_applicationEvents is not null)
        {
            RunLifecycleAction(() => _applicationEvents.OnActivateDocument -= OnDocumentActivated);
            RunLifecycleAction(() => _applicationEvents.OnCloseDocument -= OnDocumentClosing);
            _applicationEvents = null;
        }
        if (_modelStateEvents is not null)
        {
            RunLifecycleAction(() => _modelStateEvents.OnActivateModelState -= OnModelStateActivated);
            _modelStateEvents = null;
        }
    }
}
