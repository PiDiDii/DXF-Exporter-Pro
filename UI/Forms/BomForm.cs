using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using System.Drawing;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

internal sealed class BomForm : Form
{
    private readonly BomExportSettings _settings;
    private readonly string _projectName;
    private readonly Action<BomExportSettings>? _saveSettings;
    private readonly TextBox _template = CreatePathField("Tệp Excel mẫu");
    private readonly TextBox _folder = CreatePathField("Thư mục lưu");
    private readonly Label _filename = new()
    {
        Dock = DockStyle.Fill, AutoEllipsis = true, Font = UiStyles.SemiboldFont,
        ForeColor = UiStyles.Accent, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false
    };
    private readonly TabControl _tabs = new()
    {
        Dock = DockStyle.Fill, Margin = new Padding(16, 12, 16, 12), Padding = new Point(16, 6)
    };
    private readonly BomSelectionPanel _list = new() { Dock = DockStyle.Fill };
    private readonly BomExcelSettingsPanel _excel;
    private readonly TextBox _order = CreatePathField("Tên đơn hàng (Project)");
    private readonly TextBox _count = new() { AccessibleName = "Số tủ (Stock Number)", Width = 92, Anchor = AnchorStyles.Left };
    private readonly Button _apply = UiStyles.CreateButton("Áp dụng công đoạn");
    private readonly CheckBox _split = new() { Text = "Tách theo công đoạn", AutoSize = true };
    private readonly CheckBox _material = new() { Text = "Vật liệu", AutoSize = true, Enabled = false };
    private readonly CheckBox _thickness = new() { Text = "Độ dày", AutoSize = true, Enabled = false };
    private readonly TableLayoutPanel _assemblyBar = CreateBar(4, Padding.Empty);
    private readonly FlowLayoutPanel _modes = new()
    {
        AutoSize = true, WrapContents = false, Margin = Padding.Empty, Anchor = AnchorStyles.Left
    };
    private BomStages? _stages;
    private string _baseline = "";
    private Action<string>? _applyAssignments;
    private readonly Button _sizes = UiStyles.CreateButton("Xem kích thước");
    private readonly Button _export = UiStyles.CreateButton("Xuất BOM", primary: true);
    private readonly LinkLabel _warnings = new()
    {
        AutoSize = true, Anchor = AnchorStyles.Right, LinkColor = Color.FromArgb(148, 80, 6),
        Font = UiStyles.SemiboldFont, Visible = false, Margin = new Padding(8, 0, 12, 0)
    };
    private string[] _messages = [];

