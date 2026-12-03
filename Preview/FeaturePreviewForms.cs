using System.Drawing;
using System.Windows.Forms;
using InventorDxfExporter.UI.Forms;

namespace InventorDxfExporter.Preview;

internal sealed class BulkIPropertyPreviewForm : Form
{
    public BulkIPropertyPreviewForm()
    {
        Text = "Xem trước - Sửa Property hàng loạt";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(1120, 740);
        Size = new Size(1360, 860);
        PreviewUi.Initialize(this);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(10)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 126));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 184));

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(2)
        };
        AddDisabledButton(toolbar, "Tải lại");
        AddDisabledButton(toolbar, "Cột hiển thị ▾");
        toolbar.Controls.Add(FieldLabel("Lọc:"));
        toolbar.Controls.Add(new TextBox { Width = 180, Text = "Khung" });
        toolbar.Controls.Add(FieldLabel("Loại:"));
        toolbar.Controls.Add(new ComboBox
        {
            Width = 110,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Items = { "Tất cả", "Assembly", "Part", "Sheet Metal", "Thư viện" },
            SelectedIndex = 0
        });
        AddDisabledButton(toolbar, "Tick hàng đang hiện");
        AddDisabledButton(toolbar, "Bỏ tick tất cả");
        DisableInputs(toolbar);
        root.Controls.Add(toolbar, 0, 0);

        var renameGroup = new GroupBox
        {
            Text = "Đổi tên Part Number theo phân cấp lắp ráp",
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 6),
            Margin = new Padding(0, 0, 0, 4)
        };
        var renameGrid = CreateGrid(5, 2);
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        renameGrid.Controls.Add(FieldLabel("Prefix:"), 0, 0);
        renameGrid.Controls.Add(new TextBox { Dock = DockStyle.Fill, Text = "LV3" }, 1, 0);
        renameGrid.Controls.Add(FieldLabel("Số chữ số hậu tố:"), 2, 0);
        renameGrid.Controls.Add(new NumericUpDown
        {
            Minimum = 1,
            Maximum = 8,
            Value = 2,
            Width = 68,
            Anchor = AnchorStyles.Left
        }, 3, 0);
        var overwrite = new CheckBox
        {
            Text = "Ghi mới hoàn toàn (bỏ qua mã hiện có)",
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        renameGrid.Controls.Add(overwrite, 0, 1);
        renameGrid.SetColumnSpan(overwrite, 4);
        renameGrid.Controls.Add(DisabledButton("Xem trước"), 4, 1);
        DisableInputs(renameGrid);
        renameGroup.Controls.Add(renameGrid);
        root.Controls.Add(renameGroup, 0, 1);

        var findGroup = new GroupBox
        {
            Text = "Tìm && thay thế",
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 6),
            Margin = new Padding(0, 0, 0, 4)
        };
        var findGrid = CreateGrid(7, 2);
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 156));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        findGrid.Controls.Add(FieldLabel("Tìm:"), 0, 0);
        findGrid.Controls.Add(new TextBox { Dock = DockStyle.Fill, Text = "BRACKET" }, 1, 0);
        findGrid.Controls.Add(FieldLabel("Thay bằng:"), 2, 0);
        findGrid.Controls.Add(new TextBox { Dock = DockStyle.Fill, Text = "BRK" }, 3, 0);
        findGrid.Controls.Add(PreviewCheckBox("Phân biệt hoa/thường"), 4, 0);
        findGrid.Controls.Add(PreviewCheckBox("Khớp nguyên từ"), 5, 0);
        findGrid.Controls.Add(PreviewCheckBox("Regex"), 6, 0);
        findGrid.Controls.Add(FieldLabel("Cột:"), 0, 1);
        findGrid.Controls.Add(PreviewCombo("Part Number", "Description", "Material"), 1, 1);
        findGrid.Controls.Add(FieldLabel("Phạm vi:"), 2, 1);
        findGrid.Controls.Add(PreviewCombo("Các hàng đã tick", "Các hàng đang hiển thị", "Tất cả các hàng"), 3, 1);
        findGrid.Controls.Add(DisabledButton("Thay thế (xem trước)"), 4, 1);
        var tickMatches = DisabledButton("Tick hàng có chứa");
        findGrid.Controls.Add(tickMatches, 5, 1);
        findGrid.SetColumnSpan(tickMatches, 2);
        DisableInputs(findGrid);
        findGroup.Controls.Add(findGrid);
        root.Controls.Add(findGroup, 0, 2);

        var data = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            ReadOnly = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
        };
        data.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Check", Width = 48 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tên file", Width = 260 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Loại", Width = 110 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bậc", Width = 48 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Số lượng", Width = 75 });
        data.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Bỏ qua", Width = 60 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Part Number", Width = 170 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Description", Width = 210 });
        data.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Material", Width = 130 });
        data.Rows.Add(false, "LV3.iam", "Assembly", 0, 1, false, "LV3", "Khung chính", "");
        data.Rows.Add(false, "Khung.ipt", "Sheet Metal", 1, 2, false, "LV3P01", "Khung", "SS400");
        data.Rows.Add(false, "Nap.ipt", "Sheet Metal", 1, 1, false, "LV3P02", "Nắp", "SUS304");
        data.Rows.Add(false, "TaiGa.ipt", "Part", 2, 4, false, "LV3T01", "Tai gá", "SS400");
        PreviewUi.StyleGrid(data);
        root.Controls.Add(data, 0, 3);

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(8, 6, 8, 4),
            Margin = Padding.Empty
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 370));
        var log = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Text = "08:35:00  Đã tải 4 file mẫu."
        };
        footer.Controls.Add(log, 0, 0);
        var options = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Margin = Padding.Empty
        };
        options.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        options.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        options.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        options.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        options.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var close = PreviewUi.CreateButton("Đóng xem trước");
        close.Dock = DockStyle.Fill;
        close.DialogResult = DialogResult.Cancel;
        options.Controls.Add(close, 0, 0);
        options.Controls.Add(PreviewCheckBox("Lưu file sau khi áp dụng"), 0, 1);
        options.Controls.Add(PreviewCheckBox("Cho phép sửa file thư viện"), 0, 2);
        options.Controls.Add(PreviewCheckBox("Đổi tên Browser theo Part Number"), 0, 3);
        var status = new Label
        {
            Text = "Dữ liệu minh họa - không kết nối Inventor",
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft
        };
        options.Controls.Add(status, 0, 4);
        DisableInputs(options, close);
        footer.Controls.Add(options, 1, 0);
        root.Controls.Add(footer, 0, 4);

        Controls.Add(root);
        CancelButton = close;
    }

    private static TableLayoutPanel CreateGrid(int columns, int rows)
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = columns,
            RowCount = rows,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        for (var index = 0; index < rows; index++)
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / rows));
        return grid;
    }

    private static Label FieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 2, 8, 2)
    };

    private static CheckBox PreviewCheckBox(string text) => new()
    {
        Text = text,
        AutoSize = false,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(0, 3, 0, 3)
    };

    private static ComboBox PreviewCombo(params string[] values)
    {
        var combo = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(0, 4, 12, 4)
        };
        combo.Items.AddRange(values);
        combo.SelectedIndex = 0;
        return combo;
    }

    private static void AddDisabledButton(Control parent, string text) =>
        parent.Controls.Add(DisabledButton(text));

    private static Button DisabledButton(string text)
    {
        var button = PreviewUi.CreateButton(text);
        button.Enabled = false;
        return button;
    }

    private static void DisableInputs(Control parent, Control? except = null)
    {
        foreach (Control control in parent.Controls)
        {
            if (ReferenceEquals(control, except)) continue;
            if (control is Button)
            {
                control.Enabled = false;
                continue;
            }
            if (control is TextBoxBase or ComboBox or NumericUpDown or CheckBox)
                control.Enabled = false;
            DisableInputs(control, except);
        }
    }
}

