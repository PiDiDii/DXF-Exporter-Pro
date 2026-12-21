using System.Windows.Forms;
using InventorDxfExporter.Core;
using InventorDxfExporter.UI.Forms;

namespace InventorDxfExporter.Preview;

internal sealed class BulkIPropertyPreviewForm : Form
{
    public BulkIPropertyPreviewForm()
    {
        Text = "Xem trước - Sửa thuộc tính hàng loạt";
        StartPosition = FormStartPosition.CenterParent;
        UiStyles.Initialize(this);

        var toolbar = BulkIPropertyLayout.Toolbar(
            UiStyles.CreateButton("Tải lại"), UiStyles.CreateButton("Cột hiển thị ▾"), UiStyles.CreateButton("Thêm cột tùy chỉnh"),
            new TextBox { Text = "Khung" }, SampleCombo("Tất cả", "Cụm lắp ráp", "Chi tiết", "Tấm kim loại", "Thư viện"),
            UiStyles.CreateButton("Chọn hàng hiện"), UiStyles.CreateButton("Bỏ chọn tất cả"));
        toolbar.Enabled = false;
        var rename = BulkIPropertyLayout.Rename(
            new TextBox { Text = "LV3" }, new NumericUpDown { Minimum = 1, Maximum = 8, Value = 2 },
            SampleOption("Ghi mới hoàn toàn (bỏ qua mã hiện có)"), UiStyles.CreateButton("Xem trước"));
        rename.Enabled = false;
        var findReplace = BulkIPropertyLayout.FindReplace(
            new TextBox { Text = "BRACKET" }, new TextBox { Text = "BRK" },
            SampleCombo(BulkPropertyColumn.Standard.Select(p => p.Header).Append("Mã gia công (Custom)").ToArray()),
            SampleCombo("Các hàng đã tick", "Các hàng đang hiển thị (đã lọc)", "Tất cả các hàng"),
            SampleOption("Phân biệt hoa/thường"), SampleOption("Khớp toàn từ"), SampleOption("Regex"),
            UiStyles.CreateButton("Thay thế (xem trước)"), UiStyles.CreateButton("Chọn hàng khớp nội dung"));
        findReplace.Enabled = false;

        var data = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            ReadOnly = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
        };
        data.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Chọn", Width = 52 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tên file", Width = 235 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Loại", Width = 140 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bậc", Width = 58 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Số lượng", Width = 82 });
        data.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Bỏ qua", Width = 72 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái đổi tên", Width = 165 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Part Number", Width = 135 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Description", Width = 140 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Material", Width = 105 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã gia công (Custom)", Width = 175 });
        data.Rows.Add(false, "LV3.iam", "Cụm lắp ráp", 0, 1, false, "", "LV3A01", "Khung chính", "", "");
        data.Rows.Add(false, "Khung.ipt", "Tấm kim loại", 1, 2, false, "", "LV3T02", "Khung", "SS400", "GC01");
        data.Rows.Add(false, "Nắp.ipt", "Tấm kim loại", 1, 1, false, "", "LV3T03", "Nắp", "SUS304", "GC02");
        data.Rows.Add(false, "TaiGa.ipt", "Chi tiết", 2, 4, false, "", "LV3P04", "Tai gá", "SS400", "GC03");
        UiStyles.StyleGrid(data);
        foreach (DataGridViewColumn column in data.Columns)
            column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        foreach (var columnIndex in new[] { 0, 3, 4, 5 })
            data.Columns[columnIndex].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        var log = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Text = "08:35:00  Đã tải 4 file mẫu."
        };
        var close = UiStyles.CreateButton("Đóng xem trước");
        close.DialogResult = DialogResult.Cancel;
        BulkIPropertyLayout.Build(this, toolbar, rename, findReplace, data, log,
            BulkIPropertyLayout.Actions(close,
                SampleOption("Lưu file sau khi áp dụng", enabled: false),
                SampleOption("Cho phép sửa/đổi tên file thư viện", enabled: false),
                SampleOption("Đổi cả tên Browser theo Mã chi tiết", enabled: false),
                new Label { Text = "Dữ liệu minh họa - không kết nối Inventor" }));
        CancelButton = close;
    }

    private static CheckBox SampleOption(string text, bool enabled = true) =>
        new() { Text = text, AutoSize = true, Enabled = enabled };

    private static ComboBox SampleCombo(params string[] values)
    {
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(values);
        combo.SelectedIndex = 0;
        return combo;
    }
}
