using Inventor;
using InventorDxfExporter.Core;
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

    private readonly List<BulkPropertyColumn> _properties = [.. BulkPropertyColumn.Standard];
    private readonly Dictionary<string, BulkPropertyColumn> _custom = new(StringComparer.OrdinalIgnoreCase);

    private sealed record DocumentRow(Document Document, string FullName, BulkDocumentKind? Kind,
        bool IsLibrary, bool CustomLoaded);
    private sealed record LoadedValue(string Name, object Value);

    public BulkIPropertyForm(InventorApplication application)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _assembly = application.ActiveDocument as AssemblyDocument
            ?? throw new InvalidOperationException("Hãy mở cụm lắp ráp (.iam).");
        UiStyles.Initialize(this);
        Text = "Sửa hàng loạt iProperty / Mã chi tiết (Tìm và thay thế)";
        StartPosition = FormStartPosition.CenterScreen;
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
            AddPropertyColumn(property);
        UiStyles.StyleGrid(_grid);
        foreach (DataGridViewColumn column in _grid.Columns)
            column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        foreach (var columnName in new[] { "Checked", "Level", "Quantity", "Skip" })
        {
            if (_grid.Columns[columnName] is { } column)
                column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        }
    }

    private void AddPropertyColumn(BulkPropertyColumn property)
    {
        var column = new DataGridViewTextBoxColumn
        {
            Name = property.Key,
            HeaderText = property.Header,
            ToolTipText = property.ReadOnly ? property.Header + " (chỉ đọc)" : property.Header,
            Width = property.Key switch
            {
                "PartNumber" => 150,
                "Description" => 170,
                "Material" => 110,
                _ => property.IsCustom ? Math.Clamp(TextRenderer.MeasureText(property.Header, UiStyles.SemiboldFont).Width + 40, 155, 330) : 145
            },
            ReadOnly = property.ReadOnly,
            Visible = property.Key is "PartNumber" or "Description" or "Material"
        };
        column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _grid.Columns.Add(column);
        _targetProperty.Items.Add(property);
    }

    private BulkPropertyColumn EnsureCustomColumn(string name)
    {
        if (_custom.TryGetValue(name, out var existing)) return existing;
        var property = BulkPropertyColumn.Custom(name);
        _custom.Add(name, property);
        _properties.Add(property);
        AddPropertyColumn(property);
        return property;
    }

    private void AddCustomColumn()
    {
        var name = BulkIPropertyLayout.PromptCustomName(this);
        if (name is null) return;
        var property = EnsureCustomColumn(name);
        var column = _grid.Columns[property.Key]!;
        column.Visible = true;
        _targetProperty.SelectedItem = property;
        _grid.FirstDisplayedScrollingColumnIndex = column.Index;
        Log($"Đang hiển thị {property.Header}. Nhập giá trị và chọn các hàng cần ghi trước khi áp dụng.");
    }

    private void BuildUi()
    {
        var reload = UiStyles.CreateButton("Tải lại");
        reload.Click += (_, _) => Reload();
        var columns = UiStyles.CreateButton("Cột hiển thị ▾");
        columns.Click += (_, _) => ChooseVisibleColumns();
        var addCustom = UiStyles.CreateButton("Thêm cột tùy chỉnh");
        addCustom.Click += (_, _) => AddCustomColumn();
        var selectVisible = UiStyles.CreateButton("Chọn hàng hiện");
        selectVisible.Click += (_, _) => SetVisibleChecked(true);
        var clearSelection = UiStyles.CreateButton("Bỏ chọn tất cả");
        clearSelection.Click += (_, _) => SetVisibleChecked(false);

        _kindFilter.Items.AddRange(["Tất cả", BulkDocumentKind.Assembly.Label, BulkDocumentKind.Part.Label,
            BulkDocumentKind.SheetMetal.Label, "Thư viện"]);
        _kindFilter.SelectedIndex = 0;
        _kindFilter.SelectedIndexChanged += (_, _) => ApplyFilters();
        _filter.TextChanged += (_, _) => ApplyFilters();

        _targetProperty.SelectedIndex = 0;
        _scope.Items.AddRange(["Các hàng đã tick", "Các hàng đang hiển thị (đã lọc)", "Tất cả các hàng"]);
        _scope.SelectedIndex = 1;

        var previewPartNumbers = UiStyles.CreateButton("Xem trước");
        previewPartNumbers.Click += (_, _) => PreviewPartNumbers();
        var replacePreview = UiStyles.CreateButton("Thay thế (xem trước)");
        replacePreview.Click += (_, _) => FindInColumn(replace: true);
        var tickMatches = UiStyles.CreateButton("Chọn hàng khớp nội dung");
        tickMatches.Click += (_, _) => FindInColumn(replace: false);

        var apply = UiStyles.CreateButton("Áp dụng thay đổi", primary: true);
        apply.Click += (_, _) => ApplyChanges();

        BulkIPropertyLayout.Build(this,
            BulkIPropertyLayout.Toolbar(reload, columns, addCustom, _filter, _kindFilter, selectVisible, clearSelection),
            BulkIPropertyLayout.Rename(_prefix, _digits, _overwritePartNumber, previewPartNumbers),
            BulkIPropertyLayout.FindReplace(_find, _replace, _targetProperty, _scope,
                _caseSensitive, _wholeWord, _regex, replacePreview, tickMatches),
            _grid, _log, BulkIPropertyLayout.Actions(apply, _save, _includeLibrary, _browserName, _status));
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
            row.Cells["Checked"].Value = false;
            row.Cells["File"].Value = IOPath.GetFileName(fullName);
            row.Cells["Kind"].Value = (kind?.Label ?? "Tài liệu khác") + (isLibrary ? " (Thư viện)" : "");
            row.Cells["Level"].Value = levels[fullName];
            row.Cells["Quantity"].Value = counts[fullName];
            foreach (var property in BulkPropertyColumn.Standard)
            {
                var cell = row.Cells[property.Key];
                try
                {
                    var value = property.Key == "Thickness"
                        ? ReadThickness(document)
                        : StandardProperty(document, property).Value;
                    SetLoadedValue(cell, property.Name, value);
                }
                catch (Exception ex)
                {
                    cell.ReadOnly = true;
                    cell.ErrorText = ex.Message;
                    Log($"Không đọc được {IOPath.GetFileName(fullName)} [{property.Header}]. {ex.Message}");
                }
            }
            row.Tag = new DocumentRow(document, fullName, kind, isLibrary, LoadCustomProperties(document, row));
        }
        ApplyFilters();
        _status.Text = "Đã tải " + _grid.Rows.Count + " file.";
        Log($"Đã tải {_grid.Rows.Count} file từ {IOPath.GetFileName(order[0])}. Có {_custom.Count} cột tùy chỉnh trong “Cột hiển thị”.");
    }

    private bool LoadCustomProperties(Document document, DataGridViewRow row)
    {
        try
        {
            var set = document.PropertySets[BulkPropertyColumn.CustomSet];
            int count = set.Count;
            for (int i = 1; i <= count; i++)
            {
                var property = set[i];
                var name = property.Name;
                var column = EnsureCustomColumn(name);
                SetLoadedValue(row.Cells[column.Key], name, property.Value);
            }
            return true;
        }
        catch (Exception ex)
        {
            Log($"Không đọc đủ Custom iProperties của {row.Cells["File"].Value}. Tạm ngừng ghi cột tùy chỉnh cho file này. {ex.Message}");
            return false;
        }
    }

    private static void SetLoadedValue(DataGridViewCell cell, string name, object? value)
    {
        cell.Tag = new LoadedValue(name, value ?? string.Empty);
        cell.Value = Convert.ToString(value, CultureInfo.CurrentCulture);
    }

    private static string DocumentKey(Document document)
    {
        var fullName = document.FullDocumentName;
        return string.IsNullOrWhiteSpace(fullName)
            ? $"{document.InternalName}\\{document.DisplayName} (chưa lưu)"
            : fullName;
    }

    private static void AddDocument(Document document, Dictionary<string, int> counts, Dictionary<string, Document> documents,
        Dictionary<string, int> levels, List<string> order, int level)
    {
        var fullName = DocumentKey(document);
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
                var fullName = DocumentKey(document);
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
            catch (COMException ex) { Log($"Không đọc được thành phần ở bậc {level}. {ex.Message}"); }
        }
    }

    private static BulkDocumentKind? GetKind(Document document) =>
        document.DocumentType switch
        {
            DocumentTypeEnum.kAssemblyDocumentObject => BulkDocumentKind.Assembly,
            DocumentTypeEnum.kPartDocumentObject => BulkDocumentKind.ForPart(document.SubType),
            _ => null
        };

    private static bool IsLibrary(string fullName) =>
        fullName.Contains("Content Center Files", StringComparison.OrdinalIgnoreCase)
        || fullName.Contains("Library", StringComparison.OrdinalIgnoreCase);

    private static string ReadThickness(Document document)
    {
        if (document is not PartDocument part || part.ComponentDefinition is not SheetMetalComponentDefinition sheet)
            return string.Empty;
        return Math.Round(Convert.ToDouble(sheet.Thickness.Value, CultureInfo.InvariantCulture) * 10.0, 3)
            .ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static Property StandardProperty(Document document, BulkPropertyColumn column)
    {
        var set = document.PropertySets[column.SetName];
        return column.Key == "RevisionNumber"
            ? set.ItemByPropId[(int)PropertiesForSummaryInformationEnum.kRevisionSummaryInformation]
            : set[column.Name];
    }

    private static void WriteProperty(DocumentRow row, BulkPropertyColumn column, DataGridViewCell cell, string text)
    {
        if (!row.Document.IsModifiable)
            throw new InvalidOperationException("Tài liệu hiện không cho phép chỉnh sửa.");
        if (column.IsCustom && !row.CustomLoaded)
            throw new InvalidOperationException("Hãy tải lại danh sách để kiểm tra các thuộc tính tùy chỉnh.");

        // A missing cell is different from a property that exists with an empty value.
        var original = cell.Tag as LoadedValue;
        if (column.IsCustom && original is null)
        {
            var created = row.Document.PropertySets[column.SetName].Add(text, column.Name);
            SetLoadedValue(cell, column.Name, created.Value);
            return;
        }
        if (original is null) throw new InvalidOperationException("Chưa đọc được giá trị ban đầu.");
        var property = column.IsCustom
            ? row.Document.PropertySets[column.SetName][original.Name]
            : StandardProperty(row.Document, column);
        if (!Equals(property.Value ?? string.Empty, original.Value))
            throw new InvalidOperationException("Giá trị trong Inventor đã thay đổi. Hãy tải lại trước khi ghi.");
        property.Value = column.IsCustom
            ? BulkPropertyColumn.ParseCustomValue(text, original.Value, CultureInfo.CurrentCulture)
            : text;
        SetLoadedValue(cell, original.Name, property.Value);
    }

    private bool ShouldSkip(DataGridViewRow row, DocumentRow documentRow) =>
        row.Cells["Skip"].Value is true || (documentRow.IsLibrary && !_includeLibrary.Checked);

    private void ApplyChanges()
    {
        if (!_grid.EndEdit()) return;
        if (MessageBox.Show(this, "Ghi các thay đổi iProperty vào các file?", "Áp dụng",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var changed = 0;
        var failed = 0;
        var skipped = 0;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not DocumentRow documentRow || Convert.ToBoolean(row.Cells["Checked"].Value ?? false) == false)
                continue;
            if (ShouldSkip(row, documentRow))
            {
                skipped++;
                continue;
            }
            var before = changed;
            foreach (var property in _properties)
            {
                if (property.ReadOnly) continue;
                var cell = row.Cells[property.Key];
                if (cell.ReadOnly) continue;
                var original = cell.Tag as LoadedValue;
                var newValue = Convert.ToString(cell.Value, CultureInfo.CurrentCulture) ?? string.Empty;
                if (original is null && string.IsNullOrWhiteSpace(newValue)) continue;
                if (newValue == Convert.ToString(original?.Value, CultureInfo.CurrentCulture)) continue;
                try
                {
                    WriteProperty(documentRow, property, cell, newValue);
                    changed++;
                    Log("THÀNH CÔNG  " + IOPath.GetFileName(documentRow.FullName) + " [" + property.Header + "]");
                    cell.Style.BackColor = DrawingColor.Empty;
                    cell.ErrorText = string.Empty;
                }
                catch (Exception ex)
                {
                    failed++;
                    cell.ErrorText = ex.Message;
                    Log("LỖI  " + IOPath.GetFileName(documentRow.FullName) + " [" + property.Header + "]: " + ex.Message);
                }
            }
            if (_save.Checked && changed > before)
            {
                try { documentRow.Document.Save(); } catch (Exception ex) { failed++; Log("LỖI lưu: " + ex.Message); }
            }
        }
        if (_browserName.Checked) RenameBrowserNames();
        try { _assembly.Update(); } catch (Exception ex) { failed++; Log("Lỗi cập nhật cụm lắp ráp. " + ex.Message); }
        _status.Text = "HOÀN TẤT: " + changed + " đã ghi, " + failed + " lỗi, " + skipped + " bỏ qua.";
    }

    private void RenameBrowserNames()
    {
        var partNumbers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not DocumentRow documentRow || row.Cells["Checked"].Value is not true
                || ShouldSkip(row, documentRow)) continue;
            var cell = row.Cells["PartNumber"];
            if (cell.Tag is not LoadedValue loaded || cell.ErrorText.Length > 0) continue;
            var partNumber = Convert.ToString(loaded.Value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty;
            if (!string.IsNullOrEmpty(partNumber))
                partNumbers[documentRow.FullName] = partNumber;
        }
        var counters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not DocumentRow documentRow || documentRow.Document is not AssemblyDocument nestedAssembly
                || ShouldSkip(row, documentRow)) continue;
            foreach (ComponentOccurrence occurrence in nestedAssembly.ComponentDefinition.Occurrences)
            {
                try
                {
                    if (occurrence.Definition.Document is not Document child) continue;
                    if (!partNumbers.TryGetValue(DocumentKey(child), out var partNumber)) continue;
                    var key = IOPath.GetFileName(documentRow.FullName) + "|" + partNumber;
                    counters[key] = counters.TryGetValue(key, out var count) ? count + 1 : 1;
                    occurrence.Name = partNumber + ":" + counters[key];
                }
                catch (Exception ex) { Log("LỖI đổi tên Browser: " + ex.Message); }
            }
        }
    }

    private void FindInColumn(bool replace)
    {
        if (string.IsNullOrWhiteSpace(_find.Text))
        {
            MessageBox.Show(this, "Hãy nhập chuỗi cần tìm.", "Tìm và thay thế",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_targetProperty.SelectedItem is not BulkPropertyColumn property) return;
        if (replace && property.ReadOnly)
        {
            MessageBox.Show(this, $"Cột {property.Header} chỉ cho phép đọc.", "Tìm và thay thế",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var pattern = _regex.Checked ? _find.Text : Regex.Escape(_find.Text);
        if (_wholeWord.Checked && !_regex.Checked) pattern = @"(?<!\w)" + pattern + @"(?!\w)";
        var options = _caseSensitive.Checked ? RegexOptions.None : RegexOptions.IgnoreCase;
        var matches = new List<(DataGridViewRow Row, string Value)>();
        try
        {
            var search = new Regex(pattern, options, TimeSpan.FromMilliseconds(250));
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (!ScopeContains(row)) continue;
                var cell = row.Cells[property.Key];
                if (replace && cell.ReadOnly) continue;
                var value = Convert.ToString(cell.Value, CultureInfo.CurrentCulture) ?? string.Empty;
                if (!replace)
                {
                    if (search.IsMatch(value)) matches.Add((row, value));
                    continue;
                }
                var replaced = _regex.Checked
                    ? search.Replace(value, _replace.Text)
                    : search.Replace(value, _ => _replace.Text);
                if (value != replaced) matches.Add((row, replaced));
            }
        }
        catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException)
        {
            MessageBox.Show(this, "Biểu thức tìm kiếm không hợp lệ hoặc mất quá nhiều thời gian. Hãy kiểm tra lại.",
                "Tìm và thay thế", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _grid.Columns[property.Key]!.Visible = true;
        foreach (var (row, value) in matches)
        {
            if (!replace)
            {
                row.Cells["Checked"].Value = true;
                continue;
            }
            var cell = row.Cells[property.Key];
            cell.Value = value;
            cell.Style.BackColor = DrawingColor.FromArgb(255, 246, 204);
        }
        _status.Text = replace ? $"Đã xem trước {matches.Count} thay đổi." : $"Tìm thấy {matches.Count} hàng khớp.";
    }

    private void PreviewPartNumbers()
    {
        if (!_grid.EndEdit()) return;
        var prefix = _prefix.Text.Trim();
        var digits = (int)_digits.Value;
        var sequence = 0;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (!row.Visible || row.Tag is not DocumentRow documentRow
                || documentRow.Kind is null || ShouldSkip(row, documentRow)) continue;
            var cell = row.Cells["PartNumber"];
            if (cell.ReadOnly || (!_overwritePartNumber.Checked && !string.IsNullOrWhiteSpace(Convert.ToString(cell.Value))))
                continue;
            cell.Value = documentRow.Kind.FormatPartNumber(prefix, ++sequence, digits, documentRow.IsLibrary);
            cell.Style.BackColor = DrawingColor.FromArgb(255, 246, 204);
        }
        _status.Text = $"Đã xem trước {sequence} mã theo loại tài liệu.";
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
            var documentRow = row.Tag as DocumentRow;
            var typeMatches = _kindFilter.SelectedIndex switch
            {
                1 => documentRow?.Kind == BulkDocumentKind.Assembly,
                2 => documentRow?.Kind == BulkDocumentKind.Part,
                3 => documentRow?.Kind == BulkDocumentKind.SheetMetal,
                4 => documentRow?.IsLibrary == true,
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
            FormBorderStyle = FormBorderStyle.Sizable,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            MinimumSize = new Size(350, 320),
            ClientSize = new Size(450, 460)
        };
        UiStyles.Initialize(dialog);
        var panel = new CheckedListBox
        {
            Dock = DockStyle.Fill, CheckOnClick = true, HorizontalScrollbar = true, IntegralHeight = false
        };
        foreach (var property in _properties)
            panel.Items.Add(property, _grid.Columns[property.Key]!.Visible);
        var ok = UiStyles.CreateButton("Đóng", primary: true);
        ok.DialogResult = DialogResult.OK;
        var footer = UiStyles.CreateFooter(ok);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        root.Controls.Add(panel, 0, 0); root.Controls.Add(footer, 0, 1);
        dialog.Controls.Add(root);
        dialog.AcceptButton = ok;
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            for (var i = 0; i < panel.Items.Count; i++)
            {
                var property = (BulkPropertyColumn)panel.Items[i];
                _grid.Columns[property.Key]!.Visible = panel.GetItemChecked(i);
            }
        }
    }

    private void Log(string message)
    {
        _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + IOEnvironment.NewLine);
    }
}
