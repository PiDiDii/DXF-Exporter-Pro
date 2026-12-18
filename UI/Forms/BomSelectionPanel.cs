using InventorDxfExporter.Core;
using System.Drawing;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

internal sealed class BomSelectionPanel : UserControl
{
    private readonly BomSelection _selection = new();
    private ContextMenuStrip? _filterMenu;
    private readonly Button _materials = CreateFilterButton("Lọc theo vật liệu");
    private readonly Button _thicknesses = CreateFilterButton("Lọc theo độ dày");
    private readonly TextBox _search = new()
    {
        AccessibleName = "Tìm chi tiết", PlaceholderText = "Tìm Part Number, tên chi tiết hoặc tên tệp",
        Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 8, 0)
    };
    private readonly Button _clear = UiStyles.CreateButton("Xóa bộ lọc");
    private readonly Button _check = UiStyles.CreateButton("Chọn các dòng đang hiện");
    private readonly Button _uncheck = UiStyles.CreateButton("Bỏ chọn các dòng đang hiện");
    private readonly Label _summary = new()
    {
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiStyles.Accent,
        AutoEllipsis = true, Margin = new Padding(0, 0, 4, 0)
    };
    private readonly DataGridView _grid = new()
    {
        AccessibleName = "Danh sách xuất BOM", Dock = DockStyle.Fill, Margin = Padding.Empty,
        VirtualMode = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        AutoGenerateColumns = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };

    public BomSelectionPanel()
    {
        Dock = DockStyle.Fill;
        AutoScaleMode = AutoScaleMode.Inherit;
        Margin = Padding.Empty;
        Padding = new Padding(10, 4, 10, 4);
        BackColor = UiStyles.Surface;
        ForeColor = UiStyles.Text;
        Font = UiStyles.RegularFont;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        BuildGrid();
        layout.Controls.Add(BuildFilters(), 0, 0);
        layout.Controls.Add(_grid, 0, 1);
        layout.Controls.Add(BuildSummary(), 0, 2);
        Controls.Add(layout);
        RefreshRows();
    }

    public event EventHandler? SelectionChanged;
    public bool HasItems => _selection.Count > 0;
    public IReadOnlyList<ExportItem> SelectedItems => _selection.SelectedItems;
    public IReadOnlyList<ExportItem> VisibleItems => _selection.VisibleItems;

    public void SetItems(IReadOnlyList<ExportItem> items)
    {
        _selection.SetItems(items);
        ClearSearchAndRefresh();
    }

    public void UpdateSizes(IReadOnlyList<ExportItem> items)
    {
        _selection.UpdateSizes(items);
        _grid.Invalidate();
        UpdateSummary();
    }

    private Control BuildFilters()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 7, RowCount = 1,
            Margin = new Padding(0, 0, 0, 5)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 23));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 49));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(UiStyles.CreateFieldLabel("Vật liệu"), 0, 0);
        bar.Controls.Add(_materials, 1, 0);
        bar.Controls.Add(UiStyles.CreateFieldLabel("Độ dày"), 2, 0);
        bar.Controls.Add(_thicknesses, 3, 0);
        bar.Controls.Add(UiStyles.CreateFieldLabel("Tìm kiếm"), 4, 0);
        bar.Controls.Add(_search, 5, 0);
        bar.Controls.Add(_clear, 6, 0);
        _clear.Margin = new Padding(0, 3, 0, 3);
        _materials.Click += (_, _) => ShowChoices(_materials, BomColumn.Material);
        _thicknesses.Click += (_, _) => ShowChoices(_thicknesses, BomColumn.Thickness);
        _search.TextChanged += SearchChanged;
        _search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) e.SuppressKeyPress = true;
        };
        _clear.Click += (_, _) =>
        {
            _selection.ClearFilters();
            ClearSearchAndRefresh();
        };
        return bar;
    }

    private void SearchChanged(object? sender, EventArgs e)
    {
        _selection.Search(_search.Text);
        RefreshRows();
    }

    private void ClearSearchAndRefresh()
    {
        _search.TextChanged -= SearchChanged;
        _search.Clear();
        _search.TextChanged += SearchChanged;
        RefreshRows();
    }

    private static Button CreateFilterButton(string label) => new()
    {
        AccessibleName = label, Anchor = AnchorStyles.Left | AnchorStyles.Right,
        FlatStyle = FlatStyle.Flat, AutoEllipsis = true, UseMnemonic = false,
        Height = 30, Margin = new Padding(0, 0, 12, 0)
    };

    private void ShowChoices(Button button, BomColumn field)
    {
        _filterMenu?.Dispose();
        var menu = _filterMenu = new ContextMenuStrip
        {
            Font = UiStyles.RegularFont, ShowImageMargin = false, ShowCheckMargin = true,
            MinimumSize = new Size(button.Width, 0)
        };
        menu.Items.Add(new ToolStripMenuItem("Tất cả"));
        menu.Items.Add(new ToolStripSeparator());
        foreach (var (value, count) in _selection.Choices(field))
        {
            var label = ChoiceLabel(field, value).Replace("&", "&&");
            menu.Items.Add(new ToolStripMenuItem($"{label}  ({count})") { Tag = value });
        }
        void UpdateChecks()
        {
            var choices = _selection.CheckedChoices(field);
            foreach (var option in menu.Items.OfType<ToolStripMenuItem>())
                option.Checked = option.Tag is string value ? choices.Contains(value) : choices.Count == 0;
        }
        UpdateChecks();
        menu.ItemClicked += (_, e) =>
        {
            if (e.ClickedItem is not ToolStripMenuItem option) return;
            _selection.ToggleFilter(field, option.Tag as string);
            UpdateChecks();
            RefreshRows();
        };
        // Allow several checks before the user clicks outside or presses Esc.
        menu.Closing += (_, e) => e.Cancel = e.CloseReason == ToolStripDropDownCloseReason.ItemClicked;
        menu.Show(button, 0, button.Height);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _filterMenu?.Dispose();
        base.Dispose(disposing);
    }

    private static string ChoiceLabel(BomColumn field, string value) =>
        field == BomColumn.Thickness && char.IsDigit(value[0]) ? value + " mm" : value;

    private void UpdateButton(Button button, BomColumn field)
    {
        var choices = _selection.CheckedChoices(field);
        var text = choices.Count switch
        {
            0 => "Tất cả",
            1 => ChoiceLabel(field, choices.First()),
            _ => $"Đã chọn {choices.Count}"
        };
        button.Text = text + "   ▾";
        button.Enabled = HasItems;
        button.FlatAppearance.BorderColor = choices.Count > 0 ? UiStyles.Accent : UiStyles.Border;
        button.BackColor = choices.Count > 0 ? UiStyles.AccentLight : UiStyles.Surface;
    }

    private void BuildGrid()
    {
        UiStyles.StyleGrid(_grid);
        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Include", HeaderText = "Xuất", MinimumWidth = 52, FillWeight = 50,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        void Add(BomColumn field, string text, int weight, int minimumWidth)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = field.ToString(), Tag = field, HeaderText = text, ReadOnly = true,
                FillWeight = weight, MinimumWidth = minimumWidth, SortMode = DataGridViewColumnSortMode.Programmatic
            });
        }
        Add(BomColumn.PartNumber, "Part Number", 160, 120);
        Add(BomColumn.DetailName, "Tên chi tiết", 195, 120);
        Add(BomColumn.Material, "Vật liệu", 115, 92);
        Add(BomColumn.Thickness, "Độ dày (mm)", 115, 117);
        Add(BomColumn.Quantity, "SL", 58, 55);
        Add(BomColumn.Size, "Kích thước (mm)", 182, 148);
        _grid.CellValueNeeded += CellValueNeeded;
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewCheckBoxCell)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValuePushed += (_, e) =>
        {
            if (e.ColumnIndex != 0 || e.RowIndex < 0 || e.RowIndex >= VisibleItems.Count) return;
            _selection.SetChecked(VisibleItems[e.RowIndex], e.Value is true);
            UpdateSummary();
        };
        _grid.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= VisibleItems.Count || e.ColumnIndex < 0) return;
            var item = VisibleItems[e.RowIndex];
            e.ToolTipText = _grid.Columns[e.ColumnIndex].Tag is BomColumn.Size
                ? item.FlatPatternSizeIssue ?? (item.FlatPatternXmm is null ? "Bấm “Xem kích thước” để đọc kích thước." : "")
                : item.DocumentPath;
        };
        _grid.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || e.ColumnIndex < 0 ||
                _grid.Columns[e.ColumnIndex].Tag is not BomColumn column) return;
            _selection.SortBy(column);
            RefreshRows();
        };
    }

    private void CellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= VisibleItems.Count || e.ColumnIndex < 0) return;
        var row = _selection.VisibleRows[e.RowIndex];
        var item = row.Item;
        e.Value = _grid.Columns[e.ColumnIndex].Tag switch
        {
            BomColumn.PartNumber => row.PartNumber,
            BomColumn.DetailName => item.DetailName,
            BomColumn.Material => row.Material,
            BomColumn.Thickness => row.Thickness,
            BomColumn.Quantity => item.Quantity,
            BomColumn.Size => item.FlatPatternSizeIssue switch
            {
                "Chưa có Flat Pattern" => "Chưa trải phẳng",
                not null => "Không đọc được",
                _ when item.FlatPatternXmm is null => "Chưa đọc",
                _ => BomDimensionFormatter.Format(item.FlatPatternXmm, item.FlatPatternYmm, item.Thickness)
            },
            _ => _selection.IsChecked(item)
        };
    }

    private Control BuildSummary()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 1,
            Margin = new Padding(0, 4, 0, 0)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(_summary, 0, 0);
        bar.Controls.Add(_check, 1, 0);
        bar.Controls.Add(_uncheck, 2, 0);
        _uncheck.Margin = new Padding(3, 3, 0, 3);
        _check.Click += (_, _) => SelectVisible(true);
        _uncheck.Click += (_, _) => SelectVisible(false);
        return bar;
    }

    private void SelectVisible(bool value)
    {
        _selection.SetVisibleChecked(value);
        _grid.InvalidateColumn(0);
        UpdateSummary();
    }

    private void RefreshRows()
    {
        UpdateButton(_materials, BomColumn.Material);
        UpdateButton(_thicknesses, BomColumn.Thickness);
        _clear.Enabled = _selection.HasFilters;
        if (_grid.RowCount > VisibleItems.Count) _grid.Rows.Clear();
        _grid.RowCount = VisibleItems.Count;
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            if (column.Tag is BomColumn field)
                column.HeaderCell.SortGlyphDirection = field != _selection.SortColumn
                    ? SortOrder.None : _selection.Descending ? SortOrder.Descending : SortOrder.Ascending;
        }
        if (_grid.RowCount > 0 && _grid.Visible && _grid.IsHandleCreated)
            _grid.FirstDisplayedScrollingRowIndex = 0;
        _grid.Invalidate();
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        _check.Enabled = SelectedItems.Count < VisibleItems.Count;
        _uncheck.Enabled = SelectedItems.Count > 0;
        _summary.Text = !HasItems ? "Chưa có dữ liệu."
            : VisibleItems.Count == 0 ? "Không có chi tiết khớp bộ lọc."
            : $"Đang hiện {VisibleItems.Count}/{_selection.Count} loại    ·    Sẽ xuất {SelectedItems.Count} loại    ·    Tổng số lượng {SelectedItems.Sum(item => (long)item.Quantity)}";
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
