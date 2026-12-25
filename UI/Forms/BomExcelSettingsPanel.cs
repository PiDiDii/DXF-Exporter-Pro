using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

internal sealed class BomExcelSettingsPanel : UserControl
{
    private const int LastRow = 1_048_576;
    private const string Hint = "Chọn các thuộc tính cần ghi và nhập chữ cái của cột Excel, ví dụ A, B hoặc AA.";
    private readonly NumericUpDown _startRow = new()
    {
        Minimum = 1, Maximum = LastRow, Width = 98, AccessibleName = "Dòng bắt đầu ghi"
    };
    private readonly CheckBox _projectEnabled = new() { Text = "Tên hạng mục", AutoSize = true };
    private readonly CheckBox _orderEnabled = new() { Text = "Tên đơn hàng (Project)", AutoSize = true };
    private readonly CheckBox _dateEnabled = new() { Text = "Ngày xuất", AutoSize = true };
    private readonly CheckBox _countEnabled = new() { Text = "Số tủ (Stock Number)", AutoSize = true };
    private readonly CheckBox _stageEnabled = new() { Text = "Công đoạn", AutoSize = true };
    private readonly TextBox _projectCell = CreateAddressBox("Ô tên hạng mục", "B2");
    private readonly TextBox _orderCell = CreateAddressBox("Ô tên đơn hàng", "D2");
    private readonly TextBox _dateCell = CreateAddressBox("Ô ngày xuất", "G2");
    private readonly TextBox _countCell = CreateAddressBox("Ô số tủ", "J2");
    private readonly TextBox _stageCell = CreateAddressBox("Ô công đoạn", "R2");
    private readonly Label _hint = UiStyles.CreateMutedLabel(Hint);
    private readonly DataGridView _grid = new()
    {
        AccessibleName = "Thiết lập cột Excel", Dock = DockStyle.Fill, Margin = Padding.Empty,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeColumns = false,
        SelectionMode = DataGridViewSelectionMode.CellSelect, MultiSelect = false,
        EditMode = DataGridViewEditMode.EditOnEnter
    };
    private readonly DataGridViewCell _imageCell;

    internal BomExcelSettingsPanel(BomExportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Dock = DockStyle.Fill;
        AutoScaleMode = AutoScaleMode.Inherit;
        BackColor = UiStyles.Surface;
        Margin = Padding.Empty;
        _startRow.Value = Math.Clamp(settings.StartRow, 1, LastRow);
        BindAddress(_projectEnabled, _projectCell, settings.ProjectNameCell);
        BindAddress(_orderEnabled, _orderCell, settings.OrderNameCell);
        BindAddress(_dateEnabled, _dateCell, settings.ExportDateCell);
        BindAddress(_countEnabled, _countCell, settings.CabinetCountCell);
        BindAddress(_stageEnabled, _stageCell, settings.StageCell);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12, 8, 12, 8)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(CreateHeader(), 0, 0);
        _imageCell = PopulateGrid(settings);
        layout.Controls.Add(_grid, 0, 1);
        _hint.Margin = new Padding(0, 8, 0, 0);
        layout.Controls.Add(_hint, 0, 2);
        Controls.Add(layout);

