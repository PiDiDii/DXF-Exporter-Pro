using Inventor;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using InventorApplication = Inventor.Application;
using IOEnvironment = System.Environment;
using IOPath = System.IO.Path;
using IOFile = System.IO.File;
using IODirectory = System.IO.Directory;
using WinFormsTextBox = System.Windows.Forms.TextBox;
using WinFormsPoint = System.Drawing.Point;

namespace InventorDxfExporter.UI.Forms;

public sealed class HoleConcentricityForm : Form
{
    private readonly InventorApplication _application;
    private readonly AssemblyDocument _assembly;
    private readonly WinFormsTextBox _occurrenceA = new() { ReadOnly = true };
    private readonly WinFormsTextBox _occurrenceB = new() { ReadOnly = true };
    private readonly WinFormsTextBox _tolerance = new() { Text = "0.05" };
    private readonly WinFormsTextBox _suspect = new() { Text = "3" };
    private readonly WinFormsTextBox _gap = new() { Text = "100" };
    private readonly WinFormsTextBox _minimumHoles = new() { Text = "2" };
    private readonly WinFormsTextBox _diameterMin = new() { Text = "0" };
    private readonly WinFormsTextBox _diameterMax = new() { Text = "0" };
    private readonly CheckBox _roundOnly = new() { Text = "Chi lo tron", AutoSize = true };
    private readonly CheckBox _onlySelected = new() { Text = "Chi cac Part dang chon trong Inventor", AutoSize = true };
    private readonly CheckBox _writeLog = new() { Text = "Ghi file log .txt", AutoSize = true, Checked = true };
    private readonly CheckBox _writeCsv = new() { Text = "Xuat CSV (mo bang Excel)", AutoSize = true, Checked = true };
    private readonly WinFormsTextBox _log = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private ComponentOccurrence? _selectedA;
    private ComponentOccurrence? _selectedB;

    private sealed record HoleInfo(ComponentOccurrence Occurrence, string OccurrenceName,
        double DiameterMm, double CenterX, double CenterY, double CenterZ,
        double NormalX, double NormalY, double NormalZ);

