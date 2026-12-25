using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using System.Drawing;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

internal sealed class BomBatchPreviewForm : Form
{
    public BomBatchPreviewForm(IReadOnlyList<BomExportFile> files, IReadOnlyList<ExportItem> selected,
        int? cabinetCount, bool draft)
    {
        UiStyles.Initialize(this);
        Text = "Kiểm tra trước khi xuất BOM";
        ClientSize = new Size(1010, 540);
        MinimumSize = new Size(800, 405);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));

        var quantity = selected.Sum(item => (long)item.Quantity);
        string Total(long perUnit) => cabinetCount is int n ? ((decimal)n * perUnit).ToString("0") : "—";
        var title = $"{files.Count} tệp    ·    {selected.Count} loại vật tư    ·    {quantity} cái/tủ";
        if (cabinetCount is int n) title += $"    ·    {n} tủ cần {Total(quantity)} cái";
        layout.Controls.Add(UiStyles.CreateHeader(title,
            "Vật tư qua nhiều công đoạn xuất hiện ở từng BOM. Tổng vật tư ở trên chỉ tính mỗi chi tiết một lần."), 0, 0);

        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, Margin = new Padding(14, 10, 14, 6),
            ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            AccessibleName = "Danh sách tệp BOM"
        };
        UiStyles.StyleGrid(grid);
        void Column(string label, int width, bool fill = false) => grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = label, Width = width, MinimumWidth = 65,
            AutoSizeMode = fill ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        Column("Công đoạn", 152);
        Column("Loại", 70);
        Column("SL/tủ", 80);
        Column("Tổng SL", 95);
        Column("Tên tệp", 250, true);
        Column("Ghi tệp", 90);
        foreach (var file in files)
        {
            var group = file.Group;
            var index = grid.Rows.Add(group.StageName, group.Items.Count, group.Quantity, Total(group.Quantity),
                file.FileName, file.ReplacesFile ? "Ghi đè" : "Tạo mới");
            var row = grid.Rows[index];
            row.Cells[4].ToolTipText = file.Output.OutputPath;
            if (group.Unassigned) row.Cells[0].Style.ForeColor = Color.DarkOrange;
            if (file.ReplacesFile) row.Cells[5].Style.ForeColor = Color.Firebrick;
        }
        layout.Controls.Add(grid, 0, 1);

        int existing = files.Count(file => file.ReplacesFile);
        int missing = files.Where(file => file.Group.Unassigned).Sum(file => file.Group.Items.Count);
        var notices = new List<string>();
        if (missing > 0) notices.Add($"{missing} loại chưa gán sẽ xuất riêng. Chọn Quay lại để phân công.");
        if (draft) notices.Add("Đang dùng phân công tạm. Xuất Excel sẽ không lưu phân công vào Assembly.");
        if (existing > 0) notices.Add($"Sẽ thay thế {existing} tệp đã tồn tại trong thư mục đích.");
        var notice = UiStyles.CreateMutedLabel(string.Join(Environment.NewLine, notices));
        notice.ForeColor = Color.FromArgb(146, 67, 9);
        notice.Margin = new Padding(18, 4, 18, 8);
        notice.Visible = notices.Count > 0;
        layout.Controls.Add(notice, 0, 2);

        var ok = UiStyles.CreateButton(existing > 0 ? $"Xuất và ghi đè {existing} tệp" : $"Xuất {files.Count} tệp", true);
        ok.DialogResult = DialogResult.OK;
        var back = UiStyles.CreateButton("Quay lại");
        back.DialogResult = DialogResult.Cancel;
        CancelButton = back;
        layout.Controls.Add(UiStyles.CreateFooter(ok, back), 0, 3);
        Controls.Add(layout);
        ActiveControl = back;
    }
}
