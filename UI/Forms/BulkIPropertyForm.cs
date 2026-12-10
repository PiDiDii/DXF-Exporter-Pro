using Inventor;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using InventorApplication = Inventor.Application;
using IOEnvironment = System.Environment;
using IOPath = System.IO.Path;
using DrawingColor = System.Drawing.Color;
using WinFormsTextBox = System.Windows.Forms.TextBox;

namespace InventorDxfExporter.UI.Forms;

public sealed class BulkIPropertyForm : Form
{
    private const string SheetMetalSubtype = "{9C464203-9BAE-11D3-8BAD-0060B0CE6BB4}";
    private readonly InventorApplication _application;
    private readonly AssemblyDocument _assembly;
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        MultiSelect = true,
        EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
    };
    private readonly WinFormsTextBox _filter = new() { Width = 200 };
    private readonly ComboBox _kindFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly WinFormsTextBox _find = new() { Width = 260 };
    private readonly WinFormsTextBox _replace = new() { Width = 260 };
    private readonly ComboBox _scope = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
    private readonly ComboBox _targetProperty = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly CheckBox _caseSensitive = new() { Text = "Phân biệt hoa/thường", AutoSize = true };
    private readonly CheckBox _wholeWord = new() { Text = "Khớp toàn từ", AutoSize = true };
    private readonly CheckBox _regex = new() { Text = "Regex", AutoSize = true };
    private readonly CheckBox _save = new() { Text = "Lưu file sau khi áp dụng", AutoSize = true };
    private readonly CheckBox _includeLibrary = new() { Text = "Cho phép sửa/đổi tên file thư viện", AutoSize = true };
    private readonly CheckBox _browserName = new() { Text = "Đổi cả tên Browser theo Mã chi tiết", AutoSize = true };
    private readonly WinFormsTextBox _prefix = new() { Width = 150 };
    private readonly NumericUpDown _digits = new() { Minimum = 1, Maximum = 8, Value = 2, Width = 45 };
    private readonly CheckBox _overwritePartNumber = new() { Text = "Ghi mới hoàn toàn (bỏ qua mã hiện có)", AutoSize = true };
    private readonly WinFormsTextBox _log = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly Label _status = new() { AutoSize = true };

    private readonly IReadOnlyList<PropertyDefinition> _properties =
    [
        new("PartNumber", "Design Tracking Properties", "Part Number", "Mã chi tiết"),
        new("Description", "Design Tracking Properties", "Description", "Mô tả"),
        new("StockNumber", "Design Tracking Properties", "Stock Number", "Mã kho"),
        new("Vendor", "Design Tracking Properties", "Vendor", "Nhà cung cấp"),
        new("RevisionNumber", "Design Tracking Properties", "Revision Number", "Lần sửa đổi"),
        new("Material", "Design Tracking Properties", "Material", "Vật liệu"),
        new("Designer", "Design Tracking Properties", "Designer", "Người thiết kế"),
        new("Project", "Design Tracking Properties", "Project", "Dự án"),
        new("CostCenter", "Design Tracking Properties", "Cost Center", "Trung tâm chi phí"),
        new("Title", "Inventor Summary Information", "Title", "Tiêu đề"),
        new("Subject", "Inventor Summary Information", "Subject", "Chủ đề"),
        new("Author", "Inventor Summary Information", "Author", "Tác giả"),
        new("Comments", "Inventor Summary Information", "Comments", "Ghi chú"),
        new("Keywords", "Inventor Summary Information", "Keywords", "Từ khóa"),
        new("Manager", "Document Summary Information", "Manager", "Quản lý"),
        new("Company", "Document Summary Information", "Company", "Công ty"),
        new("Thickness", "", "Thickness", "Độ dày (mm)", true)
    ];

    private sealed record DocumentRow(Document Document, string FullName, string Kind, int Quantity, int Level, bool IsLibrary);
    private sealed record PropertyDefinition(string Key, string PropertySetName, string PropertyName, string Header, bool ReadOnly = false);

    public BulkIPropertyForm(InventorApplication application)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _assembly = application.ActiveDocument as AssemblyDocument
            ?? throw new InvalidOperationException("Hãy mở cụm lắp ráp (.iam).");
        UiStyles.Initialize(this);
        Text = "Sửa hàng loạt iProperty / Mã chi tiết (Tìm và thay thế)";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1180, 700);
        ClientSize = new Size(1320, 800);
        BuildGrid();
        BuildUi();
        Reload();
    }

    private void BuildGrid()
    {
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Checked", HeaderText = "Chọn", Width = 48 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "File", HeaderText = "Tên file", Width = 190, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Kind", HeaderText = "Loại", Width = 125, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Level", HeaderText = "Bậc", Width = 52, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Quantity", HeaderText = "Số lượng", Width = 70, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Skip", HeaderText = "Bỏ qua", Width = 62 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Trạng thái đổi tên", Width = 140, ReadOnly = true });
        foreach (var property in _properties)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = property.Key,
                HeaderText = property.Header,
                Width = property.Key switch
                {
                    "PartNumber" => 150,
                    "Description" => 170,
                    "Material" => 110,
                    _ => 145
                },
                ReadOnly = property.ReadOnly,
                Visible = property.Key is "PartNumber" or "Description" or "Material"
            });
        }
        UiStyles.StyleGrid(_grid);
        foreach (DataGridViewColumn column in _grid.Columns)
            column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        foreach (var columnName in new[] { "Checked", "Level", "Quantity", "Skip" })
        {
            if (_grid.Columns[columnName] is { } column)
                column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        }
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(10)
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 140));

        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            AutoScroll = true,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(2)
        };
        var reload = UiStyles.CreateButton("Tải lại").Also(b => b.Click += (_, _) => Reload());
        var visibleColumns = UiStyles.CreateButton("Cột hiển thị ▾").Also(b => b.Click += (_, _) => ChooseVisibleColumns());
        var selectVisible = UiStyles.CreateButton("Chọn hàng hiện").Also(b => b.Click += (_, _) => SetVisibleChecked(true));
        var clearSelection = UiStyles.CreateButton("Bỏ chọn tất cả").Also(b => b.Click += (_, _) => SetVisibleChecked(false));
        foreach (var button in new[] { reload, visibleColumns, selectVisible, clearSelection })
        {
            button.AutoSize = false;
            button.Size = new Size(144, 34);
        }
        top.Controls.Add(reload);
        top.Controls.Add(visibleColumns);
        top.Controls.Add(UiStyles.CreateFieldLabel("Lọc:").Also(label => label.Width = 42));
        UiStyles.ConfigureFixedControl(_filter, 28);
        _filter.Width = 144;
        top.Controls.Add(_filter);
        _filter.TextChanged += (_, _) => ApplyFilters();
        top.Controls.Add(UiStyles.CreateFieldLabel("Loại:").Also(label => label.Width = 42));
        _kindFilter.Items.AddRange(["Tất cả", "Cụm lắp ráp", "Chi tiết", "Tấm kim loại", "Thư viện"]);
        UiStyles.ConfigureFixedControl(_kindFilter, 28);
        _kindFilter.Width = 144;
        _kindFilter.SelectedIndex = 0;
        _kindFilter.SelectedIndexChanged += (_, _) => ApplyFilters();
        top.Controls.Add(_kindFilter);
        top.Controls.Add(selectVisible);
        top.Controls.Add(clearSelection);
        root.Controls.Add(top, 0, 0);

        var rename = new GroupBox
        {
            Text = "Đổi mã chi tiết theo cấp lắp ráp",
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 4, 8, 2),
            Margin = new Padding(0, 0, 0, 2)
        };
        var renameGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 6,
            RowCount = 1,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 144));
        renameGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var previewPartNumbers = UiStyles.CreateButton("Xem trước");
        UiStyles.ConfigureActionButton(previewPartNumbers, 144, 28, 18);
        previewPartNumbers.Click += (_, _) => PreviewHierarchicalPartNumbers();
        UiStyles.ConfigureFixedControl(_prefix, 28);
        _prefix.Width = 150;
        _prefix.Margin = new Padding(0, 2, 12, 2);
        UiStyles.ConfigureFixedControl(_digits, 28);
        _digits.Width = 68;
        _digits.Margin = new Padding(0, 2, 0, 2);
        UiStyles.ConfigureCheckOption(_overwritePartNumber, 18);

        renameGrid.Controls.Add(UiStyles.CreateFieldLabel("Tiền tố:"), 0, 0);
        renameGrid.Controls.Add(_prefix, 1, 0);
        renameGrid.Controls.Add(_overwritePartNumber, 2, 0);
        renameGrid.Controls.Add(UiStyles.CreateFieldLabel("Số chữ số hậu tố:"), 3, 0);
        renameGrid.Controls.Add(_digits, 4, 0);
        renameGrid.Controls.Add(previewPartNumbers, 5, 0);
        rename.Controls.Add(renameGrid);
        root.Controls.Add(rename, 0, 1);

        var findReplace = new GroupBox
        {
            Text = "Tìm && thay thế",
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 4, 8, 2),
            Margin = new Padding(0, 0, 0, 2)
        };
        var findGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 7,
            RowCount = 2,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 156));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126));
        findGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        findGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        findGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        UiStyles.ConfigureFieldControl(_find, 6);
        UiStyles.ConfigureFieldControl(_replace, 6);
        UiStyles.ConfigureCheckOption(_caseSensitive, 6);
        UiStyles.ConfigureCheckOption(_wholeWord, 6);
        UiStyles.ConfigureCheckOption(_regex, 6);
        UiStyles.ConfigureFieldControl(_targetProperty, 6);
        UiStyles.ConfigureFieldControl(_scope, 6);

        var replacePreview = UiStyles.CreateButton("Thay thế (xem trước)");
        UiStyles.ConfigureActionButton(replacePreview, 156, 28, 6);
        replacePreview.Click += (_, _) => ReplacePreview();
        var tickMatches = UiStyles.CreateButton("Chọn hàng khớp nội dung");
        UiStyles.ConfigureActionButton(tickMatches, 126, 28, 6);
        tickMatches.Click += (_, _) => TickMatches();

        findGrid.Controls.Add(UiStyles.CreateFieldLabel("Tìm:"), 0, 0);
        findGrid.Controls.Add(_find, 1, 0);
        findGrid.Controls.Add(UiStyles.CreateFieldLabel("Thay bằng:"), 2, 0);
        findGrid.Controls.Add(_replace, 3, 0);
        findGrid.Controls.Add(_caseSensitive, 4, 0);
        findGrid.Controls.Add(_wholeWord, 5, 0);
        findGrid.Controls.Add(_regex, 6, 0);
        findGrid.Controls.Add(UiStyles.CreateFieldLabel("Cột:"), 0, 1);
        findGrid.Controls.Add(_targetProperty, 1, 1);
        findGrid.Controls.Add(UiStyles.CreateFieldLabel("Phạm vi:"), 2, 1);
        findGrid.Controls.Add(_scope, 3, 1);
        findGrid.Controls.Add(replacePreview, 4, 1);
        findGrid.Controls.Add(tickMatches, 5, 1);
        findGrid.SetColumnSpan(tickMatches, 2);
        findReplace.Controls.Add(findGrid);
        root.Controls.Add(findReplace, 0, 2);

        root.Controls.Add(_grid, 0, 3);

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(6, 3, 6, 2),
            Margin = Padding.Empty
        };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 370));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _log.Margin = new Padding(0, 0, 10, 0);
        bottom.Controls.Add(_log, 0, 0);

        var buttons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        buttons.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        buttons.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        buttons.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        buttons.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var apply = UiStyles.CreateButton("ÁP DỤNG VÀO FILE", primary: true);
        apply.Dock = DockStyle.Fill;
        apply.Margin = new Padding(0, 0, 0, 3);
        apply.Click += (_, _) => ApplyChanges();
        foreach (var option in new[] { _save, _includeLibrary, _browserName })
        {
            option.Dock = DockStyle.Fill;
            option.AutoSize = false;
            option.TextAlign = ContentAlignment.MiddleLeft;
            option.Margin = new Padding(0, 0, 0, 1);
        }
        _status.Dock = DockStyle.Fill;
        _status.AutoSize = false;
        _status.AutoEllipsis = true;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.Margin = Padding.Empty;
        buttons.Controls.Add(apply, 0, 0);
        buttons.Controls.Add(_save, 0, 1);
        buttons.Controls.Add(_includeLibrary, 0, 2);
        buttons.Controls.Add(_browserName, 0, 3);
        buttons.Controls.Add(_status, 0, 4);
        bottom.Controls.Add(buttons, 1, 0);
        root.Controls.Add(bottom, 0, 4);

        foreach (var property in _properties)
            _targetProperty.Items.Add(property.Header);
        _targetProperty.SelectedIndex = 0;
        _scope.Items.AddRange(["Các hàng đã tick", "Các hàng đang hiển thị (đã lọc)", "Tất cả các hàng"]);
        _scope.SelectedIndex = 1;
        Controls.Add(root);
        CancelButton = null;
    }

    private void Reload()
    {
        _grid.Rows.Clear();
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var documents = new Dictionary<string, Document>(StringComparer.OrdinalIgnoreCase);
        var levels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        AddDocument((Document)_assembly, counts, documents, levels, order, 0);
        Walk(_assembly.ComponentDefinition, counts, documents, levels, order, 1);
        foreach (var fullName in order)
        {
            var document = documents[fullName];
            var kind = GetKind(document);
            var isLibrary = IsLibrary(fullName);
            var rowIndex = _grid.Rows.Add();
            var row = _grid.Rows[rowIndex];
            row.Tag = new DocumentRow(document, fullName, kind, counts[fullName], levels[fullName], isLibrary);
            row.Cells["Checked"].Value = false;
            row.Cells["File"].Value = IOPath.GetFileName(fullName);
            row.Cells["Kind"].Value = isLibrary ? kind + " (Thư viện)" : kind;
            row.Cells["Level"].Value = levels[fullName];
            row.Cells["Quantity"].Value = counts[fullName];
            foreach (var property in _properties)
                row.Cells[property.Key].Value = ReadProperty(document, property);
        }
        _status.Text = "Đã tải " + _grid.Rows.Count + " file.";
        Log("Đã tải " + _grid.Rows.Count + " file từ " + IOPath.GetFileName(_assembly.FullFileName));
    }

    private static void AddDocument(Document document, Dictionary<string, int> counts, Dictionary<string, Document> documents,
        Dictionary<string, int> levels, List<string> order, int level)
    {
        var fullName = document.FullDocumentName;
        counts[fullName] = 1;
        documents[fullName] = document;
        levels[fullName] = level;
        order.Add(fullName);
    }

    private void Walk(AssemblyComponentDefinition definition, Dictionary<string, int> counts,
        Dictionary<string, Document> documents, Dictionary<string, int> levels, List<string> order, int level)
    {
        foreach (ComponentOccurrence occurrence in definition.Occurrences)
        {
            if (occurrence.Suppressed) continue;
            try
            {
                if (occurrence.Definition.Document is not Document document) continue;
                var fullName = document.FullDocumentName;
                if (counts.TryGetValue(fullName, out var count)) counts[fullName] = count + 1;
                else
                {
                    counts[fullName] = 1;
                    documents[fullName] = document;
                    levels[fullName] = level;
                    order.Add(fullName);
                }
                if (document is AssemblyDocument assembly)
                    Walk(assembly.ComponentDefinition, counts, documents, levels, order, level + 1);
            }
            catch (COMException) { }
        }
    }

    private static string GetKind(Document document) =>
        document.DocumentType switch
        {
            DocumentTypeEnum.kAssemblyDocumentObject => "Cụm lắp ráp",
            DocumentTypeEnum.kPartDocumentObject when document.SubType == SheetMetalSubtype => "Tấm kim loại",
            DocumentTypeEnum.kPartDocumentObject => "Chi tiết",
            _ => "Tài liệu khác"
        };

    private static bool IsLibrary(string fullName) =>
        fullName.Contains("Content Center Files", StringComparison.OrdinalIgnoreCase)
        || fullName.Contains("Library", StringComparison.OrdinalIgnoreCase);

    private static string ReadProperty(Document document, PropertyDefinition property)
    {
        if (property.ReadOnly)
        {
            try
            {
                if (property.Key == "Thickness" && document is PartDocument part
                    && part.ComponentDefinition is SheetMetalComponentDefinition sheet)
                    return Math.Round(Convert.ToDouble(sheet.Thickness.Value, CultureInfo.InvariantCulture) * 10.0, 3)
                        .ToString("0.###", CultureInfo.InvariantCulture);
            }
            catch { }
            return string.Empty;
        }
        try
        {
            var setName = property.PropertySetName == "Document Summary Information"
                ? "Inventor Document Summary Information" : property.PropertySetName;
            return document.PropertySets[setName][property.PropertyName].Value?.ToString() ?? string.Empty;
        }
        catch { return string.Empty; }
    }

    private static void SetProperty(Document document, PropertyDefinition property, string value)
    {
        var setName = property.PropertySetName == "Document Summary Information"
            ? "Inventor Document Summary Information" : property.PropertySetName;
        var set = document.PropertySets[setName];
        Property? existing = null;
        try { existing = set[property.PropertyName]; } catch { }
        if (existing is null)
        {
            if (property.PropertySetName == "Inventor User Defined Properties")
                set.Add(value, property.PropertyName);
            else
                throw new InvalidOperationException("Không tìm thấy iProperty '" + property.PropertyName + "'");
        }
        else existing.Value = value;
    }

    private void ApplyChanges()
    {
        _grid.EndEdit();
        if (MessageBox.Show(this, "Ghi các thay đổi iProperty vào các file?", "Áp dụng",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var changed = 0;
        var failed = 0;
        var skipped = 0;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not DocumentRow documentRow || Convert.ToBoolean(row.Cells["Checked"].Value ?? false) == false)
                continue;
            foreach (var property in _properties)
            {
                if (property.ReadOnly) continue;
                var cell = row.Cells[property.Key];
                var original = ReadProperty(documentRow.Document, property);
                var newValue = Convert.ToString(cell.Value, CultureInfo.InvariantCulture) ?? string.Empty;
                if (string.Equals(original, newValue, StringComparison.Ordinal)) continue;
                if (documentRow.IsLibrary && !_includeLibrary.Checked)
                {
                    skipped++;
                    continue;
                }
                try
                {
                    SetProperty(documentRow.Document, property, newValue);
                    changed++;
                    Log("THÀNH CÔNG  " + IOPath.GetFileName(documentRow.FullName) + " [" + property.Header + "]");
                    cell.Tag = newValue;
                }
                catch (Exception ex)
                {
                    failed++;
                    Log("LỖI  " + IOPath.GetFileName(documentRow.FullName) + " [" + property.Header + "]: " + ex.Message);
                }
            }
            if (_save.Checked)
            {
                try { documentRow.Document.Save(); } catch (Exception ex) { failed++; Log("LỖI lưu: " + ex.Message); }
            }
        }
        if (_browserName.Checked) RenameBrowserNames();
        try { _assembly.Update(); } catch { }
        _status.Text = "HOÀN TẤT: " + changed + " đã ghi, " + failed + " lỗi, " + skipped + " bỏ qua.";
    }

    private void RenameBrowserNames()
    {
        var partNumbers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not DocumentRow documentRow) continue;
            var partNumber = Convert.ToString(row.Cells["PartNumber"].Value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty;
            if (!string.IsNullOrEmpty(partNumber))
                partNumbers[documentRow.FullName] = partNumber;
        }
        var counters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not DocumentRow documentRow || documentRow.Document is not AssemblyDocument nestedAssembly) continue;
            foreach (ComponentOccurrence occurrence in nestedAssembly.ComponentDefinition.Occurrences)
            {
                try
                {
                    if (occurrence.Definition.Document is not Document child) continue;
                    if (!partNumbers.TryGetValue(child.FullDocumentName, out var partNumber)) continue;
                    var key = IOPath.GetFileName(documentRow.FullName) + "|" + partNumber;
                    counters[key] = counters.TryGetValue(key, out var count) ? count + 1 : 1;
                    occurrence.Name = partNumber + ":" + counters[key];
                }
                catch (Exception ex) { Log("LỖI đổi tên Browser: " + ex.Message); }
            }
        }
    }

    private void ReplacePreview()
    {
        if (string.IsNullOrWhiteSpace(_find.Text))
        {
            MessageBox.Show(this, "Hay nhap chuoi can tim.", "Tim va thay the",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var property = _properties.First(item => item.Header == Convert.ToString(_targetProperty.SelectedItem));
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (!ScopeContains(row)) continue;
            var cell = row.Cells[property.Key];
            var value = Convert.ToString(cell.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            var replaced = ReplaceText(value);
            if (!string.Equals(value, replaced, StringComparison.Ordinal))
            {
                cell.Value = replaced;
                cell.Style.BackColor = DrawingColor.FromArgb(255, 246, 204);
            }
        }
    }

    private string ReplaceText(string value)
    {
        if (_regex.Checked)
        {
            var options = _caseSensitive.Checked ? RegexOptions.None : RegexOptions.IgnoreCase;
            return Regex.Replace(value, _find.Text, _replace.Text, options);
        }
        var comparison = _caseSensitive.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var index = value.IndexOf(_find.Text, comparison);
        if (index < 0) return value;
        if (_wholeWord.Checked)
        {
            var pattern = @"(^|\W)" + Regex.Escape(_find.Text) + @"($|\W)";
            var options = _caseSensitive.Checked ? RegexOptions.None : RegexOptions.IgnoreCase;
            return Regex.Replace(value, pattern, m => m.Value.Replace(_find.Text, _replace.Text), options);
        }
        return value[..index] + _replace.Text + value[(index + _find.Text.Length)..];
    }

    private void PreviewHierarchicalPartNumbers()
    {
        var prefix = _prefix.Text.Trim();
        var digits = (int)_digits.Value;
        var sequence = 0;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not DocumentRow || !row.Visible) continue;
            if (_overwritePartNumber.Checked || string.IsNullOrWhiteSpace(Convert.ToString(row.Cells["PartNumber"].Value)))
            {
                var letter = Convert.ToInt32(row.Cells["Level"].Value) switch
                {
                    0 => "A",
                    1 => "P",
                    _ => "T"
                };
                sequence++;
                row.Cells["PartNumber"].Value = prefix + letter + sequence.ToString("D" + digits, CultureInfo.InvariantCulture);
                row.Cells["PartNumber"].Style.BackColor = DrawingColor.FromArgb(255, 246, 204);
            }
        }
        _status.Text = "Đã xem trước việc đổi mã chi tiết theo cấp lắp ráp.";
    }

    private bool ScopeContains(DataGridViewRow row)
    {
        return _scope.SelectedIndex switch
        {
            0 => Convert.ToBoolean(row.Cells["Checked"].Value ?? false),
            1 => row.Visible,
            _ => true
        };
    }

    private void TickMatches()
    {
        if (string.IsNullOrWhiteSpace(_find.Text)) return;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (!row.Visible) continue;
            foreach (DataGridViewCell cell in row.Cells)
            {
                var text = Convert.ToString(cell.Value, CultureInfo.InvariantCulture) ?? string.Empty;
                if (text.IndexOf(_find.Text, _caseSensitive.Checked ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    row.Cells["Checked"].Value = true;
                    break;
                }
            }
        }
    }

    private void SetVisibleChecked(bool value)
    {
        foreach (DataGridViewRow row in _grid.Rows)
            if (row.Visible) row.Cells["Checked"].Value = value;
    }

    private void ApplyFilters()
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            var file = Convert.ToString(row.Cells["File"].Value, CultureInfo.InvariantCulture) ?? string.Empty;
            var kind = Convert.ToString(row.Cells["Kind"].Value, CultureInfo.InvariantCulture) ?? string.Empty;
            var typeMatches = _kindFilter.SelectedIndex switch
            {
                1 => kind.StartsWith("Cụm lắp ráp", StringComparison.OrdinalIgnoreCase),
                2 => kind.StartsWith("Chi tiết", StringComparison.OrdinalIgnoreCase),
                3 => kind.StartsWith("Tấm kim loại", StringComparison.OrdinalIgnoreCase),
                4 => kind.Contains("Thư viện", StringComparison.OrdinalIgnoreCase),
                _ => true
            };
            var textMatches = string.IsNullOrWhiteSpace(_filter.Text)
                || file.Contains(_filter.Text, StringComparison.OrdinalIgnoreCase)
                || kind.Contains(_filter.Text, StringComparison.OrdinalIgnoreCase);
            row.Visible = typeMatches && textMatches;
        }
    }

    private void ChooseVisibleColumns()
    {
        using var dialog = new Form
        {
            Text = "Cột hiển thị",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            Size = new Size(360, 420)
        };
        var panel = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true };
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            if (column.Index >= 7)
                panel.Items.Add(column.HeaderText, column.Visible);
        }
        var ok = UiStyles.CreateButton("Đóng", primary: true);
        ok.DialogResult = DialogResult.OK;
        var footer = UiStyles.CreateFooter(ok);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        root.Controls.Add(panel, 0, 0); root.Controls.Add(footer, 0, 1);
        dialog.Controls.Add(root);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            for (var i = 0; i < panel.Items.Count; i++)
            {
                var header = Convert.ToString(panel.Items[i]);
                var column = _grid.Columns.Cast<DataGridViewColumn>().FirstOrDefault(c => c.HeaderText == header);
                if (column is not null) column.Visible = panel.GetItemChecked(i);
            }
        }
    }

    private void Log(string message)
    {
        _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + IOEnvironment.NewLine);
    }
}
