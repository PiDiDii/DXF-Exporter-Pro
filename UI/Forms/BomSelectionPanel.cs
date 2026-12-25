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
    private readonly Label _stageLabel = UiStyles.CreateFieldLabel("Công đoạn");
    private readonly Button _stageFilter = CreateFilterButton("Lọc theo công đoạn");
    private readonly Button _assignRows = UiStyles.CreateButton("Gán dòng đã chọn…");
    private readonly Button _assignVisible = UiStyles.CreateButton("Gán dòng đang hiện…");
    private readonly TableLayoutPanel _stageTools = new()
    {
        Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 5)
    };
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
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        BuildGrid();
        BuildStageTools();
        layout.Controls.Add(BuildFilters(), 0, 0);
        layout.Controls.Add(_stageTools, 0, 1);
        layout.Controls.Add(_grid, 0, 2);
        layout.Controls.Add(BuildSummary(), 0, 3);
        Controls.Add(layout);
        SetStages(null);
        RefreshRows();
    }

    public event EventHandler? SelectionChanged;
    internal event EventHandler? StagesChanged;
    internal IReadOnlyList<BomStage> FilteredStages => _selection.FilteredStages;
    internal bool HasStageFilter => _selection.HasStageFilter;
    public bool HasItems => _selection.Count > 0;
    public IReadOnlyList<ExportItem> SelectedItems => _selection.SelectedItems;
    public IReadOnlyList<ExportItem> VisibleItems => _selection.VisibleItems;

    internal void SetStages(BomStages? stages)
    {
        _selection.SetStages(stages);
        _grid.MultiSelect = stages is not null;
        _grid.Columns[nameof(BomColumn.Stage)]!.Visible = stages is not null;
        _stageLabel.Visible = _stageFilter.Visible = _stageTools.Visible = stages is not null;
    }

    private void BuildStageTools()
    {
        _stageTools.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _stageTools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _stageTools.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _stageTools.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var manage = UiStyles.CreateButton("Quản lý công đoạn…");
        manage.Margin = new Padding(0, 3, 8, 3);
        manage.Click += (_, _) => ManageCatalog();
        _stageTools.Controls.Add(manage, 0, 0);
        _stageTools.Controls.Add(UiStyles.CreateMutedLabel("Ctrl hoặc Shift để chọn nhiều dòng"), 1, 0);
        _stageTools.Controls.Add(_assignRows, 2, 0);
        _stageTools.Controls.Add(_assignVisible, 3, 0);
        _assignVisible.Margin = new Padding(3, 3, 0, 3);
        _assignRows.Click += (_, _) => Assign(_grid.SelectedRows.Cast<DataGridViewRow>()
            .Select(row => VisibleItems[row.Index]).ToArray());
        _assignVisible.Click += (_, _) => Assign(VisibleItems, allVisible: true);
        _grid.SelectionChanged += (_, _) => UpdateStageActions();
    }

    private void UpdateStageActions()
    {
        if (_selection.Stages is null) return;
        var count = _grid.Rows.GetRowCount(DataGridViewElementStates.Selected);
        _assignRows.Enabled = count > 0;
        _assignRows.Text = count == 0 ? "Gán dòng đã chọn…" : $"Gán {count} dòng đã chọn…";
        _assignVisible.Enabled = VisibleItems.Count > 0;
        _assignVisible.Text = $"Gán {VisibleItems.Count} dòng đang hiện…";
    }

    private bool ManageCatalog()
    {
        if (_selection.Stages is not { } stages) return false;
        using var form = new BomStageCatalogForm(stages);
        if (form.ShowDialog(this) != DialogResult.OK) return false;
        OnStagesChanged();
        return true;
    }

    private void Assign(IReadOnlyList<ExportItem> targets, bool allVisible = false)
    {
        if (_selection.Stages is not { } stages || targets.Count == 0) return;
        if (stages.Catalog.Count == 0 && (!ManageCatalog() || stages.Catalog.Count == 0)) return;
        using var form = new BomStageAssignmentForm(stages, targets, allVisible);
        if (form.ShowDialog(this) == DialogResult.OK) OnStagesChanged();
    }

    private void OnStagesChanged()
    {
        var first = _grid.FirstDisplayedScrollingRowIndex;
        _selection.RefreshStages();
        StagesChanged?.Invoke(this, EventArgs.Empty);
        RefreshRows(first);
    }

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
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 9, RowCount = 1,
            Margin = new Padding(0, 0, 0, 5)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 23));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 49));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(UiStyles.CreateFieldLabel("Vật liệu"), 0, 0);
        bar.Controls.Add(_materials, 1, 0);
        bar.Controls.Add(UiStyles.CreateFieldLabel("Độ dày"), 2, 0);
        bar.Controls.Add(_thicknesses, 3, 0);
        _stageFilter.Width = 155;
        bar.Controls.Add(_stageLabel, 4, 0);
        bar.Controls.Add(_stageFilter, 5, 0);
        bar.Controls.Add(UiStyles.CreateFieldLabel("Tìm kiếm"), 6, 0);
        bar.Controls.Add(_search, 7, 0);
        bar.Controls.Add(_clear, 8, 0);
        _clear.Margin = new Padding(0, 3, 0, 3);
        _materials.Click += (_, _) => ShowChoices(_materials, BomColumn.Material);
        _thicknesses.Click += (_, _) => ShowChoices(_thicknesses, BomColumn.Thickness);
        _stageFilter.Click += (_, _) => ShowChoices(_stageFilter, BomColumn.Stage);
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

    private string ChoiceLabel(BomColumn field, string value) => field switch
    {
        BomColumn.Stage => _selection.Stages?.Catalog.FirstOrDefault(stage => stage.Key == value)?.ToString() ?? value,
        BomColumn.Thickness when char.IsDigit(value[0]) => value + " mm",
        _ => value
    };

    private void UpdateButton(Button button, BomColumn field)
    {
        var choices = _selection.CheckedChoices(field);
        var text = choices.Count switch
        {
            0 => "Tất cả",
            1 => ChoiceLabel(field, choices.First()),
            _ => $"Đã chọn {choices.Count}"
        };
        button.Text = text.Replace("&", "&&") + "   ▾";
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
        Add(BomColumn.Stage, "Công đoạn", 170, 130);
        Add(BomColumn.Size, "Kích thước (mm)", 182, 148);
        _grid.CellValueNeeded += CellValueNeeded;
        _grid.CellMouseDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && _grid.Columns[e.ColumnIndex].Tag is BomColumn.Stage)
                Assign([VisibleItems[e.RowIndex]]);
        };
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.F2 or Keys.Enter) || _grid.CurrentCell?.OwningColumn?.Tag is not BomColumn.Stage)
                return;
            e.SuppressKeyPress = true;
            Assign([VisibleItems[_grid.CurrentCell.RowIndex]]);
        };
        _grid.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex < 0 || _grid.Columns[e.ColumnIndex].Tag is not BomColumn.Stage || e.CellStyle is null) return;
            e.CellStyle.ForeColor = e.CellStyle.SelectionForeColor =
                e.Value is BomStages.Unassigned ? Color.FromArgb(148, 80, 6) : UiStyles.Accent;
        };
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
            if (_grid.Columns[e.ColumnIndex].Tag is BomColumn.Stage)
            {
                var labels = _selection.VisibleRows[e.RowIndex].Stages.Select(stage => stage.ToString());
                e.ToolTipText = string.Join(Environment.NewLine, labels.Append("Nhấp đúp hoặc nhấn F2 để gán công đoạn."));
                return;
            }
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
            BomColumn.Stage => row.StageText,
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

    private void RefreshRows(int first = 0)
    {
        UpdateButton(_materials, BomColumn.Material);
        UpdateButton(_thicknesses, BomColumn.Thickness);
        UpdateButton(_stageFilter, BomColumn.Stage);
        _clear.Enabled = _selection.HasFilters;
        if (_grid.RowCount > VisibleItems.Count) _grid.Rows.Clear();
        _grid.RowCount = VisibleItems.Count;
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            if (column.Tag is BomColumn field)
                column.HeaderCell.SortGlyphDirection = field != _selection.SortColumn
                    ? SortOrder.None : _selection.Descending ? SortOrder.Descending : SortOrder.Ascending;
        }
        // A filter or sort may have put different parts under the same row indices.
        if (_selection.Stages is not null) _grid.ClearSelection();
        UpdateStageActions();
        if (_grid.RowCount > 0 && _grid.Visible && _grid.IsHandleCreated)
            _grid.FirstDisplayedScrollingRowIndex = Math.Clamp(first, 0, _grid.RowCount - 1);
        _grid.Invalidate();
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        _check.Enabled = SelectedItems.Count < VisibleItems.Count;
        _uncheck.Enabled = SelectedItems.Count > 0;
        var unit = _selection.Stages is null ? "Tổng số lượng" : "SL mỗi tủ";
        _summary.Text = !HasItems ? "Chưa có dữ liệu."
            : VisibleItems.Count == 0 ? "Không có chi tiết khớp bộ lọc."
            : $"Đang hiện {VisibleItems.Count}/{_selection.Count} loại    ·    Sẽ xuất {SelectedItems.Count} loại    ·    {unit} {SelectedItems.Sum(item => (long)item.Quantity)}";
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
