using InventorDxfExporter.Core;
using System.Drawing;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

public sealed class DxfExportFilterForm : Form
{
    private IReadOnlyList<ExportItem> _items = [];
    private readonly HashSet<string> _selectedPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly ComboBox _materials = CreateFilterDropDown();
    private readonly ComboBox _thicknesses = CreateFilterDropDown();
    private readonly DataGridView _parts = CreatePartsGrid();
    private readonly Label _matchCount = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private readonly Button _apply = UiStyles.CreateButton("Xuất DXF chi tiết đã chọn", primary: true);
    private IReadOnlyList<ExportItem> _visibleItems = [];
    private bool _updatingFilters;
    private bool _updatingSelection;

    internal DxfExportFilterForm(Func<IOperationMonitor, IReadOnlyList<ExportItem>> readRows) : this()
    {
        _apply.Enabled = false;
        _matchCount.Text = "Đang lập danh sách để lọc...";
        Shown += (_, _) =>
        {
            using var cancellation = new CancellationTokenSource();
            try
            {
                var monitor = new FilterMonitor(this, cancellation);
                var items = readRows(monitor);
                cancellation.Token.ThrowIfCancellationRequested();
                if (items.Count == 0)
                {
                    DialogResult = DialogResult.Abort;
                    return;
                }
                PopulateRows(items);
            }
            catch (OperationCanceledException) { DialogResult = DialogResult.Cancel; }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Không thể lập danh sách chi tiết: " + ex.Message,
                    "Xuất DXF", MessageBoxButtons.OK, MessageBoxIcon.Error);
                DialogResult = DialogResult.Cancel;
            }
        };
    }

    // The dialog is modal. Keep the Cancel button responsive on Inventor's STA.
    private sealed class FilterMonitor(DxfExportFilterForm form, CancellationTokenSource cancellation) : IOperationMonitor
    {
        private long _nextUpdate;
        public CancellationToken CancellationToken => cancellation.Token;

        public void Report(OperationProgress progress)
        {
            if (Environment.TickCount64 < _nextUpdate) return;
            _nextUpdate = Environment.TickCount64 + 80;
            form._matchCount.Text = $"Đang lập danh sách để lọc... {progress.Completed}/{progress.Total}";
            Application.DoEvents();
            if (form.DialogResult != DialogResult.None || form.IsDisposed)
                cancellation.Cancel();
            cancellation.Token.ThrowIfCancellationRequested();
        }
    }

    public DxfExportFilterForm(IReadOnlyList<ExportItem> items) : this() => PopulateRows(items);

    private void PopulateRows(IReadOnlyList<ExportItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = DxfMergeLayout.SortItems(items);
        _selectedPaths.UnionWith(_items.Select(item => item.DocumentPath));
        UpdateFilterOptions(null, null);
        RefreshPartRows();
    }

    private DxfExportFilterForm()
    {
        UiStyles.Initialize(this);
        Text = "Lọc chi tiết xuất DXF";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(1180, 650);
        MinimumSize = new Size(720, 430);
        _materials.AccessibleName = "Lọc theo vật liệu";
        _thicknesses.AccessibleName = "Lọc theo độ dày";
        _parts.AccessibleName = "Chi tiết xuất DXF";

        _materials.SelectedIndexChanged += (_, _) => OnFilterChanged(materialChanged: true);
        _thicknesses.SelectedIndexChanged += (_, _) => OnFilterChanged(materialChanged: false);
        _parts.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_parts.IsCurrentCellDirty)
                _parts.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _parts.CellValueChanged += (_, args) =>
        {
            if (_updatingSelection || args.RowIndex < 0 || args.ColumnIndex != 0
                || _parts.Rows[args.RowIndex].Tag is not ExportItem item)
                return;
            if (Convert.ToBoolean(_parts.Rows[args.RowIndex].Cells[0].Value ?? false))
                _selectedPaths.Add(item.DocumentPath);
            else
                _selectedPaths.Remove(item.DocumentPath);
            UpdateMatchCount();
        };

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
        root.Controls.Add(UiStyles.CreateHeader("Lọc chi tiết", "Chọn vật liệu, độ dày và các part cần xuất."), 0, 0);

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(18, 12, 18, 8),
            ColumnCount = 1,
            RowCount = 1
        };
        content.Controls.Add(CreatePartsPanel(), 0, 0);
        root.Controls.Add(content, 0, 1);

        _apply.DialogResult = DialogResult.OK;
        var cancel = UiStyles.CreateButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        root.Controls.Add(UiStyles.CreateFooter(_apply, cancel), 0, 2);
        Controls.Add(root);
        AcceptButton = _apply;
        CancelButton = cancel;
    }

    public IReadOnlyCollection<string> SelectedMaterials =>
        _materials.SelectedItem is FilterOption { Value: not null } material
            ? new[] { material.Value }
            : DxfExportFilter.GetMaterialChoices(_items).Select(choice => choice.Value).ToArray();

    public IReadOnlyCollection<string> SelectedThicknesses =>
        _thicknesses.SelectedItem is FilterOption { Value: not null } thickness
            ? new[] { thickness.Value }
            : DxfExportFilter.GetThicknessChoices(_items).Select(choice => choice.Value).ToArray();

    public IReadOnlyList<ExportItem> SelectedItems =>
        _visibleItems
            .Where(item => _selectedPaths.Contains(item.DocumentPath))
            .ToArray();

    private Control CreatePartsPanel()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoSize = true,
            Padding = Padding.Empty,
        };
        var selectAll = UiStyles.CreateButton("Chọn các dòng đang hiện");
        selectAll.Click += (_, _) => SetVisiblePartsSelected(true);
        var clear = UiStyles.CreateButton("Bỏ chọn các dòng đang hiện");
        clear.Click += (_, _) => SetVisiblePartsSelected(false);
        actions.Controls.Add(selectAll);
        actions.Controls.Add(clear);
        actions.Controls.Add(CreateFilterField("Vật liệu", _materials));
        actions.Controls.Add(CreateFilterField("Độ dày", _thicknesses));

        panel.Controls.Add(actions, 0, 0);
        panel.Controls.Add(_parts, 0, 1);
        panel.Controls.Add(_matchCount, 0, 2);
        return panel;
    }

    private static Control CreateFilterField(string title, ComboBox dropDown)
    {
        var field = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(10, 3, 0, 0),
            Padding = Padding.Empty
        };
        field.Controls.Add(new Label
        {
            Text = title,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 8, 6, 0)
        });
        field.Controls.Add(dropDown);
        return field;
    }

    private static ComboBox CreateFilterDropDown() => new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 160,
        Height = 30,
        IntegralHeight = false,
        DropDownHeight = 320,
        Margin = new Padding(0, 2, 0, 0)
    };

    private static DataGridView CreatePartsGrid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            AutoGenerateColumns = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            MultiSelect = false,
            ReadOnly = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };
        UiStyles.StyleGrid(grid);
        grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Include",
            HeaderText = "Xuất",
            FillWeight = 42,
            MinimumWidth = 48
        });
        grid.Columns.Add(CreateTextColumn("PartNumber", "Part number", 115));
        grid.Columns.Add(CreateTextColumn("Detail", "Tên chi tiết", 140));
        grid.Columns.Add(CreateTextColumn("Material", "Vật liệu", 90));
        grid.Columns.Add(CreateTextColumn("Thickness", "Độ dày", 70));
        grid.Columns.Add(CreateTextColumn("Quantity", "SL", 48));
        foreach (DataGridViewColumn column in grid.Columns)
            column.ReadOnly = column.Index != 0;
        return grid;
    }

    private static DataGridViewTextBoxColumn CreateTextColumn(string name, string header, int fillWeight) => new()
    {
        Name = name,
        HeaderText = header,
        FillWeight = fillWeight,
        ReadOnly = true,
        SortMode = DataGridViewColumnSortMode.NotSortable
    };

    private void OnFilterChanged(bool materialChanged)
    {
        if (_updatingFilters)
            return;

        var material = GetSelectedValue(_materials);
        var thickness = GetSelectedValue(_thicknesses);
        if (material is not null && thickness is not null
            && FilterItems(material, thickness).Count == 0)
        {
            if (materialChanged)
                thickness = null;
            else
                material = null;
        }

        UpdateFilterOptions(material, thickness);
        RefreshPartRows();
    }

    private void UpdateFilterOptions(string? selectedMaterial, string? selectedThickness)
    {
        _updatingFilters = true;
        try
        {
            var itemsForMaterials = DxfExportFilter.FilterItems(
                _items, null, selectedThickness is null ? null : new[] { selectedThickness });
            var itemsForThicknesses = DxfExportFilter.FilterItems(
                _items, selectedMaterial is null ? null : new[] { selectedMaterial }, null);

            PopulateDropDown(_materials, DxfExportFilter.GetMaterialChoices(itemsForMaterials), selectedMaterial);
            PopulateDropDown(_thicknesses, DxfExportFilter.GetThicknessChoices(itemsForThicknesses), selectedThickness);
        }
        finally
        {
            _updatingFilters = false;
        }
    }

    private static void PopulateDropDown(
        ComboBox dropDown,
        IReadOnlyList<DxfFilterChoice> choices,
        string? selectedValue)
    {
        dropDown.BeginUpdate();
        try
        {
            dropDown.Items.Clear();
            dropDown.Items.Add(new FilterOption(null, "Tất cả"));
            foreach (var choice in choices)
                dropDown.Items.Add(new FilterOption(choice.Value, choice.ToString()));

            var selectedIndex = 0;
            if (selectedValue is not null)
            {
                for (var index = 1; index < dropDown.Items.Count; index++)
                {
                    if (dropDown.Items[index] is FilterOption option
                        && string.Equals(option.Value, selectedValue, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = index;
                        break;
                    }
                }
            }
            dropDown.SelectedIndex = selectedIndex;
        }
        finally
        {
            dropDown.EndUpdate();
        }
    }

    private static string? GetSelectedValue(ComboBox dropDown) =>
        (dropDown.SelectedItem as FilterOption)?.Value;

    private IReadOnlyList<ExportItem> FilterItems(string? material, string? thickness) =>
        DxfExportFilter.FilterItems(
            _items,
            material is null ? null : new[] { material },
            thickness is null ? null : new[] { thickness });

    private void SetVisiblePartsSelected(bool selected)
    {
        _updatingSelection = true;
        try
        {
            foreach (DataGridViewRow row in _parts.Rows)
            {
                if (row.Tag is not ExportItem item)
                    continue;
                if (selected)
                    _selectedPaths.Add(item.DocumentPath);
                else
                    _selectedPaths.Remove(item.DocumentPath);
                row.Cells[0].Value = selected;
            }
        }
        finally
        {
            _updatingSelection = false;
        }
        UpdateMatchCount();
    }

    private void RefreshPartRows()
    {
        _visibleItems = FilterItems(GetSelectedValue(_materials), GetSelectedValue(_thicknesses));
        _parts.Rows.Clear();
        foreach (var item in _visibleItems)
        {
            var rowIndex = _parts.Rows.Add(
                _selectedPaths.Contains(item.DocumentPath),
                item.PartNumber ?? item.DetailName,
                item.DetailName,
                item.Material,
                item.Thickness,
                item.Quantity);
            _parts.Rows[rowIndex].Tag = item;
        }
        UpdateMatchCount();
    }

    private void UpdateMatchCount()
    {
        var selectedCount = _visibleItems.Count(item => _selectedPaths.Contains(item.DocumentPath));
        _apply.Enabled = selectedCount > 0;
        _matchCount.Text = _visibleItems.Count == 0
            ? "Không có chi tiết khớp bộ lọc."
            : $"Đang hiện {_visibleItems.Count}/{_items.Count} chi tiết   ·   Sẽ xuất {selectedCount} chi tiết đang hiện";
    }

    private sealed record FilterOption(string? Value, string DisplayName)
    {
        public override string ToString() => DisplayName;
    }
}