    internal BomForm(BomExportSettings settings, string projectName, Action<BomExportSettings>? saveSettings)
    {
        _settings = settings;
        _projectName = projectName;
        _saveSettings = saveSettings;
        UiStyles.Initialize(this);
        Text = "Xuất BOM";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        ClientSize = new Size(1170, 785);
        MinimumSize = new Size(970, 665);

        _template.Text = settings.TemplatePath;
        _folder.Text = settings.OutputDirectory;
        _excel = new BomExcelSettingsPanel(settings);
        _list.SelectionChanged += (_, _) => UpdateActions();
        _list.StagesChanged += (_, _) =>
        {
            HasDraft = _stages is not null && _baseline != _stages.Serialize();
            UpdateActions();
        };
        _apply.Click += (_, _) => ApplyStages();
        _split.CheckedChanged += (_, _) =>
        {
            _material.Enabled = _thickness.Enabled = _split.Checked;
            UpdateActions();
        };
        _material.CheckedChanged += (_, _) => UpdateActions();
        _thickness.CheckedChanged += (_, _) => UpdateActions();
        _excel.ColumnsChanged += (_, _) => UpdateActions();
        _tabs.TabPages.Add(CreatePage("Danh sách xuất", _list));
        _tabs.TabPages.Add(CreatePage("Thiết lập Excel", _excel));
        _tabs.SelectedIndexChanged += (_, _) => UpdateActions();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(CreateHeading(), 0, 0);
        root.Controls.Add(CreateFiles(), 0, 1);
        root.Controls.Add(_tabs, 0, 2);
        root.Controls.Add(CreateActions(), 0, 3);
        Controls.Add(root);
        UpdateActions();
        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing && !ConfirmDiscard()) e.Cancel = true;
        };
        Shown += (_, _) => ReloadRequested?.Invoke(this, EventArgs.Empty);
    }

    internal event EventHandler? ReloadRequested;
    internal event EventHandler? SizesRequested;
    internal event EventHandler? ExportRequested;
    internal DateTime ExportDate { get; private set; }
    internal IReadOnlyList<ExportItem> SelectedItems => _list.SelectedItems;
    internal IReadOnlyList<ExportItem> VisibleItems => _list.VisibleItems;
    internal string OrderName => _order.Text.Trim();
    internal int? CabinetCount => _stages is not null && _excel.CabinetCountEnabled
        && BomGrouping.TryCabinetCount(_count.Text, out int count) ? count : null;
    internal bool HasDraft { get; private set; }
    internal bool SplitStages => _stages is not null && _split.Checked;
    internal IReadOnlyList<BomGroup> Groups => BomGrouping.Build(SelectedItems, _stages, _list.FilteredStages,
        _list.HasStageFilter, SplitStages, _material.Checked, _thickness.Checked);

    internal void SetItems(IReadOnlyList<ExportItem> items, IEnumerable<string> messages,
        BomStages? stages = null, string orderName = "", string stockNumber = "", Action<string>? apply = null)
    {
        _order.Text = orderName;
        _count.Text = stockNumber;
        _applyAssignments = apply;
        _stages = stages;
        _baseline = stages?.Serialize() ?? "";
        HasDraft = false;
        _assemblyBar.Visible = _modes.Visible = _apply.Visible = stages is not null;
        _list.SetStages(stages);
        _list.SetItems(items);
        _messages = messages.ToArray();
        _warnings.Text = $"Xem cảnh báo ({_messages.Length})";
        _warnings.Visible = _messages.Length > 0;
        UpdateActions();
    }

    internal void UpdateSizes(IReadOnlyList<ExportItem> items) => _list.UpdateSizes(items);

    private bool ConfirmDiscard() => !HasDraft || _applyAssignments is null || MessageBox.Show(this,
        "Phân công chưa được áp dụng vào Assembly. Bỏ các thay đổi này?", "Công đoạn chưa áp dụng",
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void ApplyStages()
    {
        if (_stages is null || _applyAssignments is null || !HasDraft) return;
        try
        {
            var json = _stages.Serialize();
            _applyAssignments(json);
            _baseline = json;
            HasDraft = false;
            UpdateActions();
            MessageBox.Show(this, "Đã áp dụng phân công vào Assembly tổng. Hãy lưu Assembly trong Inventor để giữ thay đổi khi mở lại.",
                "Công đoạn", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không áp dụng được công đoạn", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static TabPage CreatePage(string caption, Control content)
    {
        var page = new TabPage(caption) { BackColor = UiStyles.Surface, Padding = Padding.Empty };
        page.Controls.Add(content);
        return page;
    }

    private Control CreateHeading()
    {
        var bar = CreateBar(4, new Padding(18, 8, 18, 2));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(new Label
        {
            Text = "Xuất bảng kê vật tư (BOM)", Font = UiStyles.TitleFont,
            AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty
        }, 0, 0);
        _warnings.LinkClicked += (_, _) => UiStyles.ShowOperationResult(this, "Kiểm tra danh sách BOM",
            "Các thành phần bị bỏ qua hoặc thiếu thông tin", string.Join(Environment.NewLine, _messages));
        bar.Controls.Add(_warnings, 1, 0);
        _apply.Visible = false;
        bar.Controls.Add(_apply, 2, 0);
        var reload = UiStyles.CreateButton("Tải lại");
        reload.Click += (_, _) =>
        {
            if (!ConfirmDiscard()) return;
            _tabs.SelectedIndex = 0;
            ReloadRequested?.Invoke(this, EventArgs.Empty);
        };
        bar.Controls.Add(reload, 3, 0);
        return bar;
    }

    private void UpdateFileName()
    {
        ExportDate = DateTime.Now;
        _filename.Text = SplitStages
            ? "Xem danh sách tệp trước khi xuất"
            : SelectedItems.Count > 0 && _list.HasStageFilter
                ? BomExportBatch.FileName(_projectName, Groups[0], ExportDate)
                : BomTemplateWriter.OutputFileName(_projectName, ExportDate);
    }

    private Control CreateFiles()
    {
        var files = CreateBar(3, new Padding(18, 0, 18, 5));
        files.RowCount = 4;
        files.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        files.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        files.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        files.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        files.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        files.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        files.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var pick = UiStyles.CreateButton("Chọn tệp…");
        pick.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog
            {
                Filter = "Tệp Excel (*.xlsx)|*.xlsx", Title = "Chọn tệp Excel mẫu",
                CheckFileExists = true, FileName = _template.Text
            };
            if (dialog.ShowDialog(this) == DialogResult.OK) _template.Text = dialog.FileName;
        };
        var browse = UiStyles.CreateFolderPicker(this, _folder, "Duyệt…", "Chọn thư mục lưu BOM");
        files.Controls.Add(UiStyles.CreateFieldLabel("Tệp Excel mẫu"), 0, 0);
        files.Controls.Add(_template, 1, 0);
        files.Controls.Add(pick, 2, 0);
        files.Controls.Add(UiStyles.CreateFieldLabel("Thư mục lưu"), 0, 1);
        files.Controls.Add(_folder, 1, 1);
        files.Controls.Add(browse, 2, 1);
        _assemblyBar.Visible = _modes.Visible = false;
        _assemblyBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _assemblyBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _assemblyBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _assemblyBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _assemblyBar.Controls.Add(UiStyles.CreateFieldLabel("Đơn hàng (Project)"), 0, 0);
        _assemblyBar.Controls.Add(_order, 1, 0);
        _assemblyBar.Controls.Add(UiStyles.CreateFieldLabel("Số tủ (Stock Number)"), 2, 0);
        _assemblyBar.Controls.Add(_count, 3, 0);
        files.Controls.Add(_assemblyBar, 0, 2);
        files.SetColumnSpan(_assemblyBar, 3);
        _modes.Controls.AddRange([_split, _material, _thickness]);
        var output = CreateBar(2, Padding.Empty);
        output.MinimumSize = new Size(0, 26);
        output.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        output.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        output.Controls.Add(_modes, 0, 0);
        output.Controls.Add(_filename, 1, 0);
        files.Controls.Add(UiStyles.CreateFieldLabel("Tệp xuất"), 0, 3);
        files.Controls.Add(output, 1, 3);
        files.SetColumnSpan(output, 2);
        return files;
    }

    private Control CreateActions()
    {
        var images = new CheckBox
        {
            Text = "Xuất hình ảnh", AutoSize = true, Checked = _excel.ImageEnabled,
            Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 14, 0)
        };
        images.CheckedChanged += (_, _) => _excel.ImageEnabled = images.Checked;
        _excel.ImageEnabledChanged += (_, _) => images.Checked = _excel.ImageEnabled;
        _sizes.Click += (_, _) => SizesRequested?.Invoke(this, EventArgs.Empty);
        var save = UiStyles.CreateButton("Lưu cài đặt");
        save.Enabled = _saveSettings is not null;
        save.Click += (_, _) =>
        {
            if (TrySave())
                MessageBox.Show(this, "Đã lưu cài đặt xuất BOM.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        var close = UiStyles.CreateButton("Đóng");
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        _export.Click += (_, _) =>
        {
            if (SelectedItems.Count == 0) return;
            if (_stages is not null && _excel.CabinetCountEnabled && CabinetCount is null)
            {
                MessageBox.Show(this, "Stock Number của Assembly tổng cần là số nguyên dương. Hãy nhập lại số tủ cho lần xuất này.",
                    "Kiểm tra số lượng tủ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _count.Focus();
                _count.SelectAll();
                return;
            }
            if (!TrySave()) return;
            UpdateFileName();
            ExportRequested?.Invoke(this, EventArgs.Empty);
        };
        var footer = CreateBar(6, new Padding(18, 9, 18, 9));
        Control[] actions = [images, _sizes, close, save, _export];
        for (int i = 0; i < 6; i++)
            footer.ColumnStyles.Add(i == 2 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
        for (int i = 0; i < actions.Length; i++)
            footer.Controls.Add(actions[i], i < 2 ? i : i + 1, 0);
        return footer;
    }

    private void UpdateActions()
    {
        var count = SelectedItems.Count;
        _order.Enabled = _excel.OrderNameEnabled;
        _count.Enabled = _excel.CabinetCountEnabled;
        _apply.Enabled = HasDraft && _applyAssignments is not null;
        _apply.Text = HasDraft ? "Áp dụng công đoạn *" : "Áp dụng công đoạn";
        UpdateFileName();
        _sizes.Enabled = _tabs.SelectedIndex == 0 && VisibleItems.Count > 0;
        _export.Enabled = count != 0 && _excel.HasEnabledColumns && _saveSettings is not null;
        _export.Text = SplitStages ? $"Xem và xuất ({count})" : $"Xuất BOM ({count})";
    }

    private bool TrySave()
    {
        if (_saveSettings is null) return false;
        var template = _template.Text.Trim();
        if (!File.Exists(template) || !Path.GetExtension(template).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "Hãy chọn tệp mẫu Excel .xlsx có sẵn.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _template.Focus();
            return false;
        }
        if (string.IsNullOrWhiteSpace(_folder.Text))
        {
            MessageBox.Show(this, "Hãy chọn thư mục lưu BOM.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _folder.Focus();
            return false;
        }
        if (!_excel.TryApply(_settings, SelectedItems.Count))
        {
            _tabs.SelectedIndex = 1;
            return false;
        }
        _settings.TemplatePath = template;
        _settings.OutputDirectory = _folder.Text.Trim();
        try
        {
            _saveSettings(_settings);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không lưu được cài đặt BOM", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private static TextBox CreatePathField(string name) => new()
    {
        AccessibleName = name, Anchor = AnchorStyles.Left | AnchorStyles.Right,
        Margin = new Padding(3, 4, 10, 4), BorderStyle = BorderStyle.FixedSingle
    };

    private static TableLayoutPanel CreateBar(int columns, Padding padding) => new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = UiStyles.Surface,
        Dock = DockStyle.Fill, Padding = padding, Margin = Padding.Empty, ColumnCount = columns, RowCount = 1
    };
}
