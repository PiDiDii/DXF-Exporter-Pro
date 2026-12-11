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
    private const string ModelStateName = "KiemTraLo";
    private const string ModelStateOwner = "DXFExporterPro_HoleInspection";
    private const string Caption = "Kiểm tra lỗ và đếm bu lông";
    private readonly InventorApplication _application = application;
    private readonly List<HighlightSet> _highlights = [];
    private ApplicationEventsSink_Event? _applicationEvents;
    private ModelStateEventsSink_Event? _modelStateEvents;
    private DocumentEventsSink_Event? _documentEvents;
    private AssemblyDocument? _document;
    private HoleConcentricityForm? _form;
    private HoleGeometryReadResult? _geometry;
    private HoleInspectionResult? _result;
    private (bool SelectedOnly, HoleInspectionOptions Options)? _lastScan;
    private bool _changingModelState;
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
        form.ModelStateRequested += () => RunUiAction(() => OpenInspectionState(form, document));
        form.ClearColorsRequested += () => RunUiAction(ClearColors);
        form.ShowColorsRequested += () => RunUiAction(() => Paint(form, document));
        form.FocusRequested += row => RunUiAction(() => Paint(form, document, row));

        UpdateSelection(form, document);
        if (_result is not null && _geometry is not null && _lastScan is { } scan)
        {
            form.SetInspectionOptions(scan.Options);
            form.ShowResult(_result, _geometry.Warnings, scan.Options);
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
        form.SetBusy(true);
        try
        {
            HoleGeometryReadResult geometry;
            HoleInspectionResult result;
            var owner = new InventorWindowOwner(_application.MainFrameHWND);
            using (var monitor = new OperationProgressForm(Caption, owner))
            {
                monitor.Show(form);
                geometry = HoleGeometryReader.Read(document, selectedOnly, monitor);
                var holes = geometry.Holes.Select(item => item.Hole).ToArray();
                var token = monitor.CancellationToken;
                // Only the numeric snapshot crosses threads. Keep COM and the progress UI on the caller's STA.
                var matching = Task.Run(() => HoleMatcher.Inspect(holes, options, token), token);
                var pending = new Task[] { matching };
                while (Task.WaitAny(pending, 75) < 0)
                    monitor.Report(new OperationProgress(0, 1, "Đang ghép các vị trí lỗ", "Phân tích kết quả"));
                result = matching.GetAwaiter().GetResult();
                monitor.CancellationToken.ThrowIfCancellationRequested();
                monitor.MarkCompleted();
            }

            EnsureActive(document);
            if (revision != _revision)
                throw new InvalidOperationException("Assembly đã thay đổi trong lúc quét. Hãy chạy kiểm tra lại.");
            DeleteHighlights();
            _geometry = geometry;
            _result = result;
            _lastScan = (selectedOnly, options);
            form.ShowResult(result, geometry.Warnings, options);
            Paint(form, document);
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

    private void OpenInspectionState(HoleConcentricityForm form, AssemblyDocument document)
    {
        EnsureActive(document);
        var definition = document.ComponentDefinition;
        if (definition.IsiAssemblyFactory || definition.IsiAssemblyMember)
            throw new InvalidOperationException("iAssembly hiện không hỗ trợ Model State kiểm tra.");

        var states = definition.ModelStates;
        var active = states.ActiveModelState;
        if (active.ModelStateType == ModelStateTypeEnum.kSubstituteModelStateType)
            throw new InvalidOperationException("Hãy mở Model State có đầy đủ chi tiết trước khi tạo trạng thái kiểm tra.");
        if (IsInspectionState(active) && IsOwnedState(active))
        {
            Paint(form, document);
            return;
        }

        ModelState? target = null;
        for (var index = 1; index <= states.Count; index++)
        {
            var state = states[index];
            if (IsInspectionState(state))
            {
                target = state;
                break;
            }
        }

        if (target is null && !document.IsModifiable)
            throw new InvalidOperationException("Assembly hiện không cho phép thêm Model State.");
        if (target?.ModelStateType == ModelStateTypeEnum.kSubstituteModelStateType)
            throw new InvalidOperationException("Tên KiemTraLo đang được dùng cho một Model State thay thế.");
        if (target is not null && !IsOwnedState(target))
            throw new InvalidOperationException("Tên KiemTraLo đã được dùng trong Assembly. Hãy đổi tên trạng thái hiện có để add-in tạo trạng thái kiểm tra riêng.");

        var previous = _lastScan;
        DeleteHighlights();
        _changingModelState = true;
        try
        {
            if (target is null)
            {
                target = active.Copy(ModelStateName);
                target.AttributeSets.Add(ModelStateOwner, false).Add("Purpose", ValueTypeEnum.kStringType, "HoleInspection");
            }
            target.Activate();
        }
        finally
        {
            _changingModelState = false;
            InvalidateResults("Model State đã thay đổi. Hãy kiểm tra lại hình học trong trạng thái đang mở.");
        }

        UpdateSelection(form, document);
        if (previous is { SelectedOnly: false } && form.TryGetInspectionOptions(out var options))
            Inspect(form, document, false, options);
        else
            form.SetStatus("Đã mở Model State KiemTraLo. Chọn lại các tấm nếu cần, rồi bấm Chạy kiểm tra.");
    }

    private void Paint(HoleConcentricityForm form, AssemblyDocument document, HoleMatchRow? focus = null)
    {
        EnsureActive(document);
        if (_geometry is null || _result is null)
        {
            form.SetStatus("Chạy kiểm tra để hiển thị màu lỗ.");
            return;
        }

        var statuses = new Dictionary<int, HoleMatchStatus>();
        void Mark(InspectionHole hole, HoleMatchStatus value)
        {
            if (!statuses.TryGetValue(hole.Id, out var current) || ColorPriority(value) > ColorPriority(current))
                statuses[hole.Id] = value;
        }

        if (focus is not null)
        {
            var status = focus.Status;
            if (focus.PositionId is { } id
                && _result.Positions.FirstOrDefault(position => position.Id == id) is { } position
                && ColorPriority(position.Status) > ColorPriority(status))
                status = position.Status;
            Mark(focus.First, status);
            if (focus.Second is not null)
                Mark(focus.Second, status);
        }
        else
        {
            foreach (var row in _result.Rows)
            {
                Mark(row.First, row.Status);
                if (row.Second is not null)
                    Mark(row.Second, row.Status);
            }
            foreach (var position in _result.Positions)
                foreach (var hole in position.Holes)
                    Mark(hole, position.Status);
        }

        DeleteHighlights();
        var failures = 0;
        var painted = 0;
        foreach (var group in _geometry.Holes.Where(item => statuses.ContainsKey(item.Hole.Id))
            .GroupBy(item => statuses[item.Hole.Id]))
        {
            var set = document.CreateHighlightSet();
            _highlights.Add(set);
            var (r, g, b) = ColorFor(group.Key);
            set.Color = _application.TransientObjects.CreateColor(r, g, b, 1);
            foreach (var hole in group)
            {
                var highlighted = false;
                foreach (var entity in hole.HighlightEntities)
                {
                    try
                    {
                        set.AddItem(entity);
                        highlighted = true;
                    }
                    catch (COMException ex)
                    {
                        failures++;
                        Trace.TraceWarning($"Không thể tô màu lỗ {hole.Hole.Id}: {ex.Message}");
                    }
                }
                if (highlighted)
                    painted++;
            }
        }

        if (statuses.Count == 0)
            form.SetStatus("Không tìm thấy vị trí lỗ có thể hiển thị màu.");
        else if (painted < statuses.Count || failures > 0)
            form.SetStatus($"Đã tô màu {painted}/{statuses.Count} lỗ. Một số mặt hoặc cạnh không tô được trong Inventor.");
        else
            form.SetStatus(focus is null ? $"Đã tô màu {painted} lỗ trên Assembly." : "Đã làm nổi bật lỗ của dòng đang xem.");
    }

    private void DeleteHighlights()
    {
        List<Exception> failures = [];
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

    private static bool IsInspectionState(ModelState state) =>
        string.Equals(state.Name, ModelStateName, StringComparison.OrdinalIgnoreCase);

    private static bool IsOwnedState(ModelState state) => state.AttributeSets.NameIsUsed[ModelStateOwner];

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
        var definition = document.ComponentDefinition;
        form.SetModelStateAvailable(!definition.IsiAssemblyFactory && !definition.IsiAssemblyMember);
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
        if (timing == EventTimingEnum.kAfter && !_changingModelState && _document is not null)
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
        if (timing == EventTimingEnum.kAfter && !_changingModelState && _document is not null)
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
        if (timing == EventTimingEnum.kAfter && !_changingModelState)
            RunLifecycleAction(() => InvalidateResults("Assembly đã thay đổi. Hãy chạy kiểm tra lại."));
    }

    private void InvalidateResults(string message)
    {
        _revision++;
        if (_result is not null)
        {
            _geometry = null;
            _result = null;
            _form?.ClearResult();
            _form?.SetStatus(message);
        }
        DeleteHighlights();
    }

    private void CloseSession()
    {
        RunLifecycleAction(() => InvalidateResults("Đã đóng phiên kiểm tra Assembly."));
        _highlights.Clear();
        if (_documentEvents is not null)
        {
            RunLifecycleAction(() => _documentEvents.OnChange -= OnAssemblyChanged);
            _documentEvents = null;
        }
        _document = null;
        _lastScan = null;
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
