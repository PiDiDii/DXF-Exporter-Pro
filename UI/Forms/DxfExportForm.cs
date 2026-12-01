using InventorDxfExporter.Core;
using System.Globalization;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

public sealed class DxfExportForm : Form
{
    private readonly TextBox _output = new() { Dock = DockStyle.Fill };
    private readonly TextBox _reportDirectory = new() { Dock = DockStyle.Fill };
    private readonly ComboBox _overwrite = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _fast = new() { Text = "Tắt cập nhật giao diện khi xuất", AutoSize = true };
    private readonly CheckBox _cleanup = new() { Text = "Xóa DXF cũ của Part đang Suppress", AutoSize = true };
    private readonly CheckBox _exportBom = new() { Text = "Xuất thêm BOM sau khi xuất DXF", AutoSize = true };
    private readonly CheckBox _mergeDxf = new() { Text = "Gộp tất cả bản vẽ DXF vào 1 file duy nhất", AutoSize = true };
    private readonly CheckBox _deleteIndividualDxf = new() { Text = "Xóa DXF lẻ sau khi gộp xong", AutoSize = true };
    private readonly TextBox _mergeSpacing = new() { Text = "300", Width = 92, MaxLength = 16 };
    private readonly RadioButton _mergeHorizontal = new() { Text = "Hàng ngang (trái \u2192 phải)", AutoSize = true };
    private readonly RadioButton _mergeVertical = new() { Text = "Hàng dọc (dưới \u2192 trên)", AutoSize = true };
    private readonly RadioButton _mergeGrid = new() { Text = "Kết hợp ngang + dọc", AutoSize = true };
    private readonly TextBox _mergeSheetsPerRow = new() { Text = "20", Width = 92, MaxLength = 8 };
    private readonly CheckBox _writeReport = new() { Text = "Xuất file báo cáo .txt sau khi xuất DXF", AutoSize = true };
    private readonly Button _settings = UiStyles.CreateButton("Cài đặt");
    private readonly ToolTip _toolTips = new();
    private bool _reportFolderFollowsOutput;
    private bool _updatingReportDirectory;