        _startRow.ValueChanged += (_, _) =>
        {
            foreach (DataGridViewRow row in _grid.Rows) UpdateFirstCell(row);
            ClearError();
        };
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewCheckBoxCell)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || _grid.Columns[e.ColumnIndex].Name == "FirstCell") return;
            var row = _grid.Rows[e.RowIndex];
            UpdateFirstCell(row);
            ClearError();
            if (row.Cells[e.ColumnIndex] == _imageCell) ImageEnabledChanged?.Invoke(this, EventArgs.Empty);
            ColumnsChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler? ImageEnabledChanged;
    public event EventHandler? ColumnsChanged;
    internal bool OrderNameEnabled => _orderEnabled.Checked;
    internal bool CabinetCountEnabled => _countEnabled.Checked;
    public bool HasEnabledColumns => _grid.Rows.Cast<DataGridViewRow>().Any(row => row.Cells["Enabled"].Value is true);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool ImageEnabled
    {
        get => _imageCell.Value is true;
        set
        {
            if (ImageEnabled != value) _imageCell.Value = value;
        }
    }

    private static TextBox CreateAddressBox(string name, string example) => new()
    {
        Width = 98, CharacterCasing = CharacterCasing.Upper, AccessibleName = name, PlaceholderText = example
    };

    private void BindAddress(CheckBox enabled, TextBox cell, string address)
    {
        enabled.Checked = !string.IsNullOrWhiteSpace(address);
        cell.Text = enabled.Checked ? address : cell.PlaceholderText;
        cell.Enabled = enabled.Checked;
        enabled.CheckedChanged += (_, _) =>
        {
            cell.Enabled = enabled.Checked;
            ClearError();
            ColumnsChanged?.Invoke(this, EventArgs.Empty);
        };
        cell.TextChanged += (_, _) => ClearError();
    }

    private TableLayoutPanel CreateHeader()
    {
        var strip = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 6, RowCount = 2, Margin = new Padding(0, 2, 0, 10)
        };
        Control[] controls = [UiStyles.CreateFieldLabel("Dòng bắt đầu ghi"), _startRow,
            _projectEnabled, _projectCell, _dateEnabled, _dateCell,
            _stageEnabled, _stageCell, _orderEnabled, _orderCell, _countEnabled, _countCell];
        for (var i = 0; i < strip.ColumnCount; i++)
            strip.ColumnStyles.Add(i % 2 == 0 ? new ColumnStyle(SizeType.AutoSize) : new ColumnStyle(SizeType.Percent, 100f / 3));
        for (var i = 0; i < controls.Length; i++)
        {
            controls[i].Anchor = AnchorStyles.Left;
            strip.Controls.Add(controls[i], i % strip.ColumnCount, i / strip.ColumnCount);
        }
        return strip;
    }

    private DataGridViewCell PopulateGrid(BomExportSettings settings)
    {
        UiStyles.StyleGrid(_grid);
        _grid.ColumnHeadersHeight = 32;
        _grid.RowTemplate.Height = 30;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Enabled", HeaderText = "Ghi", Width = 70 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Field", HeaderText = "Thuộc tính", ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 50 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Column", HeaderText = "Cột Excel",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 25 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "FirstCell", HeaderText = "Ô đầu tiên", ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, FillWeight = 25,
            DefaultCellStyle = { ForeColor = UiStyles.MutedText } });
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            if (column.Name == "Field") continue;
            column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        }

        // Use canonical names and order, but keep the user's choices and column letters.
        foreach (var field in BomExportSettings.CreateDefaultColumns())
        {
            var mapping = settings.Columns.FirstOrDefault(item =>
                string.Equals(item.Field, field.Field, StringComparison.OrdinalIgnoreCase)) ?? field;
            var index = _grid.Rows.Add(mapping.Enabled, field.Field, mapping.Column);
            UpdateFirstCell(_grid.Rows[index]);
        }
        return _grid.Rows.Cast<DataGridViewRow>().Single(row => row.Cells["Field"].Value is "Hình ảnh").Cells["Enabled"];
    }

    private void UpdateFirstCell(DataGridViewRow row)
    {
        var enabled = row.Cells["Enabled"].Value is true;
        row.DefaultCellStyle.ForeColor = enabled ? UiStyles.Text : UiStyles.MutedText;
        var column = ColumnName(row);
        row.Cells["FirstCell"].Value = enabled && column.Length > 0 ? column + _startRow.Value : "—";
    }

    private static string ColumnName(DataGridViewRow row) =>
        (row.Cells["Column"].Value as string)?.Trim().ToUpperInvariant() ?? string.Empty;

    public bool TryApply(BomExportSettings settings, int rowCount = 0)
    {
        if (!_grid.EndEdit()) return Error(_grid, "Hãy hoàn tất việc sửa cột Excel.");
        if (!int.TryParse(_startRow.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var start)
            || start is < 1 or > LastRow || rowCount > LastRow - start + 1)
            return Error(_startRow, "Chọn dòng bắt đầu từ 1 đến 1.048.576 và để đủ chỗ cho các dòng đã chọn.");
        var addresses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool ReadCell(CheckBox option, TextBox input, out string address)
        {
            if (!TryAddress(option, input, start, rowCount, out address)) return false;
            if (address.Length == 0 || addresses.TryAdd(address, option.Text)) return true;
            return Error(input, $"“{option.Text}” và “{addresses[address]}” cùng dùng ô {address}. Hãy đổi một trong hai ô.");
        }
        if (!ReadCell(_projectEnabled, _projectCell, out var project)
            || !ReadCell(_orderEnabled, _orderCell, out var order)
            || !ReadCell(_dateEnabled, _dateCell, out var date)
            || !ReadCell(_countEnabled, _countCell, out var count)
            || !ReadCell(_stageEnabled, _stageCell, out var stage)) return false;

        var columns = new List<BomColumnMapping>();
        var used = new Dictionary<int, string>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            var field = (string)row.Cells["Field"].Value!;
            var column = ColumnName(row);
            var enabled = row.Cells["Enabled"].Value is true;
            columns.Add(new BomColumnMapping(field, enabled, column));
            if (!enabled) continue;
            int number;
            try { number = BomTemplateWriter.ColumnNumber(column); }
            catch (ArgumentException)
            {
                return Error(_grid, $"Hãy nhập cột từ A đến XFD cho “{field}”.", row.Cells["Column"]);
            }
            if (!used.TryAdd(number, field))
                return Error(_grid, $"“{field}” và “{used[number]}” cùng dùng cột {column}. Hãy đổi một trong hai cột.",
                    row.Cells["Column"]);
        }
        if (used.Count == 0) return Error(_grid, "Chọn ít nhất một thuộc tính để ghi vào Excel.");

        settings.StartRow = start;
        settings.ProjectNameCell = project;
        settings.OrderNameCell = order;
        settings.ExportDateCell = date;
        settings.CabinetCountCell = count;
        settings.StageCell = stage;
        settings.Columns = columns;
        ClearError();
        return true;
    }

    private bool TryAddress(CheckBox enabled, TextBox cell, int start, int count, out string address)
    {
        address = enabled.Checked ? cell.Text.Trim().ToUpperInvariant() : string.Empty;
        if (!enabled.Checked) return true;
        try { BomTemplateWriter.ValidateCellAddress(address); }
        catch (ArgumentException)
        {
            return Error(cell, $"Nhập địa chỉ ô hợp lệ cho “{enabled.Text}”, ví dụ {cell.PlaceholderText}.");
        }
        var digits = address.AsSpan().IndexOfAnyInRange('0', '9');
        var row = int.Parse(address.AsSpan(digits), CultureInfo.InvariantCulture);
        if (row >= start && row - start < Math.Max(count, 1))
            return Error(cell, $"Ô {address} nằm trong vùng ghi bảng kê. Hãy chọn ô khác cho “{enabled.Text}”.");
        return true;
    }

    private bool Error(Control input, string message, DataGridViewCell? cell = null)
    {
        _hint.ForeColor = Color.FromArgb(167, 48, 39);
        _hint.Text = message;
        if (cell is not null) _grid.CurrentCell = cell;
        input.Focus();
        return false;
    }

    private void ClearError()
    {
        _hint.Text = Hint;
        _hint.ForeColor = UiStyles.MutedText;
    }
}