internal sealed class HoleConcentricityPreviewForm : Form
{
    public HoleConcentricityPreviewForm()
    {
        Text = "Xem trước - Kiểm tra lỗ đồng tâm";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(536, 640);
        MinimumSize = new Size(536, 640);
        MaximumSize = new Size(536, 640);
        PreviewUi.Initialize(this);

        var groupA = new GroupBox
        {
            Text = "1. Chọn chi tiết (A dùng cho va chạm; A-B dùng cho lệch lỗ)",
            Location = new Point(10, 10),
            Size = new Size(500, 135)
        };
        AddLabel(groupA, "Chi tiết A:", 12, 31);
        AddTextBox(groupA, "Khung.ipt:1", 95, 28);
        AddLabel(groupA, "Chi tiết B:", 12, 63);
        AddTextBox(groupA, "Nắp.ipt:1", 95, 60);
        AddButton(groupA, "Chọn...", 405, 27, 80, 26, enabled: false);
        AddButton(groupA, "Chọn...", 405, 59, 80, 26, enabled: false);
        AddButton(groupA, "Lấy 2 chi tiết đang chọn", 95, 95, 200, 26, enabled: false);

        var groupB = new GroupBox
        {
            Text = "2. Điều kiện ghép lỗ (mm)",
            Location = new Point(10, 155),
            Size = new Size(500, 125)
        };
        AddLabel(groupB, "Dung sai đồng tâm:", 12, 31);
        AddTextBox(groupB, "0.05", 205, 28, 70);
        AddLabel(groupB, "lệch <= giá trị này = đồng tâm (đạt)", 285, 31);
        AddLabel(groupB, "Phạm vi lệch tối đa:", 12, 63);
        AddTextBox(groupB, "3", 205, 60, 70);
        AddLabel(groupB, "lệch xa hơn = BỎ QUA, không tính", 285, 63);
        AddLabel(groupB, "Khoảng cách trục tối đa:", 12, 95);
        AddTextBox(groupB, "100", 205, 92, 70);
        AddLabel(groupB, "khoảng cách dọc trục giữa 2 lỗ", 285, 95);

        var groupC = new GroupBox
        {
            Text = "3. Bộ lọc quét toàn Assembly",
            Location = new Point(10, 290),
            Size = new Size(500, 130)
        };
        AddLabel(groupC, "Số lỗ tối thiểu mỗi nhóm:", 12, 31);
        AddTextBox(groupC, "2", 205, 28, 70);
        AddLabel(groupC, "2 = mỗi vị trí có ít nhất 2 lỗ", 285, 31);
        AddLabel(groupC, "Đường kính Ø từ:", 12, 63);
        AddTextBox(groupC, "0", 205, 60, 70);
        AddLabel(groupC, "đến", 285, 63);
        AddTextBox(groupC, "0", 320, 60, 70);
        AddLabel(groupC, "(0 = không giới hạn)", 395, 63);
        AddDisabledCheckBox(groupC, "Chỉ lỗ tròn", 12, 95, 150);
        AddDisabledCheckBox(groupC, "Chỉ các Part đang chọn trong Inventor", 170, 95, 320);

        var groupD = new GroupBox
        {
            Text = "4. Xuất kết quả",
            Location = new Point(10, 430),
            Size = new Size(500, 60)
        };
        AddDisabledCheckBox(groupD, "Ghi file log .txt", 12, 26, 230);
        AddDisabledCheckBox(groupD, "Xuất CSV (mở bằng Excel)", 260, 26, 230);

        AddButton(this, "Quét toàn Assembly", 10, 500, 240, 34, enabled: false);
        AddButton(this, "Va chạm toàn Assembly (chi tiết A)", 260, 500, 250, 34, enabled: false);
        AddButton(this, "Kiểm tra lệch lỗ A-B", 10, 542, 160, 32, enabled: false);
        AddButton(this, "Xóa màu cũ", 180, 542, 160, 32, enabled: false);
        var close = AddButton(this, "Đóng xem trước", 350, 542, 160, 32);
        close.DialogResult = DialogResult.Cancel;
        CancelButton = close;
        Controls.Add(groupA);
        Controls.Add(groupB);
        Controls.Add(groupC);
        Controls.Add(groupD);
    }