    public DxfExportForm(ExportSettings settings)
    {
        UiStyles.Initialize(this);
        Text = "Xuất DXF";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new System.Drawing.Size(700, 620);
        MinimumSize = new System.Drawing.Size(700, 620);

        _output.Text = settings.OutputRoot;
        _output.PlaceholderText = "Chọn thư mục lưu DXF";
        _reportFolderFollowsOutput = string.IsNullOrWhiteSpace(settings.DxfReportFolder);
        _reportDirectory.Text = _reportFolderFollowsOutput ? settings.OutputRoot : settings.DxfReportFolder;
        _reportDirectory.PlaceholderText = "Để trống để dùng thư mục xuất DXF";
        _fast.Checked = settings.FastMode;
        _cleanup.Checked = settings.CleanupSuppressed;
        _exportBom.Checked = settings.ExportBomAfterDxf;
        _mergeDxf.Checked = settings.MergeDxfFiles;
        _deleteIndividualDxf.Checked = settings.DeleteIndividualDxfAfterMerge;
        _mergeSpacing.Text = settings.DxfMergeSpacing.ToString("0.###", System.Globalization.CultureInfo.CurrentCulture);
        _mergeSheetsPerRow.Text = settings.DxfMergeSheetsPerRow.ToString(System.Globalization.CultureInfo.CurrentCulture);
        _mergeHorizontal.Checked = settings.DxfMergeOrientation == "Hàng ngang (trái \u2192 phải)";
        _mergeVertical.Checked = settings.DxfMergeOrientation == "Hàng dọc (dưới \u2192 trên)";
        _mergeGrid.Checked = !_mergeHorizontal.Checked && !_mergeVertical.Checked;
        _writeReport.Checked = settings.WriteDxfReport;
        _mergeDxf.CheckedChanged += (_, _) => UpdateMergeOptions();
        _mergeHorizontal.CheckedChanged += (_, _) => UpdateMergeOptions();
        _mergeGrid.CheckedChanged += (_, _) => UpdateMergeOptions();
        UpdateMergeOptions();
        _toolTips.SetToolTip(_cleanup,
            "Xóa các file DXF cũ đã xuất cho các Part đang bị Suppress trong assembly khỏi thư mục xuất. " +
            "Không xóa Part hoặc Assembly trong Inventor. Khi tắt, các file DXF cũ được giữ lại và ghi cảnh báo trong báo cáo.");
        _toolTips.SetToolTip(_writeReport, "Ghi báo cáo chi tiết dạng .txt sau mỗi lần chạy xuất DXF.");
        _toolTips.SetToolTip(_reportDirectory, "Thư mục lưu báo cáo .txt. Mặc định dùng thư mục xuất DXF.");
        _overwrite.Items.AddRange(new object[] { "Hỏi trước khi ghi đè", "Ghi đè tự động", "Bỏ qua file đã có" });
        _overwrite.SelectedIndex = settings.OverwriteMode switch
        {
            "Ghi đè tự động" => 1,
            "Bỏ qua file đã có" => 2,
            _ => 0
        };
        var reportBrowse = UiStyles.CreateFolderPicker(this, _reportDirectory, "Duyệt", "Chọn thư mục lưu báo cáo DXF");
        reportBrowse.Enabled = _writeReport.Checked;
        _reportDirectory.Enabled = _writeReport.Checked;
        _writeReport.CheckedChanged += (_, _) =>
        {
            _reportDirectory.Enabled = _writeReport.Checked;
            reportBrowse.Enabled = _writeReport.Checked;
        };
        _reportDirectory.TextChanged += (_, _) =>
        {
            if (!_updatingReportDirectory)
                _reportFolderFollowsOutput = false;
        };
        _output.TextChanged += (_, _) =>
        {
            if (_reportFolderFollowsOutput)
                SetReportDirectory(_output.Text);
        };

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        root.Controls.Add(UiStyles.CreateHeader("Xuất DXF", "Chọn vị trí lưu và cách xử lý file trùng tên."), 0, 0);

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18, 18, 18, 4),
            ColumnCount = 1,
            RowCount = 2
        };
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 188));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var outputSection = UiStyles.CreateSection("Nơi lưu và file trùng");
        var outputGrid = UiStyles.CreateFieldGrid(3);
        outputGrid.Controls.Add(UiStyles.CreateFieldLabel("Thư mục xuất"), 0, 0);
        outputGrid.Controls.Add(_output, 1, 0);
        var browse = UiStyles.CreateFolderPicker(this, _output, "Duyệt", "Chọn thư mục cha để xuất DXF");
        outputGrid.Controls.Add(browse, 2, 0);
        outputGrid.Controls.Add(UiStyles.CreateFieldLabel("Nếu file đã tồn tại"), 0, 1);
        outputGrid.Controls.Add(_overwrite, 1, 1);
        outputGrid.SetColumnSpan(_overwrite, 2);
        outputGrid.Controls.Add(UiStyles.CreateFieldLabel("Thư mục báo cáo .txt"), 0, 2);
        outputGrid.Controls.Add(_reportDirectory, 1, 2);
        outputGrid.Controls.Add(reportBrowse, 2, 2);
        outputSection.Controls.Add(outputGrid);

        var optionsSection = UiStyles.CreateSection("Tùy chọn");
        var options = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(4, 6, 4, 2),
            ColumnCount = 2,
            RowCount = 1
        };
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
        var generalOptions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4
        };
        for (var index = 0; index < 4; index++)
            generalOptions.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
        generalOptions.Controls.Add(_exportBom, 0, 0);
        generalOptions.Controls.Add(_writeReport, 0, 1);
        generalOptions.Controls.Add(_fast, 0, 2);
        generalOptions.Controls.Add(_cleanup, 0, 3);

        var mergeOptions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 7,
            Margin = new Padding(8, 0, 0, 0)
        };
        mergeOptions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        mergeOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        mergeOptions.Controls.Add(_mergeDxf, 0, 0);
        mergeOptions.SetColumnSpan(_mergeDxf, 2);
        mergeOptions.Controls.Add(_deleteIndividualDxf, 0, 1);
        mergeOptions.SetColumnSpan(_deleteIndividualDxf, 2);
        mergeOptions.Controls.Add(UiStyles.CreateFieldLabel("Khoảng cách giữa các sheet (mm)"), 0, 2);
        mergeOptions.Controls.Add(_mergeSpacing, 1, 2);
        mergeOptions.Controls.Add(_mergeHorizontal, 0, 3);
        mergeOptions.SetColumnSpan(_mergeHorizontal, 2);
        mergeOptions.Controls.Add(_mergeVertical, 0, 4);
        mergeOptions.SetColumnSpan(_mergeVertical, 2);
        mergeOptions.Controls.Add(_mergeGrid, 0, 5);
        mergeOptions.SetColumnSpan(_mergeGrid, 2);
        mergeOptions.Controls.Add(UiStyles.CreateFieldLabel("Số sheet tối đa mỗi hàng ngang"), 0, 6);
        mergeOptions.Controls.Add(_mergeSheetsPerRow, 1, 6);

        options.Controls.Add(generalOptions, 0, 0);
        options.Controls.Add(mergeOptions, 1, 0);
        optionsSection.Controls.Add(options);

        content.Controls.Add(outputSection, 0, 0);
        content.Controls.Add(optionsSection, 0, 1);
        root.Controls.Add(content, 0, 1);

        _settings.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);
        var run = UiStyles.CreateButton("Tiếp tục", primary: true);
        run.DialogResult = DialogResult.None;
        run.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_output.Text))
            {
                MessageBox.Show(this, "Hãy chọn thư mục xuất DXF.", "Thiếu thư mục", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _output.Focus();
                return;
            }
            if (_mergeDxf.Checked)
            {
                if (!UiNumberParser.TryParseDecimal(_mergeSpacing.Text, CultureInfo.CurrentCulture, out var spacing)
                    || spacing < 0 || spacing > 10000)
                {
                    MessageBox.Show(this, "Khoảng cách giữa các sheet phải là số từ 0 đến 10000 mm.", "Giá trị không hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _mergeSpacing.Focus();
                    _mergeSpacing.SelectAll();
                    return;
                }
                if (!int.TryParse(_mergeSheetsPerRow.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var sheetsPerRow)
                    || sheetsPerRow < 1 || sheetsPerRow > 1000)
                {
                    MessageBox.Show(this, "Số sheet tối đa mỗi hàng ngang phải là số nguyên từ 1 đến 1000.", "Giá trị không hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _mergeSheetsPerRow.Focus();
                    _mergeSheetsPerRow.SelectAll();
                    return;
                }
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        var cancel = UiStyles.CreateButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        root.Controls.Add(UiStyles.CreateFooter(run, cancel, _settings), 0, 2);
        Controls.Add(root);
        AcceptButton = run;
        CancelButton = cancel;
    }

    public event EventHandler? SettingsRequested;

    public void ApplyTo(ExportSettings settings)
    {
        settings.OutputRoot = _output.Text.Trim();
        settings.OverwriteMode = _overwrite.SelectedIndex switch
        {
            1 => "Ghi đè tự động",
            2 => "Bỏ qua file đã có",
            _ => "Hỏi từng file"
        };
        settings.FastMode = _fast.Checked;
        settings.CleanupSuppressed = _cleanup.Checked;
        settings.ExportBomAfterDxf = _exportBom.Checked;
        settings.MergeDxfFiles = _mergeDxf.Checked;
        settings.DeleteIndividualDxfAfterMerge = _deleteIndividualDxf.Checked;
        if (UiNumberParser.TryParseDecimal(_mergeSpacing.Text, CultureInfo.CurrentCulture, out var spacing))
            settings.DxfMergeSpacing = (double)spacing;
        settings.DxfMergeOrientation = _mergeHorizontal.Checked
            ? "Hàng ngang (trái \u2192 phải)"
            : _mergeVertical.Checked
                ? "Hàng dọc (dưới \u2192 trên)"
                : "Kết hợp ngang + dọc";
        if (int.TryParse(_mergeSheetsPerRow.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var sheetsPerRow))
            settings.DxfMergeSheetsPerRow = sheetsPerRow;
        settings.WriteDxfReport = _writeReport.Checked;
        settings.DxfReportFolder = _reportFolderFollowsOutput
            ? string.Empty
            : _reportDirectory.Text.Trim();
    }

    private void SetReportDirectory(string value)
    {
        _updatingReportDirectory = true;
        try { _reportDirectory.Text = value; }
        finally { _updatingReportDirectory = false; }
    }

    private void UpdateMergeOptions()
    {
        _mergeSpacing.Enabled = _mergeDxf.Checked;
        _mergeHorizontal.Enabled = _mergeDxf.Checked;
        _mergeVertical.Enabled = _mergeDxf.Checked;
        _mergeGrid.Enabled = _mergeDxf.Checked;
        _mergeSheetsPerRow.Enabled = _mergeDxf.Checked && _mergeGrid.Checked;
        _deleteIndividualDxf.Enabled = _mergeDxf.Checked;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _toolTips.Dispose();
        base.Dispose(disposing);
    }
}
