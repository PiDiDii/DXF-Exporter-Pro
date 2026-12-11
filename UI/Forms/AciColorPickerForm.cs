using System.Drawing;
using System.Globalization;
using InventorDxfExporter.Core;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

internal sealed class AciColorPickerForm : Form
{
    private AciColorPickerForm(int? selectedColor)
    {
        SelectedColor = selectedColor;
        UiStyles.Initialize(this);
        Text = "Chọn màu ACI";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(560, 440);
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 320));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.Controls.Add(BuildPalette(selectedColor), 0, 0);
        root.Controls.Add(BuildActions(), 0, 1);
        root.Controls.Add(BuildStatus(selectedColor), 0, 2);
        Controls.Add(root);
    }

    private Control BuildPalette(int? selectedColor)
    {
        var palette = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 10,
            RowCount = 7,
            Margin = new Padding(0)
        };
        for (var column = 0; column < 10; column++)
            palette.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 10));
        for (var row = 0; row < 7; row++)
            palette.RowStyles.Add(new RowStyle(SizeType.Percent, row < 4 ? 14 : 12));

        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 10; column++)
            {
                var colorIndex = row * 10 + column + 1;
                palette.Controls.Add(CreateSwatch(colorIndex, selectedColor), column, row);
            }
        }

        palette.Controls.Add(new Label
        {
            Text = "Xám",
            TextAlign = ContentAlignment.MiddleRight,
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 0, 6, 0)
        }, 0, 4);
        for (var index = 250; index <= 255; index++)
            palette.Controls.Add(CreateSwatch(index, selectedColor), index - 249, 4);

        palette.Controls.Add(new Label
        {
            Text = "Tùy chỉnh",
            TextAlign = ContentAlignment.MiddleRight,
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 0, 6, 0)
        }, 0, 5);
        for (var index = 241; index <= 249; index++)
            palette.Controls.Add(CreateSwatch(index, selectedColor), index - 240, 5);

        palette.Controls.Add(new Label
        {
            Text = "Mặc định",
            TextAlign = ContentAlignment.MiddleCenter,
            Dock = DockStyle.Fill
        }, 0, 6);
        var defaultSwatch = CreateSwatch(null, selectedColor);
        palette.SetColumnSpan(defaultSwatch, 3);
        palette.Controls.Add(defaultSwatch, 1, 6);
        return palette;
    }

    private Button CreateSwatch(int? colorIndex, int? selectedColor)
    {
        var previewColor = colorIndex is int aci
            ? AciColorPalette.GetPreviewColor(aci)
            : SystemColors.Control;
        var swatch = new Button
        {
            BackColor = previewColor,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(1),
            Dock = DockStyle.Fill,
            Text = colorIndex?.ToString(CultureInfo.InvariantCulture) ?? "Mặc định",
            AccessibleName = colorIndex is int code ? $"Màu ACI {code}" : "Màu mặc định",
            ForeColor = previewColor.GetBrightness() > 0.5f ? Color.Black : Color.White,
            UseVisualStyleBackColor = false
        };
        swatch.FlatAppearance.BorderColor = selectedColor == colorIndex
            ? Color.FromArgb(0, 120, 215)
            : Color.FromArgb(150, 150, 150);
        swatch.FlatAppearance.BorderSize = selectedColor == colorIndex ? 3 : 1;
        swatch.Click += (_, _) =>
        {
            SelectedColor = colorIndex;
            DialogResult = DialogResult.OK;
            Close();
        };
        return swatch;
    }

    private Control BuildActions()
    {
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        var cancel = UiStyles.CreateButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        var ok = UiStyles.CreateButton("OK", primary: true);
        ok.Click += (_, _) =>
        {
            DialogResult = DialogResult.OK;
            Close();
        };
        actions.Controls.Add(ok);
        actions.Controls.Add(cancel);
        CancelButton = cancel;
        return actions;
    }

    private Control BuildStatus(int? selectedColor)
    {
        return new Label
        {
            Text = selectedColor is int aci ? $"Đang chọn: ACI {aci}" : "Màu mặc định",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
    }

    public int? SelectedColor { get; private set; }

    public static int? Choose(IWin32Window owner, int? selectedColor)
    {
        using var picker = new AciColorPickerForm(selectedColor);
        return picker.ShowDialog(owner) == DialogResult.OK ? picker.SelectedColor : selectedColor;
    }
}