    private static void AddLabel(Control parent, string text, int x, int y) =>
        parent.Controls.Add(new Label
        {
            Text = text,
            AutoSize = true,
            Location = new Point(x, y + 5)
        });

    private static void AddTextBox(Control parent, string text, int x, int y, int width = 300)
    {
        parent.Controls.Add(new TextBox
        {
            Text = text,
            ReadOnly = true,
            Location = new Point(x, y),
            Size = new Size(width, 23)
        });
    }

    private static void AddDisabledCheckBox(Control parent, string text, int x, int y, int width)
    {
        parent.Controls.Add(new CheckBox
        {
            Text = text,
            AutoSize = false,
            Enabled = false,
            Location = new Point(x, y),
            Size = new Size(width, 22)
        });
    }

    private static Button AddButton(
        Control parent,
        string text,
        int x,
        int y,
        int width,
        int height,
        bool enabled = true)
    {
        var button = new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(width, height),
            Enabled = enabled
        };
        parent.Controls.Add(button);
        return button;
    }
}

internal static class PreviewUi
{
    private static readonly Color Canvas = Color.FromArgb(245, 247, 250);
    private static readonly Color Surface = Color.White;
    private static readonly Color Text = Color.FromArgb(35, 44, 56);
    private static readonly Color Border = Color.FromArgb(222, 227, 233);

    public static void Initialize(Form form)
    {
        form.AutoScaleMode = AutoScaleMode.Dpi;
        form.Font = new Font("Segoe UI", 9F);
        form.BackColor = Canvas;
        form.ForeColor = Text;
    }

    public static Button CreateButton(string text)
    {
        return new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(94, 34),
            Padding = new Padding(10, 4, 10, 4)
        };
    }

    public static void StyleGrid(DataGridView grid)
    {
        grid.BackgroundColor = Surface;
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.EnableHeadersVisualStyles = false;
        grid.GridColor = Border;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(239, 243, 247);
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Text;
        grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 2, 6, 2);
        grid.ColumnHeadersHeight = 36;
        grid.RowTemplate.Height = 34;
        grid.DefaultCellStyle.BackColor = Surface;
        grid.DefaultCellStyle.ForeColor = Text;
        grid.DefaultCellStyle.Padding = new Padding(6, 2, 6, 2);
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(249, 250, 252);
        grid.AllowUserToResizeRows = false;
    }
}
