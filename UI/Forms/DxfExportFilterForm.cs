using InventorDxfExporter.Core;
using System.Drawing;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

public sealed class DxfExportFilterForm : Form
{
    private readonly IReadOnlyList<ExportItem> _items;
    private readonly HashSet<string> _selectedPaths;
    private readonly ComboBox _materials = CreateFilterDropDown();
    private readonly ComboBox _thicknesses = CreateFilterDropDown();
    private readonly DataGridView _parts = CreatePartsGrid();
    private readonly Label _matchCount = new() { AutoSize = true, Anchor = AnchorStyles.Left };
    private bool _updatingFilters;

    public DxfExportFilterForm(IReadOnlyList<ExportItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _items = DxfMergeLayout.SortItems(items);
        _selectedPaths = _items.Select(item => item.DocumentPath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        UiStyles.Initialize(this);
        Text = "Lọc chi tiết xuất DXF";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(1180, 650);
        MinimumSize = new Size(980, 540);

        UpdateFilterOptions(null, null);
        _materials.SelectedIndexChanged += (_, _) => OnFilterChanged(materialChanged: true);
        _thicknesses.SelectedIndexChanged += (_, _) => OnFilterChanged(materialChanged: false);
        _parts.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_parts.IsCurrentCellDirty)
                _parts.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _parts.CellValueChanged += (_, args) =>
        {
            if (args.RowIndex < 0 || args.ColumnIndex != 0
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

        var apply = UiStyles.CreateButton("Xuất các chi tiết đã chọn", primary: true);
        apply.DialogResult = DialogResult.None;
        apply.Click += (_, _) =>
        {
            if (SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "Không có part nào khớp bộ lọc và đang được chọn.", "Không có chi tiết",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        var cancel = UiStyles.CreateButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        root.Controls.Add(UiStyles.CreateFooter(apply, cancel), 0, 2);
        Controls.Add(root);
        AcceptButton = apply;
        CancelButton = cancel;
        RefreshPartRows();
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
        FilterItems(GetSelectedValue(_materials), GetSelectedValue(_thicknesses))
            .Where(item => _selectedPaths.Contains(item.DocumentPath))
            .ToArray();

    private Control CreatePartsPanel()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = Padding.Empty,
            AutoScroll = true
        };
        var selectAll = UiStyles.CreateButton("Chọn tất cả chi tiết");
        selectAll.Click += (_, _) => SetVisiblePartsSelected(true);
        var clear = UiStyles.CreateButton("Bỏ chọn chi tiết");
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
        UpdateMatchCount();
    }

    private void RefreshPartRows()
    {
        var filteredItems = FilterItems(GetSelectedValue(_materials), GetSelectedValue(_thicknesses));
        _parts.Rows.Clear();
        foreach (var item in filteredItems)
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
        var matched = FilterItems(GetSelectedValue(_materials), GetSelectedValue(_thicknesses));
        var selectedCount = matched.Count(item => _selectedPaths.Contains(item.DocumentPath));
        _matchCount.Text = $"Số part khớp: {matched.Count} / {_items.Count}    |    Đang chọn: {selectedCount}";
    }

    private sealed record FilterOption(string? Value, string DisplayName)
    {
        public override string ToString() => DisplayName;
    }
}
