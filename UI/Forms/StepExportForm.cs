using Inventor;
using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using InventorDxfExporter.Settings;
using System.Drawing;
using System.Windows.Forms;
using InventorApplication = Inventor.Application;
using Color = System.Drawing.Color;
using Point = System.Drawing.Point;
using TextBox = System.Windows.Forms.TextBox;
using Application = System.Windows.Forms.Application;
using File = System.IO.File;
using Path = System.IO.Path;
using Environment = System.Environment;

namespace InventorDxfExporter.UI.Forms;

public sealed class StepExportForm : Form
{
    private readonly InventorApplication? _application;
    private readonly Document? _document;
    private readonly StepExportService? _service;
    private readonly StepExportSettingsStore _settingsStore = new();
    private readonly StepExportSettings _settings;
    private readonly List<StepPartItem> _items;
    private readonly DataGridView _grid = new();
    private readonly System.Windows.Forms.ProgressBar _progress = new();
    private readonly Label _status = new();
    private readonly Button _selectAll = UiStyles.CreateButton("Chọn/Bỏ chọn tất cả");
    private readonly Button _settingsButton = UiStyles.CreateButton("Cài đặt");
    private readonly Button _export = UiStyles.CreateButton("Xuất STEP", primary: true);
    private readonly Button _close = UiStyles.CreateButton("Đóng");
    private bool _exporting;
    private bool _cancelled;
    private readonly bool _previewMode;

    public StepExportForm(InventorApplication application, Document document)
        : this(application, document, null)
    {
    }

