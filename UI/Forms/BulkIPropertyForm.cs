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
    private readonly CheckBox _caseSensitive = new() { Text = "Phan biet hoa/thuong", AutoSize = true };
    private readonly CheckBox _wholeWord = new() { Text = "Khop nguyen tu", AutoSize = true };
    private readonly CheckBox _regex = new() { Text = "Regex", AutoSize = true };
    private readonly CheckBox _save = new() { Text = "Luu file sau khi ap dung", AutoSize = true };
    private readonly CheckBox _includeLibrary = new() { Text = "Cho phep sua / doi ten file thu vien", AutoSize = true };
    private readonly CheckBox _browserName = new() { Text = "Doi ca ten Browser theo Part Number", AutoSize = true };
    private readonly WinFormsTextBox _prefix = new() { Width = 150 };
    private readonly NumericUpDown _digits = new() { Minimum = 1, Maximum = 8, Value = 2, Width = 45 };
    private readonly CheckBox _overwritePartNumber = new() { Text = "Ghi moi hoan toan (bo qua ma hien co)", AutoSize = true };
    private readonly WinFormsTextBox _log = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly Label _status = new() { AutoSize = true };

    private readonly IReadOnlyList<PropertyDefinition> _properties =
    [
        new("PartNumber", "Design Tracking Properties", "Part Number", "Part Number"),
        new("Description", "Design Tracking Properties", "Description", "Description"),
        new("StockNumber", "Design Tracking Properties", "Stock Number", "Stock Number"),
        new("Vendor", "Design Tracking Properties", "Vendor", "Vendor"),
        new("RevisionNumber", "Design Tracking Properties", "Revision Number", "Revision Number"),
        new("Material", "Design Tracking Properties", "Material", "Material"),
        new("Designer", "Design Tracking Properties", "Designer", "Designer"),
        new("Project", "Design Tracking Properties", "Project", "Project"),
        new("CostCenter", "Design Tracking Properties", "Cost Center", "Cost Center"),
        new("Title", "Inventor Summary Information", "Title", "Title"),
        new("Subject", "Inventor Summary Information", "Subject", "Subject"),
        new("Author", "Inventor Summary Information", "Author", "Author"),
        new("Comments", "Inventor Summary Information", "Comments", "Comments"),
        new("Keywords", "Inventor Summary Information", "Keywords", "Keywords"),
        new("Manager", "Document Summary Information", "Manager", "Manager"),
        new("Company", "Document Summary Information", "Company", "Company"),
        new("Thickness", "", "Thickness", "Thickness (mm)", true)
    ];

    private sealed record DocumentRow(Document Document, string FullName, string Kind, int Quantity, int Level, bool IsLibrary);
    private sealed record PropertyDefinition(string Key, string PropertySetName, string PropertyName, string Header, bool ReadOnly = false);

    public BulkIPropertyForm(InventorApplication application)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _assembly = application.ActiveDocument as AssemblyDocument
            ?? throw new InvalidOperationException("Hay mo file Assembly (.iam).");
        UiStyles.Initialize(this);
        Text = "Sua hang loat iProperty / Part Number (Find & Replace)";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1120, 740);
        Size = new Size(1360, 860);
        BuildGrid();
        BuildUi();
        Reload();
    }

    private void BuildGrid()
    {
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Checked", HeaderText = "Check", Width = 34 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "File", HeaderText = "Ten file", Width = 260, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Kind", HeaderText = "Loai", Width = 120, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Level", HeaderText = "Bac", Width = 45, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Quantity", HeaderText = "So luong", Width = 70, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Skip", HeaderText = "Bo qua", Width = 55 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Trang thai doi ten", Width = 150, ReadOnly = true });
        foreach (var property in _properties)
        {
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = property.Key,
                HeaderText = property.Header,
                Width = 170,
                ReadOnly = property.ReadOnly,
                Visible = property.Key is "PartNumber" or "Description" or "Material"
            });
        }
        UiStyles.StyleGrid(_grid);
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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 126));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 184));

        var top = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            AutoScroll = true,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(2)
        };
        top.Controls.Add(UiStyles.CreateButton("Tải lại").Also(b => b.Click += (_, _) => Reload()));
        top.Controls.Add(UiStyles.CreateButton("Cột hiển thị ▾").Also(b => b.Click += (_, _) => ChooseVisibleColumns()));
        top.Controls.Add(new Label { Text = "Lọc:", AutoSize = true, Margin = new Padding(8, 8, 4, 0) });
        top.Controls.Add(_filter);
        _filter.Width = 180;
        _filter.TextChanged += (_, _) => ApplyFilters();
        top.Controls.Add(new Label { Text = "Loại:", AutoSize = true, Margin = new Padding(8, 8, 4, 0) });
        _kindFilter.Items.AddRange(["Tất cả", "Assembly", "Part", "Sheet Metal", "Thư viện"]);
        _kindFilter.Width = 110;
        _kindFilter.SelectedIndex = 0;
        _kindFilter.SelectedIndexChanged += (_, _) => ApplyFilters();
        top.Controls.Add(_kindFilter);
        top.Controls.Add(UiStyles.CreateButton("Tick hàng đang hiện").Also(b => b.Click += (_, _) => SetVisibleChecked(true)));
        top.Controls.Add(UiStyles.CreateButton("Bỏ tick tất cả").Also(b => b.Click += (_, _) => SetVisibleChecked(false)));
        root.Controls.Add(top, 0, 0);

        var rename = new GroupBox
        {
            Text = "Đổi tên Part Number theo phân cấp lắp ráp",
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 6),
            Margin = new Padding(0, 0, 0, 4)
        };
        var renameGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 2,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
        renameGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        renameGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        renameGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        var previewPartNumbers = UiStyles.CreateButton("Xem trước");
        previewPartNumbers.Dock = DockStyle.Fill;
        previewPartNumbers.Margin = new Padding(6, 3, 0, 3);
        previewPartNumbers.Click += (_, _) => PreviewHierarchicalPartNumbers();
        _prefix.Dock = DockStyle.Fill;
        _prefix.Margin = new Padding(0, 4, 12, 4);
        _digits.Width = 68;
        _digits.Anchor = AnchorStyles.Left;
        _digits.Margin = new Padding(0, 4, 0, 4);
        _overwritePartNumber.Dock = DockStyle.Fill;
        _overwritePartNumber.AutoSize = false;
        _overwritePartNumber.TextAlign = ContentAlignment.MiddleLeft;
        _overwritePartNumber.Margin = new Padding(0, 3, 0, 3);

        renameGrid.Controls.Add(UiStyles.CreateFieldLabel("Prefix:"), 0, 0);
        renameGrid.Controls.Add(_prefix, 1, 0);
        renameGrid.Controls.Add(UiStyles.CreateFieldLabel("Số chữ số hậu tố:"), 2, 0);
        renameGrid.Controls.Add(_digits, 3, 0);
        renameGrid.Controls.Add(_overwritePartNumber, 0, 1);
        renameGrid.SetColumnSpan(_overwritePartNumber, 4);
        renameGrid.Controls.Add(previewPartNumbers, 4, 1);
        rename.Controls.Add(renameGrid);
        root.Controls.Add(rename, 0, 1);

        var findReplace = new GroupBox
        {
            Text = "Tìm && thay thế",
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 6),
            Margin = new Padding(0, 0, 0, 4)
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

        _find.Dock = DockStyle.Fill;
        _find.Margin = new Padding(0, 4, 12, 4);
        _replace.Dock = DockStyle.Fill;
        _replace.Margin = new Padding(0, 4, 12, 4);
        _caseSensitive.Dock = DockStyle.Fill;
        _caseSensitive.AutoSize = false;
        _caseSensitive.TextAlign = ContentAlignment.MiddleLeft;
        _caseSensitive.Margin = new Padding(0, 3, 0, 3);
        _wholeWord.Dock = DockStyle.Fill;
        _wholeWord.AutoSize = false;
        _wholeWord.TextAlign = ContentAlignment.MiddleLeft;
        _wholeWord.Margin = new Padding(0, 3, 0, 3);
        _regex.Dock = DockStyle.Fill;
        _regex.AutoSize = false;
        _regex.TextAlign = ContentAlignment.MiddleLeft;
        _regex.Margin = new Padding(0, 3, 0, 3);
        _targetProperty.Dock = DockStyle.Fill;
        _targetProperty.Margin = new Padding(0, 4, 12, 4);
        _scope.Dock = DockStyle.Fill;
        _scope.Margin = new Padding(0, 4, 12, 4);

        var replacePreview = UiStyles.CreateButton("Thay thế (xem trước)");
        replacePreview.Dock = DockStyle.Fill;
        replacePreview.Margin = new Padding(4, 3, 4, 3);
        replacePreview.Click += (_, _) => ReplacePreview();
        var tickMatches = UiStyles.CreateButton("Tick hàng có chứa");
        tickMatches.Dock = DockStyle.Fill;
        tickMatches.Margin = new Padding(4, 3, 0, 3);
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
            Padding = new Padding(8, 6, 8, 4),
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
            row.Cells["Kind"].Value = isLibrary ? kind + " (Thu vien)" : kind;
            row.Cells["Level"].Value = levels[fullName];
            row.Cells["Quantity"].Value = counts[fullName];
            foreach (var property in _properties)
                row.Cells[property.Key].Value = ReadProperty(document, property);
        }
        _status.Text = "Da tai " + _grid.Rows.Count + " file.";
        Log("Da tai " + _grid.Rows.Count + " file tu " + IOPath.GetFileName(_assembly.FullFileName));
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
            DocumentTypeEnum.kAssemblyDocumentObject => "Assembly",
            DocumentTypeEnum.kPartDocumentObject when document.SubType == SheetMetalSubtype => "Sheet Metal",
            DocumentTypeEnum.kPartDocumentObject => "Part",
            _ => "Tai lieu khac"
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
                throw new InvalidOperationException("Khong tim thay iProperty '" + property.PropertyName + "'");
        }
        else existing.Value = value;
    }

    private void ApplyChanges()
    {
        _grid.EndEdit();
        if (MessageBox.Show(this, "Ghi cac thay doi iProperty vao cac file?", "Ap dung",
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
                    Log("OK   " + IOPath.GetFileName(documentRow.FullName) + " [" + property.Header + "]");
                    cell.Tag = newValue;
                }
                catch (Exception ex)
                {
                    failed++;
                    Log("LOI  " + IOPath.GetFileName(documentRow.FullName) + " [" + property.Header + "]: " + ex.Message);
                }
            }
            if (_save.Checked)
            {
                try { documentRow.Document.Save(); } catch (Exception ex) { failed++; Log("LOI luu: " + ex.Message); }
            }
        }
        if (_browserName.Checked) RenameBrowserNames();
        try { _assembly.Update(); } catch { }
        _status.Text = "XONG: " + changed + " da ghi, " + failed + " loi, " + skipped + " bo qua.";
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
                catch (Exception ex) { Log("LOI doi ten Browser: " + ex.Message); }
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
        _status.Text = "Da xem truoc doi Part Number theo phan cap.";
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
                1 => kind.StartsWith("Assembly", StringComparison.OrdinalIgnoreCase),
                2 => kind.StartsWith("Part", StringComparison.OrdinalIgnoreCase),
                3 => kind.StartsWith("Sheet Metal", StringComparison.OrdinalIgnoreCase),
                4 => kind.Contains("Thu vien", StringComparison.OrdinalIgnoreCase),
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
            Text = "Cot hien thi",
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
        var ok = UiStyles.CreateButton("Dong", primary: true);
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
