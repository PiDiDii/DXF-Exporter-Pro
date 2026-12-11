using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using InventorDxfExporter.Core;

namespace InventorDxfExporter.UI.Forms;

public sealed class HoleConcentricityForm : Form
{
    private readonly bool _previewMode;
    private readonly ComboBox _scope = CreatePicker("Phạm vi kiểm tra", 178);
    private readonly ComboBox _filter = CreatePicker("Lọc kết quả theo trạng thái", 174);
    private readonly TextBox _tolerance = CreateThresholdInput("Dung sai đồng tâm (mm)");
    private readonly TextBox _search = CreateThresholdInput("Lệch ngang tối đa (mm)");
    private readonly TextBox _axial = CreateThresholdInput("Khoảng cách dọc trục tối đa (mm)");
    private readonly Label _thresholdStatus = UiStyles.CreateMutedLabel(string.Empty);
    private readonly Label _selection = UiStyles.CreateMutedLabel(string.Empty);
    private readonly Label _platePairs = CreateMetricValue();
    private readonly Label _plateTriples = CreateMetricValue();
    private readonly Label _bolts = CreateMetricValue();
    private readonly Label _aligned = CreateMetricValue();
    private readonly Label _offset = CreateMetricValue();
    private readonly Label _status = new()
    {
        AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = UiStyles.MutedText, Margin = new Padding(2, 4, 2, 2)
    };

    private readonly Button _run = UiStyles.CreateButton("Chạy kiểm tra", primary: true);
    private readonly Button _focus = UiStyles.CreateButton("Tìm lỗ trên mô hình");
    private readonly Button _modelState = UiStyles.CreateButton("Tạo / mở Model State");
    private readonly Button _showColors = UiStyles.CreateButton("Hiện màu");
    private readonly Button _clearColors = UiStyles.CreateButton("Xóa màu kiểm tra");
    private readonly Button _export = UiStyles.CreateButton("Xuất CSV");
    private readonly Button _close = UiStyles.CreateButton("Đóng");
    private readonly DataGridView _groups = CreateGrid("Bảng tổng hợp cụm ghép");
    private readonly DataGridView _pairs = CreateGrid("Bảng chi tiết vị trí lỗ");
    private readonly TabControl _report = new() { Dock = DockStyle.Fill };
    private readonly TabPage _groupTab = new("Tổng hợp");
    private readonly TabPage _pairTab = new("Chi tiết lỗ");
    private readonly TabPage _warningTab = new("Cảnh báo");
    private readonly TextBox _warnings = new()
    {
        AccessibleName = "Cảnh báo khi đọc hình học", Dock = DockStyle.Fill,
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = UiStyles.Surface
    };

    private HoleInspectionResult? _result;
    private HoleInspectionOptions? _appliedOptions;
    private IReadOnlyList<JointSummary> _summaries = [];
    private IReadOnlyDictionary<int, int> _groupByPosition = new Dictionary<int, int>();
    private IReadOnlyDictionary<int, BoltPosition> _positionById = new Dictionary<int, BoltPosition>();
    private IReadOnlyList<string> _warningMessages = [];
    private int _selectedCount;
    private bool _scopeInitialized;
    private bool _modelStateAvailable;
    private bool _busy;

    public event Action<bool, HoleInspectionOptions>? InspectionRequested;
    public event Action? ModelStateRequested;
    public event Action? ShowColorsRequested;
    public event Action? ClearColorsRequested;
    public event Action<HoleMatchRow>? FocusRequested;

    public HoleConcentricityForm() : this(previewMode: false) { }