    private StepExportForm(InventorApplication? application, Document? document,
        StepCollectResult? previewCollection)
    {
        _previewMode = previewCollection is not null;
        _application = application;
        _document = document;
        _service = application is null ? null : new StepExportService(application);
        _settings = _previewMode ? new StepExportSettings() : _settingsStore.Load();
        var collection = previewCollection ?? _service!.Collect(document!);
        _items = collection.Items;

        UiStyles.Initialize(this);
        Text = "Danh sách chi tiết xuất STEP";
        StartPosition = FormStartPosition.CenterParent;
        MinimumSize = new Size(760, 460);
        ClientSize = new Size(910, 700);
        FormBorderStyle = FormBorderStyle.Sizable;

        ConfigureGrid();
        for (var index = 0; index < _items.Count; index++)
        {
            var item = _items[index];
            var rowIndex = _grid.Rows.Add(index + 1, true, item.PartNumber,
                item.Material, item.Quantity, item.Status);
            _grid.Rows[rowIndex].Tag = item;
        }

        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewCheckBoxCell)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == 1)
            {
                var item = _grid.Rows[e.RowIndex].Tag as StepPartItem;
                if (item is not null)
                    item.Export = Convert.ToBoolean(_grid.Rows[e.RowIndex].Cells[1].Value);
                UpdateSelection();
            }
        };
        _grid.CellDoubleClick += (_, e) =>
        {
            if (!_previewMode && e.RowIndex >= 0 && e.ColumnIndex == 2)
                Preview(_items[e.RowIndex]);
        };

        BuildLayout(collection);
        UpdateSelection();
    }

    public static StepExportForm CreatePreviewForm()
    {
        var collection = new StepCollectResult();
        collection.Items.AddRange(new[]
        {
            new StepPartItem { Document = null!, DocumentKey = "preview:bracket", PartNumber = "BRACKET-01", Material = "SS400", Quantity = 2 },
            new StepPartItem { Document = null!, DocumentKey = "preview:cover", PartNumber = "COVER-02", Material = "SUS304", Quantity = 1 },
            new StepPartItem { Document = null!, DocumentKey = "preview:shaft", PartNumber = "SHAFT-03", Material = "SCM440", Quantity = 4 },
            new StepPartItem { Document = null!, DocumentKey = "preview:frame", PartNumber = "FRAME-04", Material = "A5052", Quantity = 1 }
        });
        collection.SkippedLibrary = 2;
        collection.SkippedOther = 1;
        return new StepExportForm(null, null, collection);
    }

    private void ConfigureGrid()
    {
        UiStyles.StyleGrid(_grid);
        _grid.Dock = DockStyle.Fill;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.MultiSelect = false;
        _grid.ReadOnly = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Index",
            HeaderText = "STT",
            FillWeight = 42,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Include",
            HeaderText = "Xuất",
            FillWeight = 48,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "PartNumber",
            HeaderText = "Part Number (nhấn đúp để xem)",
            FillWeight = 190,
            ReadOnly = true
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Material",
            HeaderText = "Vật liệu",
            FillWeight = 120,
            ReadOnly = true
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Quantity",
            HeaderText = "Số lượng",
            FillWeight = 72,
            ReadOnly = true
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Status",
            HeaderText = "Trạng thái",
            FillWeight = 130,
            ReadOnly = true
        });
    }

    private void BuildLayout(StepCollectResult collection)
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = Padding.Empty
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));

        root.Controls.Add(UiStyles.CreateHeader("Xuất STEP từng chi tiết",
            BuildInfo(collection)), 0, 0);

        var selectionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(12, 4, 16, 4),
            BackColor = UiStyles.Canvas,
            Margin = Padding.Empty
        };
        _selectAll.MinimumSize = new Size(170, 36);
        _selectAll.Margin = Padding.Empty;
        selectionBar.Controls.Add(_selectAll);
        root.Controls.Add(selectionBar, 0, 1);

        var gridHost = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 12, 12, 4),
            BackColor = UiStyles.Canvas
        };
        gridHost.Controls.Add(_grid);
        root.Controls.Add(gridHost, 0, 2);

        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = UiStyles.Surface
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 430));
        footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

        _progress.Dock = DockStyle.Fill;
        _progress.Visible = false;
        footer.Controls.Add(_progress, 0, 0);
        footer.Controls.Add(_status, 1, 0);
        _status.Dock = DockStyle.Fill;
        _status.AutoSize = false;
        _status.ForeColor = UiStyles.MutedText;

        _close.MinimumSize = new Size(100, 36);
        _export.MinimumSize = new Size(112, 36);
        _settingsButton.MinimumSize = new Size(104, 36);
        var buttons = UiStyles.CreateFooter(_export, _close, _settingsButton);
        buttons.Padding = new Padding(12, 5, 16, 11);
        footer.Controls.Add(buttons, 0, 1);
        footer.SetColumnSpan(buttons, 2);

        root.Controls.Add(footer, 0, 3);
        Controls.Add(root);

        _selectAll.Click += (_, _) => ToggleAll();
        _settingsButton.Click += (_, _) => ShowSettings();
        _export.Click += (_, _) => OnExport();
        _close.Click += (_, _) => Close();
        AcceptButton = _export;
        CancelButton = _close;
    }

    private static string BuildInfo(StepCollectResult collection)
    {
        var skipped = new List<string>();
        if (collection.SkippedLibrary > 0)
            skipped.Add($"{collection.SkippedLibrary} chi tiết thư viện");
        if (collection.SkippedOther > 0)
            skipped.Add($"{collection.SkippedOther} iPart/iAssembly");
        var info = skipped.Count == 0
            ? "Chọn các chi tiết cần xuất STEP AP214."
            : $"Đã bỏ qua: {string.Join(", ", skipped)}.";
        if (collection.Warnings.Count > 0)
            info += $" Có {collection.Warnings.Count} cảnh báo khi quét.";
        return info;
    }

    private void ToggleAll()
    {
        var allSelected = _items.All(item => item.Export);
        foreach (var item in _items)
            item.Export = !allSelected;
        foreach (DataGridViewRow row in _grid.Rows)
            row.Cells[1].Value = (row.Tag as StepPartItem)?.Export ?? false;
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        var selected = _items.Count(item => item.Export);
        _status.Text = $"Đã chọn: {selected} / {_items.Count}";
    }

    private void ShowSettings()
    {
        using var form = new StepExportSettingsForm(_settings);
        if (form.ShowDialog(this) == DialogResult.OK)
        {
            if (!_previewMode)
                _settingsStore.Save(_settings);
        }
    }

    private void Preview(StepPartItem item)
    {
        if (_exporting)
            return;
        try
        {
            Cursor = Cursors.WaitCursor;
            var previewPath = _service!.GetPreview(item);
            using var preview = new StepPreviewForm(item.PartNumber, previewPath);
            preview.ShowDialog(this);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không tạo được ảnh xem trước:\n" + ex.Message,
                "Xuất STEP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private void OnExport()
    {
        if (_previewMode)
        {
            var selectedForPreview = _items.Where(item => item.Export).ToList();
            if (selectedForPreview.Count == 0)
            {
                MessageBox.Show(this, "Chưa chọn chi tiết nào để xuất.", Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            for (var index = 0; index < selectedForPreview.Count; index++)
            {
                var item = selectedForPreview[index];
                item.Status = "Xem trước";
                ReportProgress(index + 1, selectedForPreview.Count, item);
            }
            MessageBox.Show(this, "Đây là chế độ xem trước. Không có tệp STEP nào được tạo.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_exporting)
        {
            _cancelled = true;
            _export.Enabled = false;
            _status.Text = "Đang dừng sau chi tiết hiện tại...";
            return;
        }

        var selected = _items.Where(item => item.Export).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Chưa chọn chi tiết nào để xuất.", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var folder = ResolveFolder();
        if (string.IsNullOrWhiteSpace(folder))
            return;

        _cancelled = false;
        _exporting = true;
        _grid.Enabled = false;
        _selectAll.Enabled = false;
        _settingsButton.Enabled = false;
        _close.Enabled = false;
        _export.Text = "Dừng";
        _export.Enabled = true;
        _progress.Visible = true;

        StepExportResult? result = null;
        string? error = null;
        try
        {
            result = _service!.Export(selected, folder, _settings.DuplicateMode,
                AskDuplicate, ReportProgress, () => _cancelled);
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }
        finally
        {
            _exporting = false;
            _grid.Enabled = true;
            _selectAll.Enabled = true;
            _settingsButton.Enabled = true;
            _close.Enabled = true;
            _export.Text = "Xuất STEP";
            _progress.Visible = false;
        }

        if (!string.IsNullOrWhiteSpace(error))
        {
            MessageBox.Show(this, "Lỗi khi xuất STEP:\n" + error, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _settings.LastFolder = folder;
        _settingsStore.Save(_settings);

        var status = result!.Cancelled ? "Đã dừng" : "Hoàn tất";
        var summary = $"{status}   ·   Đã xuất: {result.Success}   ·   Bỏ qua: {result.Skipped}   ·   Lỗi: {result.Failed}";
        var details = "Thư mục: " + folder;
        if (result.Errors.Count > 0)
            details += "\r\n\r\nChi tiết lỗi:\r\n" + string.Join("\r\n", result.Errors);
        UiStyles.ShowOperationResult(this, "Kết quả xuất STEP", summary, details, folder);
    }

    private void ReportProgress(int completed, int total, StepPartItem item)
    {
        _progress.Maximum = Math.Max(1, total);
        _progress.Value = Math.Min(completed, _progress.Maximum);
        _status.Text = $"Đang xuất {Math.Min(completed + 1, total)} / {total}: {item.PartNumber}";
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (ReferenceEquals(row.Tag, item))
            {
                row.Cells[5].Value = item.Status;
                row.Cells[5].Style.BackColor = item.Status switch
                {
                    "Đã xuất" => Color.LightGreen,
                    "Lỗi" => Color.FromArgb(255, 150, 150),
                    "Bỏ qua (đã tồn tại)" => Color.FromArgb(255, 255, 190),
                    _ => Color.White
                };
                break;
            }
        }
        if (!_previewMode)
            Application.DoEvents();
    }

    private StepDuplicateAnswer AskDuplicate(string path)
    {
        using var form = new StepDuplicateForm(path);
        form.ShowDialog(this);
        return form.Answer;
    }

    private string ResolveFolder()
    {
        try
        {
            switch (_settings.SaveMode)
            {
                case StepSaveMode.FixedFolder:
                    if (string.IsNullOrWhiteSpace(_settings.FixedFolder))
                    {
                        MessageBox.Show(this, "Chưa chọn thư mục cố định. Hãy mở Cài đặt.",
                            Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return string.Empty;
                    }
                    Directory.CreateDirectory(_settings.FixedFolder);
                    return _settings.FixedFolder;

                case StepSaveMode.NextToDocument:
                    if (!File.Exists(_document!.FullFileName))
                    {
                        MessageBox.Show(this, "File đang mở chưa được lưu. Hãy lưu file hoặc đổi cách lưu.",
                            Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return string.Empty;
                    }
                    var nextFolder = Path.Combine(
                        Path.GetDirectoryName(_document!.FullFileName)!, "STEP");
                    Directory.CreateDirectory(nextFolder);
                    return nextFolder;

                default:
                {
                    using var dialog = new FolderBrowserDialog
                    {
                        Description = "Chọn thư mục lưu file STEP",
                        SelectedPath = Directory.Exists(_settings.LastFolder)
                            ? _settings.LastFolder
                            : (File.Exists(_document!.FullFileName)
                                ? Path.GetDirectoryName(_document.FullFileName)!
                                : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))
                    };
                    return dialog.ShowDialog(this) == DialogResult.OK
                        ? dialog.SelectedPath
                        : string.Empty;
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Không truy cập được thư mục lưu:\n" + ex.Message,
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return string.Empty;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_exporting)
            e.Cancel = true;
        base.OnFormClosing(e);
    }
}

public sealed class StepExportSettingsForm : Form
{
    private readonly StepExportSettings _settings;

    public StepExportSettingsForm(StepExportSettings settings)
    {
        _settings = settings;
        UiStyles.Initialize(this);
        Text = "Cài đặt xuất STEP";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(660, 260);

        var saveMode = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Fill,
            AccessibleName = "Vị trí lưu STEP"
        };
        saveMode.Items.AddRange(["Hỏi vị trí lưu", "Thư mục cố định", "Thư mục STEP cạnh file đang mở"]);
        saveMode.SelectedIndex = (int)_settings.SaveMode;

        var folder = new TextBox
        {
            Dock = DockStyle.Fill,
            AccessibleName = "Thư mục cố định",
            Text = _settings.FixedFolder
        };
        var browse = UiStyles.CreateFolderPicker(this, folder, "Duyệt…", "Chọn thư mục lưu STEP");

        var duplicate = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Fill,
            AccessibleName = "Khi tệp STEP đã tồn tại"
        };
        duplicate.Items.AddRange(["Hỏi", "Ghi đè", "Bỏ qua"]);
        duplicate.SelectedIndex = (int)_settings.DuplicateMode;

        var save = UiStyles.CreateButton("Lưu cài đặt", primary: true);
        var close = UiStyles.CreateButton("Hủy");
        close.DialogResult = DialogResult.Cancel;
        var fields = UiStyles.CreateFieldGrid(3);
        fields.ColumnStyles[0].Width = 178;
        fields.Margin = new Padding(8, 4, 8, 0);
        fields.Controls.Add(UiStyles.CreateFieldLabel("Vị trí lưu STEP"), 0, 0);
        fields.Controls.Add(saveMode, 1, 0);
        fields.SetColumnSpan(saveMode, 2);
        fields.Controls.Add(UiStyles.CreateFieldLabel("Thư mục cố định"), 0, 1);
        fields.Controls.Add(folder, 1, 1);
        fields.Controls.Add(browse, 2, 1);
        fields.Controls.Add(UiStyles.CreateFieldLabel("Khi tệp đã tồn tại"), 0, 2);
        fields.Controls.Add(duplicate, 1, 2);
        fields.SetColumnSpan(duplicate, 2);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        root.Controls.Add(UiStyles.CreateHeader(Text, "Đặt vị trí lưu mặc định và cách xử lý tệp trùng tên."), 0, 0);
        root.Controls.Add(fields, 0, 1);
        root.Controls.Add(UiStyles.CreateFooter(save, close), 0, 2);
        Controls.Add(root);

        void UpdateFolderEnabled()
        {
            folder.Enabled = saveMode.SelectedIndex == (int)StepSaveMode.FixedFolder;
            browse.Enabled = folder.Enabled;
        }
        saveMode.SelectedIndexChanged += (_, _) => UpdateFolderEnabled();
        UpdateFolderEnabled();

        save.Click += (_, _) =>
        {
            if (saveMode.SelectedIndex == (int)StepSaveMode.FixedFolder &&
                string.IsNullOrWhiteSpace(folder.Text))
            {
                MessageBox.Show(this, "Hãy chọn thư mục cố định.", Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _settings.SaveMode = (StepSaveMode)saveMode.SelectedIndex;
            _settings.FixedFolder = folder.Text.Trim();
            _settings.DuplicateMode = (StepDuplicateMode)duplicate.SelectedIndex;
            DialogResult = DialogResult.OK;
        };
        AcceptButton = save;
        CancelButton = close;
    }
}

public sealed class StepDuplicateForm : Form
{
    public StepDuplicateAnswer Answer { get; private set; } = StepDuplicateAnswer.Cancel;

    public StepDuplicateForm(string existingPath)
    {
        UiStyles.Initialize(this);
        Text = "File đã tồn tại";
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(530, 270);
        MinimumSize = new Size(440, 275);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(UiStyles.CreateHeader(Text, "Chọn cách xử lý tệp STEP trùng đường dẫn."), 0, 0);
        root.Controls.Add(new TextBox
        {
            Text = existingPath,
            AccessibleName = "Đường dẫn STEP đã tồn tại",
            ReadOnly = true,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            Margin = new Padding(16, 8, 16, 8)
        }, 0, 1);

        Button CreateChoice(string label, StepDuplicateAnswer answer)
        {
            var button = UiStyles.CreateButton(label);
            button.Click += (_, _) =>
            {
                Answer = answer;
                DialogResult = DialogResult.OK;
            };
            return button;
        }

        var cancel = UiStyles.CreateButton("Hủy");
        cancel.DialogResult = DialogResult.Cancel;
        var skip = CreateChoice("Bỏ qua", StepDuplicateAnswer.Skip);
        var footer = UiStyles.CreateFooter(cancel, skip,
            CreateChoice("Bỏ qua tất cả", StepDuplicateAnswer.SkipAll),
            CreateChoice("Ghi đè", StepDuplicateAnswer.Overwrite),
            CreateChoice("Ghi đè tất cả", StepDuplicateAnswer.OverwriteAll));
        footer.AutoSize = true;
        footer.WrapContents = true;
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);
        CancelButton = cancel;
        ActiveControl = skip;
    }
}

public sealed class StepPreviewForm : Form
{
    public StepPreviewForm(string title, string previewPath)
    {
        UiStyles.Initialize(this);
        Text = title;
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 420);

        var picture = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.White
        };
        using var source = Image.FromFile(previewPath);
        var preview = new Bitmap(source);
        picture.Image = preview;
        Disposed += (_, _) => preview.Dispose();
        var close = UiStyles.CreateButton("Đóng");
        close.DialogResult = DialogResult.Cancel;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        root.Controls.Add(picture, 0, 0);
        root.Controls.Add(UiStyles.CreateFooter(close), 0, 1);
        Controls.Add(root);
        CancelButton = close;
    }
}
