using InventorDxfExporter.Core;
using System.Drawing;
using System.Windows.Forms;

namespace InventorDxfExporter.UI.Forms;

internal sealed class BomStageAssignmentForm : Form
{
    public BomStageAssignmentForm(BomStages stages, IReadOnlyList<ExportItem> targets, bool allVisible)
    {
        UiStyles.Initialize(this);
        Text = "Gán công đoạn";
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        ClientSize = new Size(480, 395);
        MinimumSize = new Size(410, 310);
        var single = targets.Count == 1;
        var scope = single ? targets[0].PartNumber ?? targets[0].DetailName
            : $"{targets.Count} dòng {(allVisible ? "đang hiện" : "được tô chọn")}";
        var hint = single ? "Tích các công đoạn của chi tiết. Bỏ hết dấu tích để xóa gán."
            : "Phạm vi gán độc lập với dấu tích ở cột Xuất.";
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(UiStyles.CreateHeader(scope.Replace("&", "&&"), hint), 0, 0);
        var mode = new ComboBox
        {
            AccessibleName = "Cách gán công đoạn", Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(16, 12, 16, 2), Visible = !single
        };
        mode.Items.AddRange(["Thêm công đoạn đã tích, giữ các công đoạn khác", "Gỡ công đoạn đã tích",
            "Thay thế bằng các công đoạn đã tích", "Xóa tất cả công đoạn trên các dòng này"]);
        mode.SelectedIndex = single ? (int)BomStageEdit.Replace : (int)BomStageEdit.Add;
        layout.Controls.Add(mode, 0, 1);
        var choices = new CheckedListBox
        {
            AccessibleName = "Chọn một hoặc nhiều công đoạn", CheckOnClick = true, IntegralHeight = false,
            HorizontalScrollbar = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(16, 10, 16, 12)
        };
        var current = stages.For(targets[0].DocumentPath);
        foreach (var stage in stages.Catalog)
            choices.Items.Add(stage, single && current.Contains(stage));
        mode.SelectedIndexChanged += (_, _) => choices.Enabled = mode.SelectedIndex != (int)BomStageEdit.Clear;
        layout.Controls.Add(choices, 0, 2);
        var accept = UiStyles.CreateButton(single ? "Cập nhật" : $"Cập nhật {targets.Count} dòng", true);
        var cancel = UiStyles.CreateButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        accept.Click += (_, _) =>
        {
            var edit = (BomStageEdit)mode.SelectedIndex;
            var chosen = choices.CheckedItems.Cast<BomStage>().ToArray();
            if (!single && edit != BomStageEdit.Clear && chosen.Length == 0)
            {
                MessageBox.Show(this, "Chọn ít nhất một công đoạn.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!single && edit is BomStageEdit.Clear or BomStageEdit.Replace)
            {
                var message = edit == BomStageEdit.Clear ? "Xóa mọi công đoạn của" : "Thay thế toàn bộ công đoạn của";
                if (MessageBox.Show(this, $"{message} {scope}?", Text, MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            }
            stages.Edit(targets, edit, chosen);
            DialogResult = DialogResult.OK;
        };
        AcceptButton = accept;
        CancelButton = cancel;
        var footer = UiStyles.CreateFooter(accept, cancel);
        footer.AutoSize = true;
        layout.Controls.Add(footer, 0, 3);
        Controls.Add(layout);
    }
}