    internal HoleConcentricityForm(bool previewMode)
    {
        _previewMode = previewMode;
        Text = "Kiểm tra lỗ và đếm bu lông";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(1100, 665);
        MinimumSize = new Size(800, 565);
        ShowInTaskbar = false;
        UiStyles.Initialize(this);

        _scope.Items.AddRange(["Toàn Assembly", "Các tấm đang chọn"]);
        _scope.SelectedIndex = 0;
        _filter.Items.AddRange(new object[] { "Tất cả trạng thái" }.Concat(
            Enum.GetValues<HoleMatchStatus>().Select(StatusText)).ToArray());
        _filter.SelectedIndex = 0;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(14, 4, 14, 8)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.Controls.Add(UiStyles.CreateHeader(Text, "Tìm các cặp lỗ tương ứng trên tấm và tổng hợp vị trí bu lông."), 0, 0);
        layout.Controls.Add(CreateBar(UiStyles.CreateFieldLabel("Phạm vi"), _scope, _run, _selection), 0, 1);
        layout.Controls.Add(BuildThresholds(), 0, 2);
        layout.Controls.Add(BuildMetrics(), 0, 3);
        layout.Controls.Add(BuildReport(), 0, 4);
        layout.Controls.Add(CreateBar(_modelState, _showColors, _clearColors, _export, _close), 0, 5);
        layout.Controls.Add(_status, 0, 6);
        Controls.Add(layout);

        _scope.SelectedIndexChanged += (_, _) => RefreshActions();
        SetInspectionOptions(new HoleInspectionOptions());
        foreach (var input in new[] { _tolerance, _search, _axial })
            input.TextChanged += (_, _) => RefreshActions();
        _filter.SelectedIndexChanged += (_, _) => RefreshPairs();
        _pairs.SelectionChanged += (_, _) => RefreshActions();
        _run.Click += (_, _) =>
        {
            if (TryGetInspectionOptions(out var options))
                InspectionRequested?.Invoke(_scope.SelectedIndex == 1, options);
        };
        _modelState.Click += (_, _) => ModelStateRequested?.Invoke();
        _showColors.Click += (_, _) => ShowColorsRequested?.Invoke();
        _clearColors.Click += (_, _) => ClearColorsRequested?.Invoke();
        _focus.Click += (_, _) => FocusPair(_pairs.CurrentRow);
        _pairs.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
                FocusPair(_pairs.Rows[e.RowIndex]);
        };
        _export.Click += (_, _) => ExportCsv();
        _close.Click += (_, _) => Close();
        CancelButton = _close;
        FormClosing += (_, e) =>
        {
            if (_busy && e.CloseReason == CloseReason.UserClosing)
                e.Cancel = true;
        };
        SetStatus("Chọn phạm vi, chỉnh ngưỡng nếu cần, rồi bấm Chạy kiểm tra.");
        RefreshActions();
    }

    public void SetSelectionCount(int count)
    {
        _selectedCount = count;
        if (!_scopeInitialized)
        {
            _scopeInitialized = true;
            _scope.SelectedIndex = count is 2 or 3 ? 1 : 0;
        }
        RefreshActions();
    }

    public void SetModelStateAvailable(bool available)
    {
        _modelStateAvailable = available;
        RefreshActions();
    }

    public void SetStatus(string text) => _status.Text = text;

    public void SetBusy(bool busy)
    {
        _busy = busy;
        UseWaitCursor = busy;
        RefreshActions();
    }

    internal void SetInspectionOptions(HoleInspectionOptions options)
    {
        const string format = "0.############################";
        var culture = CultureInfo.CurrentCulture;
        _tolerance.Text = options.ToleranceMm.ToString(format, culture);
        _search.Text = options.SearchMm.ToString(format, culture);
        _axial.Text = options.AxialLimitMm.ToString(format, culture);
    }

    internal bool TryGetInspectionOptions(out HoleInspectionOptions options) =>
        ReadInspectionOptions(out options) is null;

    public void ShowResult(HoleInspectionResult result, IReadOnlyList<string> warnings, HoleInspectionOptions? options = null)
    {
        _result = result;
        _appliedOptions = options ?? new HoleInspectionOptions();
        _warningMessages = warnings;
        _summaries = result.Positions
            .GroupBy(position => string.Join("\0", position.Holes.Select(hole => hole.PlateId)
                .OrderBy(id => id, StringComparer.Ordinal)))
            .Select((positions, index) => new JointSummary(
                index + 1,
                string.Join(" + ", positions.First().Holes.Select(hole => hole.PlateName)),
                positions.First().Holes.Count,
                positions.Count(),
                positions.Count(position => position.Status == HoleMatchStatus.Aligned),
                positions.Count(position => position.Status == HoleMatchStatus.Offset),
                positions.Max(position => position.MaxOffsetMm),
                positions.Select(position => position.Id).ToArray()))
            .ToArray();
        _groupByPosition = _summaries.SelectMany(group => group.PositionIds.Select(id => (id, group.Id)))
            .ToDictionary(entry => entry.id, entry => entry.Id);
        _positionById = result.Positions.ToDictionary(position => position.Id);

        _platePairs.Text = Count(_summaries.Count(group => group.PlateCount == 2));
        _plateTriples.Text = Count(_summaries.Count(group => group.PlateCount == 3));
        _bolts.Text = Count(result.Positions.Count);
        _aligned.Text = Count(_summaries.Sum(group => group.Aligned));
        _offset.Text = Count(_summaries.Sum(group => group.Offset));

        _groups.Rows.Clear();
        foreach (var group in _summaries)
            _groups.Rows.Add(GroupCode(group.Id), group.Plates, group.PlateCount,
                group.Positions, group.Aligned, group.Offset, Measure(group.MaxOffsetMm));

        _filter.SelectedIndex = 0;
        RefreshPairs();
        _pairTab.Text = result.Rows.Count == 0 ? "Chi tiết lỗ" : $"Chi tiết lỗ ({Count(result.Rows.Count)})";
        _warningTab.Text = warnings.Count == 0 ? "Cảnh báo" : $"Cảnh báo ({Count(warnings.Count)})";
        _warnings.Text = warnings.Count == 0 ? "Không có cảnh báo hình học." : string.Join(Environment.NewLine, warnings);
        _report.SelectedTab = _summaries.Count == 0 ? _pairTab : _groupTab;
        var unmatched = result.Rows.Count(row => row.Status == HoleMatchStatus.Unmatched);
        var ambiguous = result.Rows.Count(row => row.Status == HoleMatchStatus.Ambiguous);
        SetStatus(result.Rows.Count == 0
            ? "Không tìm thấy lỗ tròn xuyên trong phạm vi đã chọn."
            : $"{Count(unmatched)} lỗ không có đối ứng · {Count(ambiguous)} dòng cần xác nhận");
        RefreshActions();
    }

    public void ClearResult()
    {
        ShowResult(new HoleInspectionResult([], []), []);
        _result = null;
        _appliedOptions = null;
        _platePairs.Text = _plateTriples.Text = _bolts.Text = _aligned.Text = _offset.Text = "—";
        _report.SelectedTab = _groupTab;
        RefreshActions();
    }

    private void RefreshPairs()
    {
        _pairs.SuspendLayout();
        try
        {
            _pairs.Rows.Clear();
            if (_result is null)
                return;

            var filter = _filter.SelectedIndex > 0 ? (HoleMatchStatus?)(_filter.SelectedIndex - 1) : null;
            foreach (var pair in _result.Rows)
            {
                var position = GetPosition(pair);
                var status = position?.Status ?? pair.Status;
                if (filter is not null && status != filter.Value)
                    continue;
                var description = status == pair.Status ? StatusText(pair.Status) : "Đạt cặp, lệch vị trí";
                var index = _pairs.Rows.Add(GroupCodeFor(pair.PositionId), PositionCode(pair.PositionId),
                    pair.First.PlateName, pair.Second?.PlateName ?? string.Empty, Diameters(pair), Measure(pair.OffsetMm),
                    Measure(pair.AxialMm), description);
                var row = _pairs.Rows[index];
                row.Tag = pair;
                row.Cells[^1].Style.ForeColor = StatusColor(status);
                row.Cells[^1].Style.SelectionForeColor = StatusColor(status);
                row.Cells[^1].Style.Font = UiStyles.SemiboldFont;
                if (position is not null)
                    row.Cells[^1].ToolTipText =
                        $"{description}. Lệch lớn nhất trong vị trí {Measure(position.MaxOffsetMm)} mm.";
            }
        }
        finally
        {
            _pairs.ResumeLayout();
            RefreshActions();
        }
    }

    private void RefreshActions()
    {
        var hasResult = _result is not null;
        var hasRows = _result?.Rows.Count > 0;
        var thresholdError = ReadInspectionOptions(out var enteredOptions);
        _thresholdStatus.ForeColor = thresholdError is null ? UiStyles.MutedText : StatusColor(HoleMatchStatus.Unmatched);
        _thresholdStatus.Text = thresholdError ?? (_appliedOptions is { } applied
            ? $"Báo cáo dùng {FormatThresholds(applied)}." +
                (enteredOptions == applied ? "" : " Bấm Chạy kiểm tra để áp dụng ngưỡng mới.")
            : "");
        _thresholdStatus.Visible = _thresholdStatus.Text.Length > 0;
        _tolerance.Enabled = _search.Enabled = _axial.Enabled = !_busy;
        _scope.Enabled = !_busy;
        var validScope = _scope.SelectedIndex == 0 || _selectedCount is 2 or 3;
        _selection.Text = !validScope ? "Chọn 2 hoặc 3 tấm trong Inventor"
            : _selectedCount == 0 ? string.Empty : $"Đã chọn {_selectedCount} tấm trong Inventor";
        _run.Enabled = !_busy && validScope && thresholdError is null;
        _filter.Enabled = !_busy && hasRows;
        _modelState.Enabled = !_busy && _modelStateAvailable;
        _showColors.Enabled = !_busy && hasRows;
        _clearColors.Enabled = !_busy;
        _focus.Enabled = !_busy && _pairs.CurrentRow?.Tag is HoleMatchRow;
        _export.Enabled = !_busy && !_previewMode && hasResult;
        _close.Enabled = !_busy;
    }

    private void FocusPair(DataGridViewRow? row)
    {
        if (!_busy && row?.Tag is HoleMatchRow pair)
            FocusRequested?.Invoke(pair);
    }

    private string? ReadInspectionOptions(out HoleInspectionOptions options)
    {
        options = null!;
        if (!ReadNonnegative(_tolerance, out var tolerance))
            return "Dung sai đồng tâm phải là số lớn hơn hoặc bằng 0.";
        if (!ReadNonnegative(_search, out var search) || search < tolerance)
            return "Lệch ngang tối đa phải là số lớn hơn hoặc bằng dung sai đồng tâm.";
        if (!ReadNonnegative(_axial, out var axial))
            return "Khoảng cách dọc trục tối đa phải là số lớn hơn hoặc bằng 0.";
        options = new HoleInspectionOptions((double)tolerance, (double)search, (double)axial);
        return null;

        static bool ReadNonnegative(TextBox input, out decimal value) =>
            (UiNumberParser.TryParseDecimal(input.Text, CultureInfo.CurrentCulture, out value)
                || UiNumberParser.TryParseDecimal(input.Text, CultureInfo.GetCultureInfo("vi-VN"), out value))
            && value >= 0;
    }

    private Control BuildThresholds()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3, RowCount = 2, Margin = Padding.Empty
        };
        for (var index = 0; index < layout.ColumnCount; index++)
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / layout.ColumnCount));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(CreateThresholdField(_tolerance), 0, 0);
        layout.Controls.Add(CreateThresholdField(_search), 1, 0);
        layout.Controls.Add(CreateThresholdField(_axial), 2, 0);
        layout.Controls.Add(_thresholdStatus, 0, 1);
        layout.SetColumnSpan(_thresholdStatus, 3);
        return layout;
    }

    private static Control CreateThresholdField(TextBox input) =>
        CreateBar(UiStyles.CreateFieldLabel(input.AccessibleName!), input);

    private static TextBox CreateThresholdInput(string label) => new()
    {
        AccessibleName = label, Width = 72, TextAlign = HorizontalAlignment.Right
    };

    private Control BuildMetrics()
    {
        var metrics = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, BackColor = UiStyles.Surface,
            Padding = new Padding(6, 0, 6, 0), Margin = new Padding(0, 4, 0, 4)
        };
        for (var i = 0; i < metrics.ColumnCount; i++)
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
        metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        AddMetric(0, "Cụm ghép 2 tấm", _platePairs);
        AddMetric(1, "Cụm ghép 3 tấm", _plateTriples);
        AddMetric(2, "Bu lông dự kiến", _bolts);
        AddMetric(3, "Vị trí đạt", _aligned);
        AddMetric(4, "Vị trí lệch", _offset);
        return metrics;

        void AddMetric(int column, string label, Label value)
        {
            var card = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(4, 3, 2, 3)
            };
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
            card.Controls.Add(new Label
            {
                Text = label, Dock = DockStyle.Fill, ForeColor = UiStyles.MutedText,
                TextAlign = ContentAlignment.BottomLeft, AutoEllipsis = true, Margin = Padding.Empty
            }, 0, 0);
            value.AccessibleName = label;
            card.Controls.Add(value, 0, 1);
            metrics.Controls.Add(card, column, 0);
        }
    }

    private Control BuildReport()
    {
        AddColumn(_groups, "Cụm", 75, 10);
        AddColumn(_groups, "Các tấm", 220, 48);
        AddColumn(_groups, "Số tấm", 72, 9);
        AddColumn(_groups, "Vị trí bu lông", 94, 12);
        AddColumn(_groups, "Đạt", 70, 10);
        AddColumn(_groups, "Lệch", 70, 10);
        AddColumn(_groups, "Lệch nhất (mm)", 105, 13);
        _groupTab.Controls.Add(_groups);

        AddColumn(_pairs, "Mã cụm", 62, 7);
        AddColumn(_pairs, "Mã vị trí", 67, 8);
        AddColumn(_pairs, "Tấm A", 90, 17);
        AddColumn(_pairs, "Tấm B", 90, 17);
        AddColumn(_pairs, "Ø A / B (mm)", 86, 11);
        AddColumn(_pairs, "Lệch ngang (mm)", 106, 13);
        AddColumn(_pairs, "Dọc trục (mm)", 97, 13);
        AddColumn(_pairs, "Trạng thái", 126, 21);
        var details = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        details.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        details.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        details.Controls.Add(CreateBar(UiStyles.CreateFieldLabel("Trạng thái"), _filter, _focus), 0, 0);
        details.Controls.Add(_pairs, 0, 1);
        _pairTab.Controls.Add(details);
        _warningTab.Controls.Add(_warnings);
        _report.TabPages.AddRange([_groupTab, _pairTab, _warningTab]);
        return _report;
    }

    private void ExportCsv()
    {
        if (_result is not { } result)
            return;

        using var dialog = new SaveFileDialog
        {
            Filter = "Báo cáo CSV (*.csv)|*.csv", DefaultExt = "csv",
            FileName = "BaoCaoKiemTraLo.csv", AddExtension = true, OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            WriteCsv(dialog.FileName, result);
            SetStatus($"Đã xuất báo cáo {Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Không thể ghi báo cáo. {ex.Message}", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void WriteCsv(string path, HoleInspectionResult result)
    {
        var culture = CultureInfo.CurrentCulture;
        var separator = culture.NumberFormat.NumberDecimalSeparator == "," ? ";" : culture.TextInfo.ListSeparator;
        using var writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Write("Loại", "Mã cụm", "Bộ tấm", "Số tấm", "Vị trí bu lông", "Đạt", "Lệch",
            "Mã vị trí", "Tấm A", "Tấm B", "Ø A (mm)", "Ø B (mm)", "Lệch ngang (mm)", "Dọc trục (mm)",
            "Trạng thái cặp hoặc cảnh báo", "Lệch lớn nhất (mm)", "Trạng thái vị trí");
        if (_appliedOptions is { } options)
            Write("Ngưỡng đã dùng", "", "", "", "", "", "", "", "", "", "", "", "", "", FormatThresholds(options));
        foreach (var group in _summaries)
            Write("Tổng hợp", GroupCode(group.Id), ExcelText(group.Plates),
                Integer(group.PlateCount), Integer(group.Positions), Integer(group.Aligned), Integer(group.Offset),
                "", "", "", "", "", "", "", "", Number(group.MaxOffsetMm));

        foreach (var pair in result.Rows)
        {
            var position = GetPosition(pair);
            Write("Chi tiết", GroupCodeFor(pair.PositionId), "", "", "", "", "", PositionCode(pair.PositionId, string.Empty),
                ExcelText(pair.First.PlateName), ExcelText(pair.Second?.PlateName),
                Number(pair.First.DiameterMm), Number(pair.Second?.DiameterMm),
                Number(pair.OffsetMm), Number(pair.AxialMm), StatusText(pair.Status),
                Number(position?.MaxOffsetMm), position is null ? string.Empty : StatusText(position.Status));
        }

        foreach (var warning in _warningMessages)
            Write("Cảnh báo", "", "", "", "", "", "", "", "", "", "", "", "", "", ExcelText(warning));

        void Write(params string[] fields)
        {
            var cells = Enumerable.Range(0, 17).Select(index =>
                index < fields.Length ? $"\"{fields[index].Replace("\"", "\"\"")}\"" : "\"\"");
            writer.WriteLine(string.Join(separator, cells));
        }

        string Integer(int value) => value.ToString(culture);
        string Number(double? value) => value?.ToString("0.######", culture) ?? string.Empty;

        static string ExcelText(string? value) =>
            value?.TrimStart() is [char first, ..] && first is '=' or '+' or '-' or '@'
                ? "'" + value : value ?? string.Empty;
    }

    private static FlowLayoutPanel CreateBar(params Control[] controls)
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true, Margin = Padding.Empty, Padding = new Padding(0, 3, 0, 2)
        };
        foreach (var control in controls)
        {
            control.Anchor = AnchorStyles.Left;
            control.Margin = new Padding(0, 3, 13, 3);
            bar.Controls.Add(control);
        }
        return bar;
    }

    private static ComboBox CreatePicker(string name, int width) => new()
    {
        AccessibleName = name, Width = width, DropDownStyle = ComboBoxStyle.DropDownList
    };

    private static Label CreateMetricValue() => new()
    {
        Text = "—", Dock = DockStyle.Fill, Font = UiStyles.TitleFont, ForeColor = UiStyles.Accent,
        TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty
    };

    private static DataGridView CreateGrid(string name)
    {
        var grid = new DataGridView
        {
            AccessibleName = name, Dock = DockStyle.Fill, ReadOnly = true, MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        UiStyles.StyleGrid(grid);
        return grid;
    }

    private static void AddColumn(DataGridView grid, string title, int minimumWidth, float fillWeight) =>
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title, MinimumWidth = minimumWidth, FillWeight = fillWeight,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });

    private static string Count(int value) => value.ToString("N0", CultureInfo.CurrentCulture);
    private static string GroupCode(int value) => $"C{value:00}";
    private string GroupCodeFor(int? position) => position is { } id && _groupByPosition.TryGetValue(id, out var group)
        ? GroupCode(group) : string.Empty;
    private BoltPosition? GetPosition(HoleMatchRow pair) => pair.PositionId is { } id
        ? _positionById.GetValueOrDefault(id) : null;
    private static string PositionCode(int? value, string missing = "—") => value is { } id ? $"V{id:000}" : missing;
    private static string Measure(double? value) => value?.ToString("0.######", CultureInfo.CurrentCulture) ?? "—";
    private static string FormatThresholds(HoleInspectionOptions options) =>
        string.Format(CultureInfo.CurrentCulture, "đồng tâm {0} mm · lệch ngang {1} mm · dọc trục {2} mm",
            options.ToleranceMm, options.SearchMm, options.AxialLimitMm);
    private static string Diameters(HoleMatchRow pair) => $"{Measure(pair.First.DiameterMm)} / {Measure(pair.Second?.DiameterMm)}";

    private static string StatusText(HoleMatchStatus status) => status switch
    {
        HoleMatchStatus.Aligned => "Đạt đồng tâm",
        HoleMatchStatus.Offset => "Lệch lỗ",
        HoleMatchStatus.Unmatched => "Không trùng lỗ",
        _ => "Cần xác nhận"
    };

    private static Color StatusColor(HoleMatchStatus status) => status switch
    {
        HoleMatchStatus.Aligned => Color.FromArgb(24, 128, 75),
        HoleMatchStatus.Offset => Color.FromArgb(186, 91, 17),
        HoleMatchStatus.Unmatched => Color.FromArgb(187, 47, 58),
        _ => Color.FromArgb(89, 98, 123)
    };

    private sealed record JointSummary(int Id, string Plates, int PlateCount, int Positions, int Aligned, int Offset,
        double MaxOffsetMm,
        IReadOnlyList<int> PositionIds);
}
