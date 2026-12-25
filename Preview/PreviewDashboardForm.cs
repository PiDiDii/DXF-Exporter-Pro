using InventorDxfExporter.Services;
using InventorDxfExporter.Core;
using InventorDxfExporter.Commands;
using InventorDxfExporter.UI.Forms;

namespace InventorDxfExporter.Preview;

internal sealed class PreviewDashboardForm : Form
{
    private readonly ListBox _forms = new() { Dock = DockStyle.Fill };
    private readonly (string Name, Action Open)[] _previews;

    public PreviewDashboardForm()
    {
        Text = "Xem trước giao diện DXF Exporter";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new System.Drawing.Size(600, 460);

        var preflight = CreatePreflightResult();
        ExportItem[] parts =
        [
            new(@"C:\Mau\KhungTrai.ipt", "Khung trái", "SPCC", "T2", 2, 350, 210, PartNumber: "KT-001"),
            new(@"C:\Mau\NapTren.ipt", "Nắp trên", "SUS304", "T3", 1, 450, 270, PartNumber: "NT-002"),
            new(@"C:\Mau\TaiGa.ipt", "Tai gá", "SPCC", "T2", 8, 75, 45, PartNumber: "TG-003")
        ];
        _previews = new (string Name, Action Open)[]
        {
            ("Cài đặt xuất DXF", () => ShowDialog(new ExportSettingsForm(CreateSettings(), previewMode: true))),
            ("Xuất DXF", () => ShowDialog(new DxfExportForm(CreateSettings()))),
            ("Chọn chi tiết xuất DXF", () => ShowDialog(new DxfExportFilterForm(parts))),
            ("Convert STEP", () => ShowDialog(new ConvertStepForm(CreateSettings()))),
            ("Xuất STEP", () => ShowDialog(StepExportForm.CreatePreviewForm())),
            ("Cài đặt xuất STEP", () => ShowDialog(new StepExportSettingsForm(new StepExportSettings()))),
            ("Tệp STEP trùng đường dẫn", () => ShowDialog(new StepDuplicateForm(
                @"C:\Mau\CumLapRap\TaiLieuSanXuat\PhuongAnA\STEP\Cum-Khung-Trai-Tham-Khao.stp"))),
            ("Xuất BOM", ShowBomPreview),
            ("Sửa Property hàng loạt", () => ShowDialog(new BulkIPropertyPreviewForm())),
            ("Kiểm tra lỗ và đếm bu lông", ShowHoleInspectionPreview),
            ("Kiểm tra trước khi xuất", () => ShowDialog(new PreflightReviewForm(preflight))),
            ("Tiến trình thao tác", ShowProgressPreview)
        };
        foreach (var preview in _previews) _forms.Items.Add(preview.Name);
        _forms.SelectedIndex = 0;
        _forms.DoubleClick += (_, _) => OpenSelected();

        var note = new Label
        {
            Text = "Chọn một màn hình để xem. Dữ liệu là minh họa; preview không kết nối Inventor hoặc sửa/tạo file.",
            Dock = DockStyle.Fill,
            AutoSize = false,
            TextAlign = System.Drawing.ContentAlignment.MiddleLeft
        };
        var open = new Button { Text = "Mở xem trước", AutoSize = true };
        open.Click += (_, _) => OpenSelected();
        var close = new Button { Text = "Đóng", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        buttons.Controls.Add(close);
        buttons.Controls.Add(open);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            ColumnCount = 1,
            RowCount = 3
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.Controls.Add(note, 0, 0);
        layout.Controls.Add(_forms, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);
        AcceptButton = open;
        CancelButton = close;
    }

    private void OpenSelected()
    {
        if (_forms.SelectedIndex >= 0) _previews[_forms.SelectedIndex].Open();
    }

    private void ShowDialog(Form form)
    {
        using (form) form.ShowDialog(this);
    }

    private void ShowBomPreview()
    {
        var settings = new BomExportSettings
        {
            ProjectNameCell = "B2", ExportDateCell = "G2", StartRow = 5,
            Columns = [new("STT", true, "A"), new("Tên chi tiết", true, "B"), new("Hình ảnh", false, "Q"),
                new("Kích thước", true, "C"), new("Độ dày", true, "D"), new("Vật liệu", true, "E"), new("Số lượng", true, "G")],
            TemplatePath = @"D:\Mẫu\BOM vật tư chính.xlsx", OutputDirectory = @"D:\Dự án\Bảng kê"
        };
        ExportItem[] parts =
        [
            new(@"C:\Mau\TamDe.ipt", "Tấm đế", "SS400", "T1.5", 4, 500, 300, PartNumber: "LV5.2_T01"),
            new(@"C:\Mau\TamHong.ipt", "Tấm hông", "SS400", "T1.5", 2, 400, 250, PartNumber: "LV5.2_T02"),
            new(@"C:\Mau\NapTren.ipt", "Tấm nắp", "SUS304", "T2", 1, 600, 400, PartNumber: "LV5.2_T03"),
            new(@"C:\Mau\TaiGa.ipt", "Tai gá", "ZAM", "T3", 6, 120, 80, PartNumber: "LV5.2_T04"),
            new(@"C:\Mau\Khung.ipt", "Khung trái", "SS400", "T2", 2, 350, 210, PartNumber: "LV5.2_T05")
        ];
        using var form = new BomForm(settings, "LV5.2", null);
        form.ReloadRequested += (_, _) =>
        {
            var stages = BomStages.Parse("", @"C:\Mau\LV5.2.iam");
            var cut = new BomStage("CD01", "Cắt");
            var bend = new BomStage("CD02", "Chấn");
            stages.SetCatalog([cut, bend]);
            stages.SetFor(parts[0].DocumentPath, [cut, bend]);
            stages.SetFor(parts[1].DocumentPath, [cut, bend]);
            stages.SetFor(parts[2].DocumentPath, [cut]);
            stages.SetFor(parts[3].DocumentPath, [bend]);
            form.SetItems(parts.Select(p => p with { FlatPatternXmm = null, FlatPatternYmm = null }).ToArray(),
                [], stages, "Đơn hàng mẫu", "10");
        };
        form.SizesRequested += (_, _) => form.UpdateSizes(
            parts.Where(p => form.VisibleItems.Any(row => row.DocumentPath == p.DocumentPath)).ToArray());
        form.ShowDialog(this);
    }

    private void ShowHoleInspectionPreview()
    {
        using var form = new HoleConcentricityForm(previewMode: true);
        InspectionHole[] sampleHoles =
        [
            Sample(1, "Tấm đế:1", 0, 0),
            Sample(2, "Tấm đỡ:1", 0.02, 4),
            Sample(3, "Tấm đế:1", 45, 0),
            Sample(4, "Tấm đỡ:1", 45.6, 4, 10.5),
            Sample(5, "Tấm đế:1", 90, 0),
            Sample(6, "Tấm đỡ:1", 90.01, 4),
            Sample(7, "Tấm ép:1", 90.03, 8),
            Sample(8, "Tấm đế:1", 135, 0)
        ];
        form.SetSelectionCount(3);
        form.SetDesignViewAvailable(true);
        form.InspectionRequested += (_, options) => ShowSampleResult(options);
        form.DesignViewRequested += () => form.SetStatus("Xem trước Design View kiểm tra lỗ.");
        form.ShowColorsRequested += () => form.SetStatus("Trong Inventor, màu hiện trên lỗ tương ứng.");
        form.ClearColorsRequested += () => form.SetStatus("Đã xóa màu kiểm tra trong bản xem trước.");
        form.FocusRequested += row => form.SetStatus($"Vị trí mẫu trên {row.First.PlateName}.");
        ShowSampleResult(new HoleInspectionOptions());
        form.ShowDialog(this);

        void ShowSampleResult(HoleInspectionOptions options) =>
            form.ShowResult(HoleMatcher.Inspect(sampleHoles, options),
                ["Dữ liệu minh họa. Bản xem trước không kết nối Inventor."], options);

        static InspectionHole Sample(int id, string plate, double x, double z, double diameter = 8.5) =>
            new(id, plate, plate, new HolePoint(x, 0, z), new HolePoint(0, 0, 1), diameter);
    }

    private void ShowProgressPreview()
    {
        using var form = new OperationProgressForm("Xem trước tiến trình");
        using var timer = new System.Windows.Forms.Timer { Interval = 750 };
        using var cancellationRegistration = form.CancellationToken.Register(() =>
        {
            timer.Stop();
            form.MarkCanceled();
        });
        var sampleItems = new[] { "Khung trái.ipt", "Nắp trên.ipt", "Tai gá.ipt", "Thanh giằng.ipt" };
        var completed = 0;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (form.CancellationToken.IsCancellationRequested)
            {
                form.MarkCanceled();
                return;
            }
            completed++;
            form.Report(new OperationProgress(completed, sampleItems.Length, sampleItems[completed - 1], "Đang xử lý mẫu"));
            if (completed == sampleItems.Length) form.MarkCompleted();
            else timer.Start();
        };
        form.Shown += (_, _) => timer.Start();
        form.ShowDialog(this);
        timer.Stop();
    }

