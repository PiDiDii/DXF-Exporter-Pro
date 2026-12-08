using InventorDxfExporter.Core;
using InventorDxfExporter.Settings;
using System.Globalization;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

public sealed class ExportSettingsForm : Form
{
    private readonly ExportSettings _settings;
    private readonly DataGridView _layers = new() { Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill };
    private readonly ComboBox _bend = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly TextBox _upLen = Number(10, 2, 84);
    private readonly TextBox _upInset = Number(3, 2, 84);
    private readonly TextBox _downLen = Number(3, 2, 84);
    private readonly TextBox _downInset = Number(3, 2, 84);

    public ExportSettingsForm(ExportSettings settings, bool previewMode = false)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = CreateWorkingCopy(settings);
        UiStyles.Initialize(this);
        Text = previewMode ? "Xem trước cài đặt xuất DXF" : "Cài đặt xuất DXF";
        StartPosition = previewMode ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = true;
        MinimumSize = new System.Drawing.Size(800, 700);
        ClientSize = new System.Drawing.Size(850, 780);
        _layers.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Enabled", HeaderText = "Xuất", FillWeight = 35 });
        _layers.Columns.Add("Name", "Tên layer");
        _layers.Columns.Add("Description", "Mô tả");
        _layers.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Color",
            HeaderText = "Màu ACI",
            ReadOnly = true,
            FillWeight = 100
        });
        _layers.Columns[3].ToolTipText = "Bấm vào ô để mở bảng màu ACI.";
        _layers.Columns[1].ReadOnly = false;
        _layers.Columns[2].ReadOnly = true;
        _layers.Columns[0].FillWeight = 42;
        _layers.Columns[1].FillWeight = 145;
        _layers.Columns[2].FillWeight = 195;
        UiStyles.StyleGrid(_layers);
        _layers.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        _layers.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _layers.AllowUserToResizeRows = false;
        _layers.EditMode = DataGridViewEditMode.EditOnEnter;
        _layers.CellClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 3)
                return;
            if (_layers.Rows[e.RowIndex].Tag is DxfLayerOption { Name: "TEXT_MARK" })
                return;
            var cell = _layers.Rows[e.RowIndex].Cells[3];
            int? selectedColor = cell.Tag is int colorIndex ? colorIndex : null;
            var chosenColor = AciColorPickerForm.Choose(this, selectedColor);
            if (chosenColor == selectedColor)
                return;
            cell.Tag = chosenColor;
            cell.Value = DxfLayerOptionsBuilder.FormatColorChoice(chosenColor);
            var previewColor = chosenColor is int aci
                ? AciColorPalette.GetPreviewColor(aci)
                : SystemColors.Window;
            cell.Style.BackColor = previewColor;
            cell.Style.ForeColor = chosenColor is int
                ? AciColorPalette.GetContrastColor(previewColor)
                : SystemColors.ControlText;
        };
        _layers.CellValidating += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 1)
                return;
            try
            {
                DxfLayerOptionsBuilder.ValidateLayerName(Convert.ToString(e.FormattedValue, CultureInfo.InvariantCulture));
            }
            catch (InvalidDataException ex)
            {
                MessageBox.Show(this, ex.Message, "Tên layer không hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                e.Cancel = true;
            }
        };
        _layers.RowTemplate.Height = 34;
        _layers.ColumnHeadersHeight = 34;
        _layers.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        _bend.Items.AddRange(new object[] { "Giữ nguyên đường dài", "Chỉ đánh dấu 2 đầu" });
        Populate(_settings);

        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new System.Drawing.Point(14, 6), Margin = new Padding(18, 4, 18, 10) };
        var layersPage = new TabPage("Layer DXF") { BackColor = UiStyles.Canvas, Padding = new Padding(12) };
        var bendPage = new TabPage("Đường chấn") { BackColor = UiStyles.Canvas, Padding = new Padding(12) };
        layersPage.Controls.Add(BuildLayerGroup());
        bendPage.Controls.Add(BuildBendTextGroup());
        tabs.TabPages.Add(layersPage);
        tabs.TabPages.Add(bendPage);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
            ColumnCount = 1,
            RowCount = 3
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        root.Controls.Add(UiStyles.CreateHeader(
            "Cài đặt xuất DXF",
            previewMode
                ? "Xem bố cục các thiết lập xuất theo từng nhóm."
                : "Điều chỉnh Layer và đường chấn."), 0, 0);
        root.Controls.Add(tabs, 0, 1);

        var save = UiStyles.CreateButton(previewMode ? "Đóng" : "Lưu cài đặt", primary: !previewMode);
        save.DialogResult = previewMode ? DialogResult.Cancel : DialogResult.None;
        var cancel = UiStyles.CreateButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        if (!previewMode)
        {
            save.Click += (_, _) =>
            {
                if (!ValidateNumberInputs()) return;
                DialogResult = DialogResult.OK;
                Close();
            };
        }
        root.Controls.Add(previewMode
            ? UiStyles.CreateFooter(save)
            : UiStyles.CreateFooter(save, cancel), 0, 2);
        Controls.Add(root);
        AcceptButton = save;
        CancelButton = previewMode ? save : cancel;
        _bend.SelectedIndexChanged += (_, _) => SetBendInputs();
        SetBendInputs();
    }

    public void ApplyTo(ExportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!ValidateNumberInputs()) throw new InvalidOperationException("Vui lòng nhập các giá trị số hợp lệ.");
        settings.BendMode = _bend.Text;
        settings.BendUpLen = ReadNumber(_upLen); settings.BendUpInset = ReadNumber(_upInset); settings.BendDownLen = ReadNumber(_downLen); settings.BendDownInset = ReadNumber(_downInset);
        settings.LayerSettings.Clear();
        settings.LayerColorSettings.Clear();
        _layers.EndEdit();
        foreach (DataGridViewRow row in _layers.Rows)
        {
            var layer = row.Tag as DxfLayerOption
                ?? throw new InvalidOperationException("Không xác định được loại layer trong cấu hình.");
            var outputName = DxfLayerOptionsBuilder.ValidateLayerName(
                Convert.ToString(row.Cells[1].Value, CultureInfo.InvariantCulture));
            settings.LayerNameSettings[layer.Name] = outputName;
            settings.LayerSettings[layer.Name] = Convert.ToBoolean(row.Cells[0].Value ?? false).ToString();
            if (layer.Name == "TEXT_MARK")
            {
                settings.LayerColorSettings.Remove(layer.Name);
                continue;
            }
            if (row.Cells[3].Tag is not int colorIndex)
                settings.LayerColorSettings.Remove(layer.Name);
            else if (colorIndex is >= 1 and <= 255)
                settings.LayerColorSettings[layer.Name] = colorIndex.ToString(CultureInfo.InvariantCulture);
            else
                throw new InvalidOperationException($"Lựa chọn màu không hợp lệ cho layer '{layer.Name}'.");
        }
    }

    private Control BuildLayerGroup()
    {
        var group = new GroupBox { Text = "Layer DXF", Dock = DockStyle.Fill };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(4, 2, 4, 2), WrapContents = false };
        buttons.Controls.Add(UiStyles.CreateButton("Chọn tất cả").Also(b => b.Margin = new Padding(0, 0, 8, 0)).Also(b => b.Click += (_, _) => SetLayers(true)));
        buttons.Controls.Add(UiStyles.CreateButton("Bỏ chọn tất cả").Also(b => b.Margin = new Padding(0, 0, 8, 0)).Also(b => b.Click += (_, _) => SetLayers(false)));
        buttons.Controls.Add(UiStyles.CreateButton("Mặc định Outer + Interior").Also(b => b.Margin = new Padding(0, 0, 8, 0)).Also(b => b.Click += (_, _) => SetDefaultLayers()));
        _layers.Dock = DockStyle.Fill;
        group.Controls.Add(_layers); group.Controls.Add(buttons); return group;
    }

    private Control BuildBendTextGroup()
    {
        var group = new GroupBox { Text = "Đường chấn", Dock = DockStyle.Fill };
        var bendSettings = CreateBendSettingsColumn();
        bendSettings.Location = new System.Drawing.Point(16, 28);
        group.Controls.Add(bendSettings);
        return group;
    }

    private TableLayoutPanel CreateBendSettingsColumn()
    {
        const int rowHeight = 42;
        var column = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            ColumnCount = 3,
            RowCount = 3,
            Padding = Padding.Empty,
            Margin = new Padding(0, 0, 12, 0)
        };
        column.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 146));
        column.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
        column.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
        for (var index = 0; index < column.RowCount; index++)
            column.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));

        column.Controls.Add(CreateSettingLabel("Kiểu đường chấn"), 0, 0);
        _bend.Anchor = AnchorStyles.Left;
        _bend.Margin = Padding.Empty;
        column.Controls.Add(_bend, 1, 0);
        column.SetColumnSpan(_bend, 2);

        column.Controls.Add(CreateSettingLabel("Bend UP: dài / mép"), 0, 1);
        AddBendNumber(column, _upLen, 1, 1);
        AddBendNumber(column, _upInset, 2, 1);

        column.Controls.Add(CreateSettingLabel("Bend DOWN: dài / mép"), 0, 2);
        AddBendNumber(column, _downLen, 1, 2);
        AddBendNumber(column, _downInset, 2, 2);
        return column;
    }

    private static Label CreateSettingLabel(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = System.Drawing.ContentAlignment.MiddleLeft,
        Margin = Padding.Empty
    };

    private static void AddBendNumber(TableLayoutPanel column, TextBox input, int targetColumn, int targetRow)
    {
        input.Anchor = AnchorStyles.Left;
        input.Margin = Padding.Empty;
        column.Controls.Add(input, targetColumn, targetRow);
    }

    private void Populate(ExportSettings s)
    {
        _bend.SelectedItem = s.BendMode; if (_bend.SelectedIndex < 0) _bend.SelectedIndex = 0;
        SetNumber(_upLen, s.BendUpLen, 0M, 1000M, 2); SetNumber(_upInset, s.BendUpInset, 0M, 1000M, 2);
        SetNumber(_downLen, s.BendDownLen, 0M, 1000M, 2); SetNumber(_downInset, s.BendDownInset, 0M, 1000M, 2);
        _layers.Rows.Clear();
        foreach (var layer in DxfLayerOptionsBuilder.LayerOptions)
        {
            bool enabled = layer.DefaultEnabled;
            if (s.LayerSettings.TryGetValue(layer.Name, out var stored))
                enabled = bool.TryParse(stored, out var value) && value;
            var colorChoice = DxfLayerOptionsBuilder.FormatColorChoice(
                DxfLayerOptionsBuilder.GetLayerColor(s, layer.Name));
            var rowIndex = _layers.Rows.Add(enabled, DxfLayerOptionsBuilder.GetOutputName(s, layer.Name), layer.Description, colorChoice);
            var layerRow = _layers.Rows[rowIndex];
            layerRow.Tag = layer;
            var colorCell = layerRow.Cells[3];
            if (DxfLayerOptionsBuilder.GetLayerColor(s, layer.Name) is int colorIndex)
            {
                colorCell.Tag = colorIndex;
                var previewColor = AciColorPalette.GetPreviewColor(colorIndex);
                colorCell.Style.BackColor = previewColor;
                colorCell.Style.ForeColor = AciColorPalette.GetContrastColor(previewColor);
                colorCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }
        }
    }

    private void SetLayers(bool value) { foreach (DataGridViewRow row in _layers.Rows) row.Cells[0].Value = value; }
    private void SetDefaultLayers()
    {
        for (var index = 0; index < _layers.Rows.Count; index++)
            _layers.Rows[index].Cells[0].Value = DxfLayerOptionsBuilder.LayerOptions[index].DefaultEnabled;
    }

    private void SetBendInputs() { bool active = _bend.SelectedIndex == 1; _upLen.Enabled = active; _upInset.Enabled = active; _downLen.Enabled = active; _downInset.Enabled = active; }
    private static TextBox Number(decimal value, int decimals, int width) => new()
    {
        Text = value.ToString($"F{decimals}", CultureInfo.CurrentCulture),
        TextAlign = HorizontalAlignment.Left,
        Width = width,
        MaxLength = 16
    };
    private static void SetNumber(TextBox input, double value, decimal min, decimal max, int decimals)
    {
        var numericValue = Math.Clamp((decimal)value, min, max);
        input.Text = numericValue.ToString($"F{decimals}", CultureInfo.CurrentCulture);
    }
    private bool ValidateNumberInputs()
    {
        return ValidateNumber(_upLen, "Bend UP - dài", 0M, 1000M, 2)
            && ValidateNumber(_upInset, "Bend UP - mép", 0M, 1000M, 2)
            && ValidateNumber(_downLen, "Bend DOWN - dài", 0M, 1000M, 2)
            && ValidateNumber(_downInset, "Bend DOWN - mép", 0M, 1000M, 2);
    }
    private bool ValidateNumber(TextBox input, string label, decimal min, decimal max, int decimals)
    {
        if (!UiNumberParser.TryParseDecimal(input.Text, CultureInfo.CurrentCulture, out var value) || value < min || value > max || decimal.Round(value, decimals) != value)
        {
            MessageBox.Show(this, $"{label} phải là số từ {min} đến {max}, tối đa {decimals} chữ số thập phân.", "Giá trị không hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            input.Focus();
            input.SelectAll();
            return false;
        }
        return true;
    }
    private static double ReadNumber(TextBox input) =>
        (double)UiNumberParser.ParseDecimal(input.Text, CultureInfo.CurrentCulture);

    private static ExportSettings CreateWorkingCopy(ExportSettings settings)
    {
        var copy = new ExportSettings();
        ExportSettingsSnapshot.From(settings).Apply(copy);
        return copy;
    }

}

internal static class ControlExtensions
{
    public static T Also<T>(this T control, Action<T> configure) where T : Control { configure(control); return control; }
}
