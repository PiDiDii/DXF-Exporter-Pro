using InventorDxfExporter.Core;
using System.Drawing;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

internal sealed class BomStageCatalogForm : Form
{
    private readonly BomStages _stages;
    private readonly DataGridView _grid = new()
    {
        AccessibleName = "Danh mục công đoạn", Dock = DockStyle.Fill,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        Margin = new Padding(12, 0, 12, 8)
    };

    public BomStageCatalogForm(BomStages stages)
    {
        _stages = stages;
        UiStyles.Initialize(this);
        Text = "Quản lý công đoạn";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        ClientSize = new Size(580, 420);
        MinimumSize = new Size(480, 320);

        UiStyles.StyleGrid(_grid);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã", FillWeight = 22 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tên công đoạn", FillWeight = 56 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Đã gán", ReadOnly = true, FillWeight = 22 });
        foreach (DataGridViewColumn column in _grid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
        foreach (var stage in stages.Catalog) AddRow(stage);

        var tools = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(9, 6, 9, 2)
        };
        void AddButton(string text, Action action)
        {
            var button = UiStyles.CreateButton(text);
            button.Click += (_, _) => action();
            tools.Controls.Add(button);
        }
        AddButton("Thêm", AddStage);
        AddButton("Xóa", () =>
        {
            if (_grid.CurrentRow is { } row) _grid.Rows.RemoveAt(row.Index);
        });
        AddButton("Lên ↑", () => MoveStage(-1));
        AddButton("Xuống ↓", () => MoveStage(1));

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var hint = UiStyles.CreateMutedLabel("Nhấp đúp để sửa mã hoặc tên. Bấm “Áp dụng công đoạn” ở cửa sổ BOM để ghi vào cụm.");
        hint.Margin = new Padding(12, 0, 12, 10);
        var ok = UiStyles.CreateButton("Cập nhật", true);
        ok.Click += (_, _) => SaveCatalog();
        var cancel = UiStyles.CreateButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        CancelButton = cancel;
        var footer = UiStyles.CreateFooter(ok, cancel);
        footer.AutoSize = true;
        layout.Controls.Add(tools, 0, 0);
        layout.Controls.Add(_grid, 0, 1);
        layout.Controls.Add(hint, 0, 2);
        layout.Controls.Add(footer, 0, 3);
        Controls.Add(layout);
        Shown += (_, _) => { if (_grid.RowCount == 0) AddStage(); };
    }

    private void AddRow(BomStage stage)
    {
        var index = _grid.Rows.Add(stage.Code, stage.Name, _stages.AssignmentCount(stage.Id));
        _grid.Rows[index].Tag = stage;
    }

    private void AddStage()
    {
        if (!_grid.EndEdit()) return;
        var codes = _grid.Rows.Cast<DataGridViewRow>().Select(row => row.Cells[0].Value?.ToString()?.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var number = 1;
        while (codes.Contains($"CD{number:00}")) number++;
        AddRow(new BomStage($"CD{number:00}", ""));
        _grid.CurrentCell = _grid.Rows[_grid.RowCount - 1].Cells[1];
        _grid.BeginEdit(true);
    }

    private void MoveStage(int offset)
    {
        if (!_grid.EndEdit() || _grid.CurrentRow is not { } row) return;
        var target = row.Index + offset;
        if (target < 0 || target >= _grid.RowCount) return;
        _grid.Rows.RemoveAt(row.Index);
        _grid.Rows.Insert(target, row);
        _grid.CurrentCell = row.Cells[1];
    }

    private void SaveCatalog()
    {
        if (!_grid.EndEdit()) return;
        var catalog = _grid.Rows.Cast<DataGridViewRow>().Select(row => ((BomStage)row.Tag!) with
        {
            Code = row.Cells[0].Value?.ToString() ?? "",
            Name = row.Cells[1].Value?.ToString() ?? ""
        }).ToArray();
        var removed = _stages.Catalog.Where(old => catalog.All(stage => stage.Id != old.Id)).ToArray();
        var assignments = removed.Sum(old => _stages.AssignmentCount(old.Id));
        if (assignments > 0 && MessageBox.Show(this,
            $"Xóa {removed.Length} công đoạn sẽ gỡ {assignments} lượt gán, kể cả các chi tiết đang ẩn. Tiếp tục?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        try
        {
            _stages.SetCatalog(catalog);
            DialogResult = DialogResult.OK;
        }
        catch (ArgumentException ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