    private static ExportSettings CreateSettings()
    {
        var settings = new ExportSettings
        {
            OutputRoot = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            InfoTextPosition = DxfInfoPosition.Below,
            BendMode = "Chỉ đánh dấu 2 đầu",
            TextAlignment = "Căn giữa",
            TextHeight = 10,
            TextYOffset = -250,
            ConvFilter = "BRACKET",
            ConvMode = 2,
            ConvSkipExisting = true,
            ConvTolerance = 0.01,
            ConvLogFolder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };
        settings.LayerSettings["IV_OUTER_PROFILE"] = "True";
        settings.LayerSettings["IV_INTERIOR_PROFILES"] = "True";
        settings.LayerSettings["IV_BEND_UP"] = "True";
        settings.LayerSettings["IV_BEND_DOWN"] = "True";
        return settings;
    }

    private static ExportPreflightResult CreatePreflightResult() =>
        new(
            new[]
            {
                new ExportPreflightItem("Khung trái:1", true, true, false, null),
                new ExportPreflightItem("Nắp trên:1", true, false, false, null),
                new ExportPreflightItem("Tai gá:1", true, true, true, null),
                new ExportPreflightItem("Chi tiết nhập:1", false, null, false, "Không thể kiểm tra document mẫu.")
            },
            new[]
            {
                "Sheet Metal occurrence 'Nắp trên:1' thiếu Flat Pattern.",
                "Tên đầu ra dự kiến bị trùng."
            },
            Array.Empty<string>());
}
