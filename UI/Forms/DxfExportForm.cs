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
    private readonly CheckBox _mergeDxf = new() { Text = "Gộp tất cả bản vẽ DXF vào 1 file duy nhất", AutoSize = false, Dock = DockStyle.Fill };
    private readonly CheckBox _deleteIndividualDxf = new() { Text = "Xóa DXF lẻ sau khi gộp xong", AutoSize = false, Dock = DockStyle.Fill };
    private readonly TextBox _mergeSpacingX = new() { Text = "300", Width = 92, MaxLength = 16 };
    private readonly TextBox _mergeSpacingY = new() { Text = "300", Width = 92, MaxLength = 16 };
    private readonly RadioButton _mergeHorizontal = new() { Text = "Hàng ngang (trái \u2192 phải)", AutoSize = true };
    private readonly RadioButton _mergeVertical = new() { Text = "Hàng dọc (dưới \u2192 trên)", AutoSize = true };
    private readonly RadioButton _mergeGrid = new() { Text = "Kết hợp ngang + dọc", AutoSize = true };
    private readonly TextBox _mergeSheetsPerRow = new() { Text = "20", Width = 92, MaxLength = 8 };
    private readonly CheckBox _writeReport = new() { Text = "Xuất file báo cáo .txt sau khi xuất DXF", AutoSize = true };
    private static readonly (DxfInfoPosition Position, string Label, string Summary)[] InfoPositions =
    [
        (DxfInfoPosition.Below, "Phía dưới", "Độ dày, số lượng, vật liệu và Part Number"),
        (DxfInfoPosition.Center, "Tâm chi tiết", "Số lượng và Part Number"),
        (DxfInfoPosition.Hidden, "Không hiện", "Ẩn khối thông tin của từng chi tiết")
    ];
    private readonly ComboBox _infoTextPosition = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly Label _infoSummary = new() { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = UiStyles.MutedText };
    private readonly CheckBox _insertTextMarkAtCenter = new() { Text = "Chèn Part Number màu đỏ vào tâm chi tiết", AutoSize = true };
    private readonly ComboBox _textAlignment = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly TextBox _textHeight = Number(10);
    private readonly TextBox _textYOffset = Number(-250);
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
        ClientSize = new System.Drawing.Size(760, 720);
        MinimumSize = new System.Drawing.Size(700, 460);

        _output.Text = settings.OutputRoot;
        _output.PlaceholderText = "Chọn thư mục lưu DXF";
        _reportFolderFollowsOutput = string.IsNullOrWhiteSpace(settings.DxfReportFolder);
        _reportDirectory.Text = _reportFolderFollowsOutput ? settings.OutputRoot : settings.DxfReportFolder;
        _reportDirectory.PlaceholderText = "Để trống để dùng thư mục xuất DXF";
        _fast.Checked = settings.FastMode;
        _mergeDxf.Checked = settings.MergeDxfFiles;
        _deleteIndividualDxf.Checked = settings.DeleteIndividualDxfAfterMerge;
        _mergeSpacingX.Text = settings.DxfMergeSpacingX.ToString("0.###", System.Globalization.CultureInfo.CurrentCulture);
        _mergeSpacingY.Text = settings.DxfMergeSpacingY.ToString("0.###", System.Globalization.CultureInfo.CurrentCulture);
        _mergeSheetsPerRow.Text = settings.DxfMergeSheetsPerRow.ToString(System.Globalization.CultureInfo.CurrentCulture);
        _mergeHorizontal.Checked = settings.DxfMergeOrientation == "Hàng ngang (trái \u2192 phải)";
        _mergeVertical.Checked = settings.DxfMergeOrientation == "Hàng dọc (dưới \u2192 trên)";
        _mergeGrid.Checked = !_mergeHorizontal.Checked && !_mergeVertical.Checked;
        _writeReport.Checked = settings.WriteDxfReport;
        foreach (var choice in InfoPositions)
            _infoTextPosition.Items.Add(choice.Label);
        _infoTextPosition.SelectedIndex = Math.Max(0,
            Array.FindIndex(InfoPositions, choice => choice.Position == settings.InfoTextPosition));
        _insertTextMarkAtCenter.Checked = settings.InsertTextMarkAtCenter;
        _textAlignment.Items.AddRange(new object[] { "Căn trái", "Căn giữa" });
        _textAlignment.SelectedItem = settings.TextAlignment;
        if (_textAlignment.SelectedIndex < 0) _textAlignment.SelectedIndex = 1;
        _textHeight.Text = settings.TextHeight.ToString("0.###", CultureInfo.CurrentCulture);
        _textYOffset.Text = settings.TextYOffset.ToString("0.###", CultureInfo.CurrentCulture);
        _mergeDxf.CheckedChanged += (_, _) => UpdateMergeOptions();
        _mergeHorizontal.CheckedChanged += (_, _) => UpdateMergeOptions();
        _mergeGrid.CheckedChanged += (_, _) => UpdateMergeOptions();
        UpdateMergeOptions();
        _toolTips.SetToolTip(_writeReport, "Ghi báo cáo chi tiết dạng .txt sau mỗi lần chạy xuất DXF.");
        _toolTips.SetToolTip(_reportDirectory, "Thư mục lưu báo cáo .txt. Mặc định dùng thư mục xuất DXF.");
        _toolTips.SetToolTip(_insertTextMarkAtCenter,
            "Nhãn đỏ trên layer TEXT_MARK hoạt động độc lập với khối thông tin DXF_INFO.");
        _infoTextPosition.SelectedIndexChanged += (_, _) => UpdateTextOptions();
        UpdateTextOptions();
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
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(18, 18, 18, 4),
            ColumnCount = 1,
            RowCount = 3
        };
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 180));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 230));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 248));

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
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48F));
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52F));
        var generalOptions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4
        };
        for (var index = 0; index < 4; index++)
            generalOptions.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
        generalOptions.Controls.Add(_writeReport, 0, 0);
        generalOptions.Controls.Add(_fast, 0, 1);
        generalOptions.Controls.Add(_mergeDxf, 0, 2);
        generalOptions.Controls.Add(_deleteIndividualDxf, 0, 3);

        var mergeOptions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6,
            Margin = new Padding(8, 0, 0, 0)
        };
        mergeOptions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        mergeOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        for (var index = 0; index < 6; index++)
            mergeOptions.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / 6));
        mergeOptions.Controls.Add(UiStyles.CreateFieldLabel("Khoảng cách X (mm)"), 0, 0);
        mergeOptions.Controls.Add(_mergeSpacingX, 1, 0);
        mergeOptions.Controls.Add(UiStyles.CreateFieldLabel("Khoảng cách Y (mm)"), 0, 1);
        mergeOptions.Controls.Add(_mergeSpacingY, 1, 1);
        mergeOptions.Controls.Add(_mergeHorizontal, 0, 2);
        mergeOptions.SetColumnSpan(_mergeHorizontal, 2);
        mergeOptions.Controls.Add(_mergeVertical, 0, 3);
        mergeOptions.SetColumnSpan(_mergeVertical, 2);
        mergeOptions.Controls.Add(_mergeGrid, 0, 4);
        mergeOptions.SetColumnSpan(_mergeGrid, 2);
        mergeOptions.Controls.Add(UiStyles.CreateFieldLabel("Số sheet tối đa mỗi hàng ngang"), 0, 5);
        mergeOptions.Controls.Add(_mergeSheetsPerRow, 1, 5);

        options.Controls.Add(generalOptions, 0, 0);
        options.Controls.Add(mergeOptions, 1, 0);
        optionsSection.Controls.Add(options);

        var textSection = UiStyles.CreateSection("Thông tin và TEXT trong DXF");
        var textOptions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 4, 8, 2),
            ColumnCount = 3,
            RowCount = 6
        };
        textOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        textOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        textOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var row = 0; row < 6; row++)
            textOptions.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / 6));
        AddTextSetting(textOptions, 0, "Vị trí chèn text thông tin", _infoTextPosition);
        textOptions.Controls.Add(_infoSummary, 2, 0);
        textOptions.Controls.Add(_insertTextMarkAtCenter, 0, 1);
        textOptions.SetColumnSpan(_insertTextMarkAtCenter, 3);
        AddTextSetting(textOptions, 2, "Căn lề khi ở phía dưới", _textAlignment);
        AddTextSetting(textOptions, 3, "Cỡ chữ", _textHeight);
        var infoDimensions = new Label
        {
            AutoSize = true,
            Text = $"Cách dòng {ExportSettings.InfoLineSpacing} mm, rộng {ExportSettings.InfoWidth} mm"
        };
        AddTextSetting(textOptions, 4, "DXF_INFO (cố định)", infoDimensions);
        textOptions.SetColumnSpan(infoDimensions, 2);
        AddTextSetting(textOptions, 5, "Lệch Y", _textYOffset);
        textSection.Controls.Add(textOptions);

        content.Controls.Add(outputSection, 0, 0);
        content.Controls.Add(optionsSection, 0, 1);
        content.Controls.Add(textSection, 0, 2);
        root.Controls.Add(UiStyles.CreateScrollViewport(content), 0, 1);

        _settings.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);
        var run = UiStyles.CreateButton("Chọn chi tiết", primary: true);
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
                if (!ValidateMergeSpacing(_mergeSpacingX, "X")
                    || !ValidateMergeSpacing(_mergeSpacingY, "Y"))
                {
                    return;
                }
                if (_mergeGrid.Checked &&
                    (!int.TryParse(_mergeSheetsPerRow.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var sheetsPerRow)
                    || sheetsPerRow < 1 || sheetsPerRow > 1000))
                {
                    MessageBox.Show(this, "Số sheet tối đa mỗi hàng ngang phải là số nguyên từ 1 đến 1000.", "Giá trị không hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _mergeSheetsPerRow.Focus();
                    _mergeSheetsPerRow.SelectAll();
                    return;
                }
            }
            if (_textHeight.Enabled && !ValidateTextNumber(_textHeight, "Cỡ chữ", 3.75M, 60M))
                return;
            if (_textYOffset.Enabled && !ValidateTextNumber(_textYOffset, "Lệch Y", -10000M, 10000M))
                return;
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
        settings.MergeDxfFiles = _mergeDxf.Checked;
        settings.DeleteIndividualDxfAfterMerge = _deleteIndividualDxf.Checked;
        settings.InfoTextPosition = InfoPositions[_infoTextPosition.SelectedIndex].Position;
        settings.InsertTextMarkAtCenter = _insertTextMarkAtCenter.Checked;
        if (settings.InfoTextPosition != DxfInfoPosition.Hidden)
            settings.TextHeight = ReadNumber(_textHeight);
        if (settings.InfoTextPosition == DxfInfoPosition.Below)
        {
            settings.TextAlignment = _textAlignment.Text;
            settings.TextYOffset = ReadNumber(_textYOffset);
        }
        if (_mergeDxf.Checked)
        {
            settings.DxfMergeSpacingX = ReadNumber(_mergeSpacingX);
            settings.DxfMergeSpacingY = ReadNumber(_mergeSpacingY);
        }
        settings.DxfMergeOrientation = _mergeHorizontal.Checked
            ? "Hàng ngang (trái \u2192 phải)"
            : _mergeVertical.Checked
                ? "Hàng dọc (dưới \u2192 trên)"
                : "Kết hợp ngang + dọc";
        if (_mergeDxf.Checked && _mergeGrid.Checked)
            settings.DxfMergeSheetsPerRow = int.Parse(_mergeSheetsPerRow.Text, CultureInfo.CurrentCulture);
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
        _mergeSpacingX.Enabled = _mergeDxf.Checked;
        _mergeSpacingY.Enabled = _mergeDxf.Checked;
        _mergeHorizontal.Enabled = _mergeDxf.Checked;
        _mergeVertical.Enabled = _mergeDxf.Checked;
        _mergeGrid.Enabled = _mergeDxf.Checked;
        _mergeSheetsPerRow.Enabled = _mergeDxf.Checked && _mergeGrid.Checked;
        _deleteIndividualDxf.Enabled = _mergeDxf.Checked;
    }

    private void UpdateTextOptions()
    {
        if (_infoTextPosition.SelectedIndex < 0) return;
        var choice = InfoPositions[_infoTextPosition.SelectedIndex];
        _infoSummary.Text = choice.Summary;
        _textAlignment.Enabled = choice.Position == DxfInfoPosition.Below;
        _textHeight.Enabled = choice.Position != DxfInfoPosition.Hidden;
        _textYOffset.Enabled = choice.Position == DxfInfoPosition.Below;
    }

    private static void AddTextSetting(TableLayoutPanel layout, int row, string label, Control input)
    {
        layout.Controls.Add(UiStyles.CreateFieldLabel(label), 0, row);
        input.Margin = Padding.Empty;
        input.Anchor = AnchorStyles.Left;
        input.AccessibleName = label;
        layout.Controls.Add(input, 1, row);
    }

    private static TextBox Number(double value) => new()
    {
        Text = value.ToString("0.###", CultureInfo.CurrentCulture),
        Width = 120,
        MaxLength = 16
    };

    private bool ValidateTextNumber(TextBox input, string label, decimal min, decimal max)
    {
        if (UiNumberParser.TryParseDecimal(input.Text, CultureInfo.CurrentCulture, out var value)
            && value >= min && value <= max)
            return true;
        MessageBox.Show(this, $"{label} phải là số từ {min} đến {max}.", "Giá trị không hợp lệ",
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
        input.Focus();
        input.SelectAll();
        return false;
    }

    private static double ReadNumber(TextBox input) =>
        (double)UiNumberParser.ParseDecimal(input.Text, CultureInfo.CurrentCulture);

    private bool ValidateMergeSpacing(TextBox input, string axis)
    {
        if (UiNumberParser.TryParseDecimal(input.Text, CultureInfo.CurrentCulture, out var spacing)
            && spacing >= 0 && spacing <= 10000)
            return true;
        MessageBox.Show(this, $"Khoảng cách {axis} phải là số từ 0 đến 10000 mm.", "Giá trị không hợp lệ",
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
        input.Focus();
        input.SelectAll();
        return false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _toolTips.Dispose();
        base.Dispose(disposing);
    }
}
