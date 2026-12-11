using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

public static class UiStyles
{
    public static readonly Font RegularFont = new("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
    public static readonly Font SemiboldFont = new("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font ProgressFont = new("Segoe UI", 10F, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Font TitleFont = new("Segoe UI", 13F, FontStyle.Bold, GraphicsUnit.Point);
    public static readonly Color Canvas = Color.FromArgb(245, 247, 250);
    public static readonly Color Surface = Color.White;
    public static readonly Color Text = Color.FromArgb(35, 44, 56);
    public static readonly Color MutedText = Color.FromArgb(103, 113, 126);
    public static readonly Color Border = Color.FromArgb(222, 227, 233);
    public static readonly Color Accent = Color.FromArgb(35, 105, 175);
    public static readonly Color AccentLight = Color.FromArgb(226, 239, 251);

    public static void Initialize(Form form)
    {
        form.AutoScaleMode = AutoScaleMode.Dpi;
        form.Font = RegularFont;
        form.BackColor = Canvas;
        form.ForeColor = Text;
        form.Shown += (_, _) =>
        {
            if (form.WindowState != FormWindowState.Normal)
                return;

            var area = Screen.FromControl(form).WorkingArea;
            if (area.Contains(form.Bounds))
                return;

            form.MinimumSize = new Size(
                Math.Min(form.MinimumSize.Width, area.Width),
                Math.Min(form.MinimumSize.Height, area.Height));
            var width = Math.Min(form.Width, area.Width);
            var height = Math.Min(form.Height, area.Height);
            form.SetBounds(
                Math.Clamp(form.Left, area.Left, area.Right - width),
                Math.Clamp(form.Top, area.Top, area.Bottom - height),
                width, height);
        };
    }

    public static Panel CreateScrollViewport(Control content)
    {
        content.Dock = DockStyle.Top;
        var viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        viewport.Controls.Add(content);
        return viewport;
    }

    internal static void ShowOperationResult(IWin32Window owner, string title, string summary, string details,
        string? outputFolder = null)
    {
        using var form = new Form
        {
            Text = title,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(620, 390),
            MinimumSize = new Size(420, 260),
            MinimizeBox = false,
            ShowInTaskbar = false
        };
        Initialize(form);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        layout.Controls.Add(CreateHeader(title, summary), 0, 0);
        layout.Controls.Add(new TextBox
        {
            AccessibleName = "Chi tiết kết quả",
            Text = details,
            ReadOnly = true,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            Margin = new Padding(16, 8, 16, 8)
        }, 0, 1);
        var close = CreateButton("Đóng", primary: true);
        close.DialogResult = DialogResult.Cancel;
        var footer = CreateFooter(close);
        if (!string.IsNullOrWhiteSpace(outputFolder))
        {
            var open = CreateButton("Mở thư mục");
            open.Margin = close.Margin;
            open.Click += (_, _) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = outputFolder, UseShellExecute = true })?.Dispose();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(form, $"Không mở được thư mục: {ex.Message}", title,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            footer.Controls.Add(open);
        }
        layout.Controls.Add(footer, 0, 2);
        form.Controls.Add(layout);
        form.AcceptButton = close;
        form.CancelButton = close;
        form.ActiveControl = close;
        form.ShowDialog(owner);
    }

    public static Control CreateHeader(string title, string description)
    {
        var header = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Surface,
            Padding = new Padding(18, 12, 18, 10),
            Margin = Padding.Empty
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = TitleFont,
            ForeColor = Text,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        }, 0, 0);
        layout.Controls.Add(new Label
        {
            Text = description,
            Dock = DockStyle.Fill,
            ForeColor = MutedText,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        }, 0, 1);
        header.Controls.Add(layout);
        return header;
    }

    public static GroupBox CreateSection(string title)
    {
        return new GroupBox
        {
            Text = title,
            Dock = DockStyle.Fill,
            BackColor = Surface,
            ForeColor = Text,
            Padding = new Padding(12),
            Margin = new Padding(0, 0, 0, 12)
        };
    }

    public static FlowLayoutPanel CreateFooter(params Control[] controls)
    {
        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(12, 8, 16, 8),
            BackColor = Surface,
            Margin = Padding.Empty
        };
        for (var index = 0; index < controls.Length; index++)
        {
            var control = controls[index];
            control.TabIndex = controls.Length - 1 - index;
            control.Margin = new Padding(6, 2, 0, 2);
            footer.Controls.Add(control);
        }
        return footer;
    }

    public static Button CreateButton(string text, bool primary = false)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(94, 34),
            Padding = new Padding(10, 4, 10, 4),
            UseVisualStyleBackColor = !primary,
            FlatStyle = primary ? FlatStyle.Flat : FlatStyle.System
        };
        if (primary)
        {
            button.BackColor = Accent;
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderSize = 0;
        }
        return button;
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
        grid.ColumnHeadersDefaultCellStyle.Font = SemiboldFont;
        grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 2, 6, 2);
        grid.ColumnHeadersHeight = 36;
        grid.RowTemplate.Height = 34;
        grid.DefaultCellStyle.BackColor = Surface;
        grid.DefaultCellStyle.ForeColor = Text;
        grid.DefaultCellStyle.SelectionBackColor = AccentLight;
        grid.DefaultCellStyle.SelectionForeColor = Text;
        grid.DefaultCellStyle.Padding = new Padding(6, 2, 6, 2);
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(249, 250, 252);
        grid.RowHeadersVisible = false;
        grid.AllowUserToResizeRows = false;
    }

    public static Label CreateMutedLabel(string text)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = MutedText,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 2, 0, 2)
        };
    }

    public static TableLayoutPanel CreateFieldGrid(int rows)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 4, 10, 6),
            ColumnCount = 3,
            RowCount = rows
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
        for (var index = 0; index < rows; index++)
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / rows));
        return grid;
    }

    public static Label CreateFieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Height = 28,
        TextAlign = ContentAlignment.MiddleLeft,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 0, 8, 0)
    };

    public static void ConfigureFieldControl(Control control, int verticalMargin = 13)
    {
        control.AutoSize = false;
        control.Height = 28;
        control.Dock = DockStyle.None;
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        control.Margin = new Padding(0, verticalMargin, 12, verticalMargin);
    }

    public static void ConfigureFixedControl(Control control, int height = 28)
    {
        control.AutoSize = false;
        control.Height = height;
        control.Dock = DockStyle.None;
        control.Anchor = AnchorStyles.Left;
        control.Margin = new Padding(0, 0, 8, 0);
    }

    public static void ConfigureCheckOption(CheckBox checkBox, int verticalMargin = 13)
    {
        checkBox.AutoSize = false;
        checkBox.Height = 28;
        checkBox.TextAlign = ContentAlignment.MiddleLeft;
        checkBox.Dock = DockStyle.None;
        checkBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        checkBox.Margin = new Padding(0, verticalMargin, 8, verticalMargin);
    }

    public static void ConfigureActionButton(Button button, int width, int height = 32, int verticalMargin = 11)
    {
        button.AutoSize = false;
        button.Size = new Size(width, height);
        button.Dock = DockStyle.None;
        button.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        button.Margin = new Padding(4, verticalMargin, 4, verticalMargin);
    }

    public static Button CreateFolderPicker(
        Form owner,
        TextBox path,
        string buttonText,
        string description)
    {
        var button = CreateButton(buttonText);
        button.AccessibleName = description;
        path.AccessibleName ??= description;
        button.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                SelectedPath = path.Text,
                Description = description,
                ShowNewFolderButton = true
            };
            if (dialog.ShowDialog(owner) == DialogResult.OK)
                path.Text = dialog.SelectedPath;
        };
        return button;
    }
}
