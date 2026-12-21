using System.Drawing;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

internal static class BulkIPropertyLayout
{
    public static void Build(Form form, Control toolbar, Control rename, Control findReplace,
        DataGridView grid, TextBox log, Control actions)
    {
        form.MinimumSize = new Size(950, 590);
        form.ClientSize = new Size(1240, 680);
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(12)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 8, 0, 0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        log.Dock = DockStyle.Fill;
        log.MinimumSize = new Size(0, 90);
        log.Margin = new Padding(0, 0, 12, 0);
        footer.Controls.Add(log, 0, 0);
        footer.Controls.Add(actions, 1, 0);

        root.Controls.Add(toolbar, 0, 0);
        root.Controls.Add(rename, 0, 1);
        root.Controls.Add(findReplace, 0, 2);
        root.Controls.Add(grid, 0, 3);
        root.Controls.Add(footer, 0, 4);
        form.Controls.Add(root);
    }

    public static Control Toolbar(Button reload, Button columns, Button addCustom, TextBox filter, ComboBox kind,
        Button selectVisible, Button clearSelection)
    {
        filter.Width = 145;
        kind.Width = 135;
        return Flow(reload, columns, addCustom, LabeledField("Lọc", filter), LabeledField("Loại", kind),
            selectVisible, clearSelection);
    }

    public static string? PromptCustomName(IWin32Window owner)
    {
        using var dialog = new Form
        {
            Text = "Thêm cột tùy chỉnh",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(450, 180)
        };
        UiStyles.Initialize(dialog);
        var name = new TextBox
        {
            Dock = DockStyle.Top, AccessibleName = "Tên Custom iProperty",
            PlaceholderText = "Ví dụ: Mã gia công"
        };
        var add = UiStyles.CreateButton("Thêm cột", primary: true);
        add.DialogResult = DialogResult.OK;
        add.Enabled = false;
        name.TextChanged += (_, _) => add.Enabled = !string.IsNullOrWhiteSpace(name.Text);
        var cancel = UiStyles.CreateButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        var content = CreateTable(1, 3);
        content.Padding = new Padding(12, 8, 12, 4);
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.Controls.Add(UiStyles.CreateFieldLabel("Tên Custom iProperty"), 0, 0);
        content.Controls.Add(name, 0, 1);
        var hint = UiStyles.CreateMutedLabel("Tên đã có sẽ mở cột hiện tại. Để tạo thuộc tính mới, nhập giá trị vào bảng, chọn hàng rồi bấm “Áp dụng thay đổi”.");
        hint.MaximumSize = new Size(410, 0);
        content.Controls.Add(hint, 0, 2);
        var footer = UiStyles.CreateFooter(add, cancel);
        footer.Dock = DockStyle.Bottom;
        footer.Height = 58;
        dialog.Controls.Add(content);
        dialog.Controls.Add(footer);
        dialog.AcceptButton = add;
        dialog.CancelButton = cancel;
        dialog.ActiveControl = name;
        return dialog.ShowDialog(owner) == DialogResult.OK ? name.Text.Trim() : null;
    }

    public static Control Rename(TextBox prefix, NumericUpDown digits, CheckBox overwrite, Button preview)
    {
        prefix.Width = 120;
        digits.Width = 64;
        return Section("Đổi mã theo loại tài liệu   ·   A – Cụm lắp ráp, P – Chi tiết, T – Tấm kim loại, L – Thư viện", Flow(LabeledField("Tiền tố", prefix),
            LabeledField("Số chữ số hậu tố", digits), overwrite, preview));
    }

    public static Control FindReplace(TextBox find, TextBox replace, ComboBox property, ComboBox scope,
        CheckBox caseSensitive, CheckBox wholeWord, CheckBox regex, Button preview, Button selectMatches)
    {
        var fields = CreateTable(4, 2);
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        AddField(fields, "Tìm", find, 0, 0);
        AddField(fields, "Thay bằng", replace, 2, 0);
        AddField(fields, "Cột", property, 0, 1);
        AddField(fields, "Phạm vi", scope, 2, 1);
        var content = CreateTable(1, 2);
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.Controls.Add(fields, 0, 0);
        content.Controls.Add(Flow(caseSensitive, wholeWord, regex, preview, selectMatches), 0, 1);
        return Section("Tìm && thay thế", content);
    }

    public static Control Actions(Button action, CheckBox save, CheckBox library, CheckBox browserName, Label status)
    {
        var panel = CreateTable(1, 5);
        panel.Dock = DockStyle.None;
        panel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        action.Dock = DockStyle.Fill;
        status.AutoSize = true;
        status.MaximumSize = new Size(340, 0);
        status.ForeColor = UiStyles.MutedText;
        panel.Controls.Add(action, 0, 0);
        panel.Controls.Add(save, 0, 1);
        panel.Controls.Add(library, 0, 2);
        panel.Controls.Add(browserName, 0, 3);
        panel.Controls.Add(status, 0, 4);
        return panel;
    }

    private static Control LabeledField(string text, Control field)
    {
        var pair = CreateTable(2, 1);
        pair.Dock = DockStyle.None;
        pair.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pair.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        AddField(pair, text, field, 0, 0, stretch: false);
        return pair;
    }

    private static void AddField(TableLayoutPanel table, string text, Control field, int column, int row, bool stretch = true)
    {
        var label = UiStyles.CreateFieldLabel(text);
        field.AccessibleName = text;
        field.Dock = DockStyle.Top;
        var host = new Panel
        {
            Width = field.Width,
            Anchor = stretch ? AnchorStyles.Left | AnchorStyles.Right : AnchorStyles.Left,
            Margin = new Padding(3, 4, 12, 4)
        };
        host.Controls.Add(field);
        void FitFieldHeight()
        {
            var height = field switch
            {
                ComboBox combo => combo.PreferredHeight,
                TextBox input => input.PreferredHeight,
                NumericUpDown number => number.PreferredHeight,
                _ => field.PreferredSize.Height
            };
            host.Height = height;
        }
        field.FontChanged += (_, _) => FitFieldHeight();
        FitFieldHeight();
        table.Controls.Add(label, column, row);
        table.Controls.Add(host, column + 1, row);
    }

    private static TableLayoutPanel CreateTable(int columns, int rows)
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = columns,
            RowCount = rows,
            Margin = Padding.Empty
        };
        for (var row = 0; row < rows; row++)
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return table;
    }

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = Padding.Empty
        };
        foreach (var control in controls)
        {
            control.Anchor = AnchorStyles.Left;
            control.Margin = new Padding(0, 4, 10, 4);
            panel.Controls.Add(control);
        }
        return panel;
    }

    private static Control Section(string title, Control content)
    {
        return new EditorSection(content)
        {
            Text = title,
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = UiStyles.Surface,
            Margin = new Padding(0, 0, 0, 6),
            Padding = new Padding(10, 6, 10, 6)
        };
    }

    private sealed class EditorSection : GroupBox
    {
        private readonly Control _content;

        public EditorSection(Control content)
        {
            _content = content;
            content.Dock = DockStyle.Top;
            Controls.Add(content);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            // The section spans its parent row. Measure wrapped controls at that width.
            var width = (Parent?.DisplayRectangle.Width ?? proposedSize.Width) - Margin.Horizontal;
            var contentWidth = Math.Max(1, width - Padding.Horizontal);
            var height = _content.GetPreferredSize(new Size(contentWidth, 0)).Height;
            return new Size(0, DisplayRectangle.Top + height + Padding.Bottom);
        }
    }
}