    public HoleConcentricityForm(InventorApplication application)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _assembly = application.ActiveDocument as AssemblyDocument
            ?? throw new InvalidOperationException("Hay mo file Assembly (.iam).");
        UiStyles.Initialize(this);
        Text = "Kiem tra loi thiet ke";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(536, 640);
        MinimumSize = new Size(536, 640);
        MaximumSize = new Size(536, 640);
        LoadSelection();
        BuildUi();
    }

    private void BuildUi()
    {
        var groupA = new GroupBox { Text = "1. Chon chi tiet (A dung cho va cham; A-B dung cho lech lo)", Location = new WinFormsPoint(10, 10), Size = new Size(500, 135) };
        AddLabel(groupA, "Chi tiet A:", 12, 31); _occurrenceA.SetBounds(95, 28, 300, 23); groupA.Controls.Add(_occurrenceA);
        AddLabel(groupA, "Chi tiet B:", 12, 63); _occurrenceB.SetBounds(95, 60, 300, 23); groupA.Controls.Add(_occurrenceB);
        var buttonA = AddButton(groupA, "Chon...", 405, 27, 80, 26);
        var buttonB = AddButton(groupA, "Chon...", 405, 59, 80, 26);
        var buttonSelected = AddButton(groupA, "Lay 2 chi tiet dang chon", 95, 95, 200, 26);
        buttonA.Click += (_, _) => PickOccurrence(true);
        buttonB.Click += (_, _) => PickOccurrence(false);
        buttonSelected.Click += (_, _) => LoadSelection();

        var groupB = new GroupBox { Text = "2. Dieu kien ghep lo (mm)", Location = new WinFormsPoint(10, 155), Size = new Size(500, 125) };
        AddLabel(groupB, "Dung sai dong tam:", 12, 31); _tolerance.SetBounds(205, 28, 70, 23); groupB.Controls.Add(_tolerance);
        AddLabel(groupB, "lech <= gia tri nay = dong tam (dat)", 285, 31);
        AddLabel(groupB, "Pham vi lech toi da:", 12, 63); _suspect.SetBounds(205, 60, 70, 23); groupB.Controls.Add(_suspect);
        AddLabel(groupB, "lech xa hon = BO QUA, khong tinh", 285, 63);
        AddLabel(groupB, "Khoang cach truc toi da:", 12, 95); _gap.SetBounds(205, 92, 70, 23); groupB.Controls.Add(_gap);
        AddLabel(groupB, "khoang cach doc truc giua 2 lo", 285, 95);

        var groupC = new GroupBox { Text = "3. Bo loc quet toan Assembly", Location = new WinFormsPoint(10, 290), Size = new Size(500, 130) };
        AddLabel(groupC, "So lo toi thieu moi nhom:", 12, 31); _minimumHoles.SetBounds(205, 28, 70, 23); groupC.Controls.Add(_minimumHoles);
        AddLabel(groupC, "2 = moi vi tri co it nhat 2 lop", 285, 31);
        AddLabel(groupC, "Duong kinh O tu:", 12, 63); _diameterMin.SetBounds(205, 60, 70, 23); groupC.Controls.Add(_diameterMin);
        AddLabel(groupC, "den", 285, 63); _diameterMax.SetBounds(320, 60, 70, 23); groupC.Controls.Add(_diameterMax);
        AddLabel(groupC, "(0 = khong gioi han)", 395, 63);
        _roundOnly.SetBounds(12, 95, 150, 22); groupC.Controls.Add(_roundOnly);
        _onlySelected.SetBounds(170, 95, 320, 22); groupC.Controls.Add(_onlySelected);

        var groupD = new GroupBox { Text = "4. Xuat ket qua", Location = new WinFormsPoint(10, 430), Size = new Size(500, 60) };
        _writeLog.SetBounds(12, 26, 230, 22); groupD.Controls.Add(_writeLog);
        _writeCsv.SetBounds(260, 26, 230, 22); groupD.Controls.Add(_writeCsv);

        var scan = AddButton(this, "Quet toan Assembly", 10, 500, 240, 34);
        var collision = AddButton(this, "Va cham toan Assembly (chi tiet A)", 260, 500, 250, 34);
        var check = AddButton(this, "Kiem tra lech lo A-B", 10, 542, 160, 32);
        var clear = AddButton(this, "Xoa mau cu", 180, 542, 160, 32);
        var close = AddButton(this, "Dong", 350, 542, 160, 32);
        close.DialogResult = DialogResult.Cancel;
        scan.Click += (_, _) => ScanAssembly();
        collision.Click += (_, _) => CheckInterference();
        check.Click += (_, _) => CheckSelectedPair();
        clear.Click += (_, _) => ClearTemporaryState();

        Controls.Add(groupA); Controls.Add(groupB); Controls.Add(groupC); Controls.Add(groupD);
        CancelButton = close;
    }

    private void AddLabel(Control parent, string text, int x, int y)
    {
        parent.Controls.Add(new Label { Text = text, AutoSize = true, Location = new WinFormsPoint(x, y + 5) });
    }

    private static Button AddButton(Control parent, string text, int x, int y, int width, int height)
    {
        var button = new Button
        {
            Text = text,
            Location = new WinFormsPoint(x, y),
            Size = new Size(width, height)
        };
        parent.Controls.Add(button);
        return button;
    }

    private void LoadSelection()
    {
        _selectedA = null;
        _selectedB = null;
        if (_assembly.SelectSet.Count == 2)
        {
            _selectedA = _assembly.SelectSet[1] as ComponentOccurrence;
            _selectedB = _assembly.SelectSet[2] as ComponentOccurrence;
        }
        else if (_assembly.SelectSet.Count == 1)
        {
            _selectedA = _assembly.SelectSet[1] as ComponentOccurrence;
        }
        _occurrenceA.Text = _selectedA?.Name ?? string.Empty;
        _occurrenceB.Text = _selectedB?.Name ?? string.Empty;
    }

    private void PickOccurrence(bool isA)
    {
        var selected = _assembly.SelectSet;
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Hay chon mot chi tiet trong Inventor truoc.", "Chon chi tiet",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var occurrence = selected[1] as ComponentOccurrence;
        if (occurrence is null) return;
        if (isA)
        {
            _selectedA = occurrence;
            _occurrenceA.Text = occurrence.Name;
        }
        else
        {
            _selectedB = occurrence;
            _occurrenceB.Text = occurrence.Name;
        }
    }

    private bool ReadFilters(out double toleranceMm, out double suspectMm, out double gapMm,
        out int minimumHoles, out double diameterMinMm, out double diameterMaxMm)
    {
        toleranceMm = suspectMm = gapMm = diameterMinMm = diameterMaxMm = 0;
        minimumHoles = 2;
        if (!double.TryParse(_tolerance.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out toleranceMm)
            || !double.TryParse(_suspect.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out suspectMm)
            || !double.TryParse(_gap.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out gapMm)
            || !int.TryParse(_minimumHoles.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out minimumHoles)
            || !double.TryParse(_diameterMin.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out diameterMinMm)
            || !double.TryParse(_diameterMax.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out diameterMaxMm)
            || toleranceMm < 0 || suspectMm < toleranceMm || gapMm < 0 || minimumHoles < 1
            || diameterMinMm < 0 || diameterMaxMm < 0)
        {
            MessageBox.Show(this, "Gia tri dieu kien khong hop le.", "Kiem tra lo",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        return true;
    }

    private void ScanAssembly()
    {
        if (!ReadFilters(out var toleranceMm, out var suspectMm, out var gapMm,
            out var minimumHoles, out var diameterMinMm, out var diameterMaxMm)) return;
        try
        {
            var occurrences = GetOccurrences();
            var holes = new List<HoleInfo>();
            foreach (var occurrence in occurrences)
                holes.AddRange(CollectRoundHoles(occurrence, diameterMinMm, diameterMaxMm));
            if (holes.Count < minimumHoles)
            {
                MessageBox.Show(this, "Khong tim thay du so lo thoa bo loc.", "Quet toan Assembly",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var result = new System.Text.StringBuilder();
            result.AppendLine("QUET LO DONG TAM TOAN ASSEMBLY");
            result.AppendLine("Assembly: " + _assembly.DisplayName);
            result.AppendLine("Dung sai: " + toleranceMm.ToString("0.###", CultureInfo.InvariantCulture) + " mm");
            result.AppendLine("Phạm vi lệch: " + suspectMm.ToString("0.###", CultureInfo.InvariantCulture) + " mm");
            var pairCount = 0;
            var reached = 0;
            for (var i = 0; i < holes.Count - 1; i++)
            {
                for (var j = i + 1; j < holes.Count; j++)
                {
                    var a = holes[i];
                    var b = holes[j];
                    if (a.OccurrenceName == b.OccurrenceName) continue;
                    var parallel = Math.Abs(a.NormalX * b.NormalX + a.NormalY * b.NormalY + a.NormalZ * b.NormalZ);
                    if (parallel < 0.999) continue;
                    var distance = Math.Sqrt(Math.Pow(a.CenterX - b.CenterX, 2) + Math.Pow(a.CenterY - b.CenterY, 2) + Math.Pow(a.CenterZ - b.CenterZ, 2)) * 10.0;
                    if (distance > suspectMm) continue;
                    pairCount++;
                    if (distance <= toleranceMm) reached++;
                    result.AppendLine((distance <= toleranceMm ? "DAT " : "LECH ") +
                        a.OccurrenceName + " <-> " + b.OccurrenceName +
                        " | lech " + distance.ToString("0.000", CultureInfo.InvariantCulture) + " mm");
                }
            }
            result.AppendLine("Cap lo da xet: " + pairCount);
            result.AppendLine("Vi tri dat: " + reached);
            ShowScanResult(result.ToString());
            if (_writeCsv.Checked) WriteCsv(result.ToString());
            if (_writeLog.Checked) WriteLog(result.ToString());
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Loi khi quet Assembly: " + ex.Message, "Quet toan Assembly",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void CheckSelectedPair()
    {
        if (_selectedA is null || _selectedB is null)
        {
            MessageBox.Show(this, "Hay chon chi tiet A va B truoc.", "Kiem tra lo A-B",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!ReadFilters(out var toleranceMm, out _, out _, out _, out var diameterMinMm, out var diameterMaxMm)) return;
        var holesA = CollectRoundHoles(_selectedA, diameterMinMm, diameterMaxMm);
        var holesB = CollectRoundHoles(_selectedB, diameterMinMm, diameterMaxMm);
        var result = new System.Text.StringBuilder();
        result.AppendLine("KIEM TRA LECH LO A-B");
        result.AppendLine(_selectedA.Name + " <-> " + _selectedB.Name);
        var count = 0;
        foreach (var a in holesA)
        {
            foreach (var b in holesB)
            {
                var parallel = Math.Abs(a.NormalX * b.NormalX + a.NormalY * b.NormalY + a.NormalZ * b.NormalZ);
                if (parallel < 0.999) continue;
                var offset = Math.Sqrt(Math.Pow(a.CenterX - b.CenterX, 2) + Math.Pow(a.CenterY - b.CenterY, 2) + Math.Pow(a.CenterZ - b.CenterZ, 2)) * 10.0;
                count++;
                result.AppendLine((offset <= toleranceMm ? "DAT " : "LECH ") + offset.ToString("0.000", CultureInfo.InvariantCulture) + " mm");
            }
        }
        result.AppendLine("Cap lo: " + count);
        ShowScanResult(result.ToString());
        if (_writeLog.Checked) WriteLog(result.ToString());
    }

    private void CheckInterference()
    {
        if (_selectedA is null)
        {
            MessageBox.Show(this, "Hay chon chi tiet A truoc.", "Va cham toan Assembly",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            var setA = _application.TransientObjects.CreateObjectCollection();
            setA.Add(_selectedA);
            var setB = _application.TransientObjects.CreateObjectCollection();
            foreach (var occurrence in GetOccurrences())
                if (!ReferenceEquals(occurrence, _selectedA)) setB.Add(occurrence);
            var results = _assembly.ComponentDefinition.AnalyzeInterference(setA, setB);
            ShowScanResult(results is null
                ? "Khong co ket qua va cham."
                : "Da chay kiem tra va cham giua chi tiet A va cac chi tiet con lai.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Loi va cham: " + ex.Message, "Va cham toan Assembly",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ClearTemporaryState()
    {
        _application.StatusBarText = "Da xoa thong tin tam cua kiem tra lo.";
        Log("Da xoa mau cu.");
    }

    private IReadOnlyList<ComponentOccurrence> GetOccurrences()
    {
        var result = new List<ComponentOccurrence>();
        if (_onlySelected.Checked)
        {
            foreach (var selected in _assembly.SelectSet)
                if (selected is ComponentOccurrence occurrence && !occurrence.Suppressed)
                    result.Add(occurrence);
            return result;
        }
        foreach (ComponentOccurrence occurrence in _assembly.ComponentDefinition.Occurrences.AllLeafOccurrences)
            if (!occurrence.Suppressed) result.Add(occurrence);
        return result;
    }

    private static IReadOnlyList<HoleInfo> CollectRoundHoles(ComponentOccurrence occurrence,
        double diameterMinMm, double diameterMaxMm)
    {
        var result = new List<HoleInfo>();
        try
        {
            foreach (SurfaceBody body in occurrence.SurfaceBodies)
            {
                foreach (Face face in body.Faces)
                {
                    if (face.SurfaceType != SurfaceTypeEnum.kPlaneSurface || face.Geometry is not Plane plane) continue;
                    foreach (EdgeLoop loop in face.EdgeLoops)
                    {
                        if (loop.IsOuterEdgeLoop || loop.Edges.Count != 1) continue;
                        var edge = loop.Edges[1];
                        if (edge.GeometryType != CurveTypeEnum.kCircleCurve || edge.Geometry is not Circle circle) continue;
                        var diameterMm = circle.Radius * 20.0;
                        if (diameterMinMm > 0 && diameterMm < diameterMinMm) continue;
                        if (diameterMaxMm > 0 && diameterMm > diameterMaxMm) continue;
                        result.Add(new HoleInfo(occurrence, occurrence.Name, diameterMm,
                            circle.Center.X, circle.Center.Y, circle.Center.Z,
                            plane.Normal.X, plane.Normal.Y, plane.Normal.Z));
                    }
                }
            }
        }
        catch (COMException) { }
        return result;
    }

    private void ShowScanResult(string content)
    {
        using var dialog = new Form
        {
            Text = "Ket qua kiem tra lo",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(700, 520)
        };
        var text = new WinFormsTextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Text = content };
        var close = new Button { Text = "Dong", Dock = DockStyle.Bottom, Height = 34, DialogResult = DialogResult.OK };
        dialog.Controls.Add(text); dialog.Controls.Add(close);
        dialog.ShowDialog(this);
    }

    private void WriteLog(string content)
    {
        var path = WriteText("KiemTraDongTamLo_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt", content);
        if (!string.IsNullOrEmpty(path)) Log("Da ghi log: " + path);
    }

    private void WriteCsv(string content)
    {
        var path = WriteText("KiemTraDongTamLo_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv", content);
        if (!string.IsNullOrEmpty(path)) Log("Da ghi CSV: " + path);
    }

    private string WriteText(string fileName, string content)
    {
        try
        {
            var directory = IOPath.GetDirectoryName(_assembly.FullFileName);
            if (string.IsNullOrWhiteSpace(directory))
                directory = IOEnvironment.GetFolderPath(IOEnvironment.SpecialFolder.DesktopDirectory);
            IODirectory.CreateDirectory(directory);
            var path = IOPath.Combine(directory, fileName);
            IOFile.WriteAllText(path, content, new System.Text.UTF8Encoding(true));
            return path;
        }
        catch (Exception ex)
        {
            Log("Khong ghi duoc file: " + ex.Message);
            return string.Empty;
        }
    }

    private void Log(string message)
    {
        if (_log.IsHandleCreated)
            _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + IOEnvironment.NewLine);
    }
}
