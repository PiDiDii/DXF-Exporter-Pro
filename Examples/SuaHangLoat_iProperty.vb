' =====================================================================
'  SUA HANG LOAT iPROPERTY / PART NUMBER (FIND & REPLACE) - Inventor 2027
'  Cach dung: mo file Assembly -> tao rule iLogic moi -> dan toan bo code nay -> Run.
'  Form khong khoa (non-modal): van thao tac duoc trong Inventor khi form dang mo.
' =====================================================================
AddReference "System.Windows.Forms"
AddReference "System.Drawing.Primitives"
AddReference "System.Drawing.Common"
AddReference "System.Collections.NonGeneric"
Imports System.Collections.Generic
Imports System.Text.RegularExpressions
Imports WF = System.Windows.Forms
Imports DR = System.Drawing

Sub Main()
    Dim ad As Inventor.Document = ThisApplication.ActiveDocument
    If ad Is Nothing OrElse ad.DocumentType <> Inventor.DocumentTypeEnum.kAssemblyDocumentObject Then
        WF.MessageBox.Show("Hãy mở file Assembly rồi chạy lại rule này.", "Sửa hàng loạt iProperty")
        Return
    End If
    For Each f As WF.Form In WF.Application.OpenForms
        If f.Name = "PNEditorForm" Then
            f.Activate()
            Return
        End If
    Next
    Dim frm As New PNEditorForm(ThisApplication)
    frm.Show(New WinWrap(ThisApplication.MainFrameHWND))
End Sub

' ---------------------------------------------------------------------
Class WinWrap
    Implements WF.IWin32Window
    Private _h As IntPtr
    Public Sub New(h As Long)
        _h = New IntPtr(h)
    End Sub
    Public ReadOnly Property Handle As IntPtr Implements WF.IWin32Window.Handle
        Get
            Return _h
        End Get
    End Property
End Class

' ---------------------------------------------------------------------
Class PropDef
    Public Key As String
    Public Header As String
    Public SetName As String
    Public PropName As String
    Public IsReadOnly As Boolean
    Public IsCustom As Boolean
    Public Sub New(k As String, h As String, s As String, p As String, ro As Boolean, cus As Boolean)
        Key = k
        Header = h
        SetName = s
        PropName = p
        IsReadOnly = ro
        IsCustom = cus
    End Sub
End Class

Class RowInfo
    Public Doc As Inventor.Document
    Public FullName As String
    Public DocType As String
    Public IsLib As Boolean
    Public IsRO As Boolean
    Public Level As Integer
    Public Seq As Integer
End Class

' ---------------------------------------------------------------------
Class PNEditorForm
    Inherits WF.Form

    Const SET_DT As String = "Design Tracking Properties"
    Const SET_SUM As String = "Inventor Summary Information"
    Const SET_DOC As String = "Inventor Document Summary Information"
    Const SET_CUS As String = "Inventor User Defined Properties"
    Const SM_GUID As String = "{9C464203-9BAE-11D3-8BAD-0060B0CE6BB4}"
    Const FIXED As Integer = 7

    Private inv As Inventor.Application
    Private asmDoc As Inventor.AssemblyDocument
    Private defs As New List(Of PropDef)
    Private visKeys As New HashSet(Of String)
    Private cusNames As New List(Of String)
    Private targetKeys As New HashSet(Of String)
    Private busy As Boolean = False
    Private cfgPath As String

    Private grid As WF.DataGridView
    Private txtFilter As WF.TextBox
    Private cmbType As WF.ComboBox
    Private txtFind As WF.TextBox
    Private txtRepl As WF.TextBox
    Private chkCase As WF.CheckBox
    Private chkWord As WF.CheckBox
    Private chkRegex As WF.CheckBox
    Private btnTargets As WF.Button
    Private lblTargets As WF.Label
    Private cmbScope As WF.ComboBox
    Private txtPrefix As WF.TextBox
    Private numDigits As WF.NumericUpDown
    Private chkOverwrite As WF.CheckBox
    Private lblCount As WF.Label
    Private chkSave As WF.CheckBox
    Private chkLib As WF.CheckBox
    Private chkBrowser As WF.CheckBox
    Private lblStatus As WF.Label
    Private txtLog As WF.TextBox
    Private btnCols As WF.Button

    ' ================= KHOI TAO =================
    Public Sub New(app As Inventor.Application)
        inv = app
        cfgPath = System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "iLogic_PNEditor.cfg")
        LoadCfg()
        InitDefs()
        BuildUI()
        BuildGridColumns()
        LoadData()
    End Sub

    Private Sub InitDefs()
        defs.Add(New PropDef("PartNumber", "Part Number", SET_DT, "Part Number", False, False))
        defs.Add(New PropDef("Description", "Description", SET_DT, "Description", False, False))
        defs.Add(New PropDef("StockNumber", "Stock Number", SET_DT, "Stock Number", False, False))
        defs.Add(New PropDef("Vendor", "Vendor", SET_DT, "Vendor", False, False))
        defs.Add(New PropDef("RevisionNumber", "Revision Number", SET_DT, "Revision Number", False, False))
        defs.Add(New PropDef("Material", "Material", SET_DT, "Material", False, False))
        defs.Add(New PropDef("Designer", "Designer", SET_DT, "Designer", False, False))
        defs.Add(New PropDef("Project", "Project", SET_DT, "Project", False, False))
        defs.Add(New PropDef("CostCenter", "Cost Center", SET_DT, "Cost Center", False, False))
        defs.Add(New PropDef("Title", "Title", SET_SUM, "Title", False, False))
        defs.Add(New PropDef("Subject", "Subject", SET_SUM, "Subject", False, False))
        defs.Add(New PropDef("Author", "Author", SET_SUM, "Author", False, False))
        defs.Add(New PropDef("Comments", "Comments", SET_SUM, "Comments", False, False))
        defs.Add(New PropDef("Keywords", "Keywords", SET_SUM, "Keywords", False, False))
        defs.Add(New PropDef("Manager", "Manager", SET_DOC, "Manager", False, False))
        defs.Add(New PropDef("Company", "Company", SET_DOC, "Company", False, False))
        defs.Add(New PropDef("Thickness", "Thickness (mm)", "", "", True, False))
        For Each nm As String In cusNames
            defs.Add(New PropDef("CUS:" & nm, nm & " (Custom)", SET_CUS, nm, False, True))
        Next
        targetKeys.Add("PartNumber")
    End Sub

    ' ================= CAU HINH CHE DO AN/HIEN COT =================
    Private Sub LoadCfg()
        Try
            If System.IO.File.Exists(cfgPath) Then
                For Each ln As String In System.IO.File.ReadAllLines(cfgPath)
                    If ln.StartsWith("VIS=") Then visKeys.Add(ln.Substring(4))
                    If ln.StartsWith("CUS=") Then cusNames.Add(ln.Substring(4))
                Next
            End If
        Catch
        End Try
        If visKeys.Count = 0 Then
            visKeys.Add("PartNumber")
            visKeys.Add("Description")
            visKeys.Add("Material")
        End If
    End Sub

    Private Sub SaveCfg()
        Try
            Dim lines As New List(Of String)
            For Each k As String In visKeys
                lines.Add("VIS=" & k)
            Next
            For Each n As String In cusNames
                lines.Add("CUS=" & n)
            Next
            System.IO.File.WriteAllLines(cfgPath, lines.ToArray())
        Catch
        End Try
    End Sub

    ' ================= GIAO DIEN =================
    Private Function MkLabel(parent As WF.Control, text As String, x As Integer, y As Integer) As WF.Label
        Dim l As New WF.Label()
        l.Text = text
        l.AutoSize = True
        l.Left = x
        l.Top = y + 5
        parent.Controls.Add(l)
        Return l
    End Function

    Private Function MkBtn(parent As WF.Control, text As String, x As Integer, y As Integer, w As Integer) As WF.Button
        Dim b As New WF.Button()
        b.Text = text
        b.Left = x
        b.Top = y
        b.Width = w
        b.Height = 26
        parent.Controls.Add(b)
        Return b
    End Function

    Private Function MkText(parent As WF.Control, x As Integer, y As Integer, w As Integer) As WF.TextBox
        Dim t As New WF.TextBox()
        t.Left = x
        t.Top = y + 2
        t.Width = w
        parent.Controls.Add(t)
        Return t
    End Function

    Private Function MkCheck(parent As WF.Control, text As String, x As Integer, y As Integer, w As Integer) As WF.CheckBox
        Dim c As New WF.CheckBox()
        c.Text = text
        c.Left = x
        c.Top = y + 3
        c.Width = w
        parent.Controls.Add(c)
        Return c
    End Function

    Private Function MkCombo(parent As WF.Control, x As Integer, y As Integer, w As Integer) As WF.ComboBox
        Dim c As New WF.ComboBox()
        c.DropDownStyle = WF.ComboBoxStyle.DropDownList
        c.Left = x
        c.Top = y + 2
        c.Width = w
        parent.Controls.Add(c)
        Return c
    End Function

    Private Function MkNum(parent As WF.Control, x As Integer, y As Integer, w As Integer, mn As Integer, mx As Integer, v As Integer) As WF.NumericUpDown
        Dim n As New WF.NumericUpDown()
        n.Minimum = mn
        n.Maximum = mx
        n.Value = v
        n.Left = x
        n.Top = y + 2
        n.Width = w
        parent.Controls.Add(n)
        Return n
    End Function

    Private Sub BuildUI()
        Me.Name = "PNEditorForm"
        Me.Text = "Sửa hàng loạt iProperty / Part Number (Find & Replace)"
        Me.Size = New DR.Size(1300, 800)
        Me.StartPosition = WF.FormStartPosition.CenterScreen
        Me.Font = New DR.Font("Segoe UI", 9)

        ' ---- Bang ----
        grid = New WF.DataGridView()
        grid.Dock = WF.DockStyle.Fill
        grid.AllowUserToAddRows = False
        grid.AllowUserToDeleteRows = False
        grid.AllowUserToResizeRows = False
        grid.RowHeadersVisible = False
        grid.BackgroundColor = DR.Color.White
        grid.SelectionMode = WF.DataGridViewSelectionMode.CellSelect
        grid.MultiSelect = True
        grid.ClipboardCopyMode = WF.DataGridViewClipboardCopyMode.EnableWithoutHeaderText
        grid.AutoSizeColumnsMode = WF.DataGridViewAutoSizeColumnsMode.None
        grid.EditMode = WF.DataGridViewEditMode.EditOnKeystrokeOrF2
        AddHandler grid.CellValueChanged, AddressOf OnCellChanged
        AddHandler grid.CurrentCellDirtyStateChanged, AddressOf OnDirty
        AddHandler grid.KeyDown, AddressOf OnGridKey
        AddHandler grid.CellDoubleClick, AddressOf OnCellDbl
        AddHandler grid.DataError, AddressOf OnDataError
        Me.Controls.Add(grid)

        ' ---- Phan duoi: nut Ap dung + nhat ky ----
        Dim pnlBottom As New WF.Panel()
        pnlBottom.Dock = WF.DockStyle.Bottom
        pnlBottom.Height = 175
        Me.Controls.Add(pnlBottom)

        txtLog = New WF.TextBox()
        txtLog.Multiline = True
        txtLog.ReadOnly = True
        txtLog.ScrollBars = WF.ScrollBars.Vertical
        txtLog.Dock = WF.DockStyle.Fill
        pnlBottom.Controls.Add(txtLog)

        Dim pnlBtns As New WF.Panel()
        pnlBtns.Dock = WF.DockStyle.Top
        pnlBtns.Height = 42
        pnlBottom.Controls.Add(pnlBtns)

        Dim btnApply As WF.Button = MkBtn(pnlBtns, "ÁP DỤNG VÀO FILE", 8, 7, 170)
        btnApply.Height = 30
        btnApply.Font = New DR.Font("Segoe UI", 9, DR.FontStyle.Bold)
        AddHandler btnApply.Click, AddressOf OnApply
        chkSave = MkCheck(pnlBtns, "Lưu file sau khi áp dụng", 195, 8, 190)
        chkLib = MkCheck(pnlBtns, "Cho phép sửa / đổi tên file thư viện", 390, 8, 270)
        chkBrowser = MkCheck(pnlBtns, "Đổi cả tên Browser theo Part Number", 670, 8, 260)
        lblStatus = MkLabel(pnlBtns, "", 940, 8)

        ' ---- Doi ten Part Number theo phan cap lap rap ----
        Dim gbQ As New WF.GroupBox()
        gbQ.Text = "Đổi tên Part Number theo phân cấp lắp ráp"
        gbQ.Dock = WF.DockStyle.Top
        gbQ.Height = 88
        Me.Controls.Add(gbQ)

        MkLabel(gbQ, "Prefix:", 10, 18)
        txtPrefix = MkText(gbQ, 58, 18, 150)
        MkLabel(gbQ, "Số chữ số hậu tố:", 222, 18)
        numDigits = MkNum(gbQ, 335, 18, 45, 1, 8, 2)
        chkOverwrite = MkCheck(gbQ, "Ghi mới hoàn toàn (bỏ qua mã hiện có)", 400, 18, 290)
        Dim btnPrev As WF.Button = MkBtn(gbQ, "Xem trước", 700, 18, 120)
        AddHandler btnPrev.Click, AddressOf OnPreviewRename
        lblCount = MkLabel(gbQ, "", 10, 52)
        MkLabel(gbQ, "Mã = Prefix + A/P/T + số (gốc = A00). Xem trước điền vào cột Part Number (tô vàng), rồi bấm ÁP DỤNG VÀO FILE.", 300, 52)

        ' ---- Tim & thay the ----
        Dim gbFR As New WF.GroupBox()
        gbFR.Text = "Tìm && Thay thế"
        gbFR.Dock = WF.DockStyle.Top
        gbFR.Height = 88
        Me.Controls.Add(gbFR)

        MkLabel(gbFR, "Tìm:", 10, 18)
        txtFind = MkText(gbFR, 50, 18, 260)
        MkLabel(gbFR, "Thay bằng:", 320, 18)
        txtRepl = MkText(gbFR, 392, 18, 260)
        chkCase = MkCheck(gbFR, "Phân biệt hoa/thường", 665, 18, 160)
        chkWord = MkCheck(gbFR, "Khớp nguyên từ", 830, 18, 120)
        chkRegex = MkCheck(gbFR, "Regex", 955, 18, 70)
        btnTargets = MkBtn(gbFR, "Cột áp dụng ▾", 10, 50, 115)
        AddHandler btnTargets.Click, AddressOf OnPickTargets
        lblTargets = MkLabel(gbFR, "", 132, 50)
        lblTargets.AutoSize = False
        lblTargets.Width = 300
        lblTargets.Height = 20
        MkLabel(gbFR, "Phạm vi:", 445, 50)
        cmbScope = MkCombo(gbFR, 500, 50, 210)
        cmbScope.Items.Add("Các hàng đã tick")
        cmbScope.Items.Add("Các hàng đang hiển thị (đã lọc)")
        cmbScope.Items.Add("Tất cả các hàng")
        cmbScope.SelectedIndex = 1
        Dim btnRep As WF.Button = MkBtn(gbFR, "Thay thế (xem trước)", 725, 50, 160)
        AddHandler btnRep.Click, AddressOf OnReplace
        Dim btnTM As WF.Button = MkBtn(gbFR, "Tick hàng có chứa", 895, 50, 140)
        AddHandler btnTM.Click, AddressOf OnTickMatch

        ' ---- Thanh cong cu tren cung ----
        Dim pnlTop As New WF.Panel()
        pnlTop.Dock = WF.DockStyle.Top
        pnlTop.Height = 40
        Me.Controls.Add(pnlTop)

        Dim btnReload As WF.Button = MkBtn(pnlTop, "⟳ Tải lại", 8, 7, 85)
        AddHandler btnReload.Click, AddressOf OnReload
        btnCols = MkBtn(pnlTop, "Cột hiển thị ▾", 100, 7, 120)
        AddHandler btnCols.Click, AddressOf OnPickCols
        Dim btnCus As WF.Button = MkBtn(pnlTop, "+ Cột Custom", 226, 7, 105)
        AddHandler btnCus.Click, AddressOf OnAddCustom
        MkLabel(pnlTop, "Lọc:", 345, 7)
        txtFilter = MkText(pnlTop, 378, 7, 200)
        AddHandler txtFilter.TextChanged, AddressOf OnFilterChanged
        MkLabel(pnlTop, "Loại:", 590, 7)
        cmbType = MkCombo(pnlTop, 628, 7, 120)
        cmbType.Items.Add("Tất cả")
        cmbType.Items.Add("Assembly")
        cmbType.Items.Add("Part")
        cmbType.Items.Add("Sheet Metal")
        cmbType.Items.Add("Thư viện")
        cmbType.SelectedIndex = 0
        AddHandler cmbType.SelectedIndexChanged, AddressOf OnFilterChanged
        Dim btnTick As WF.Button = MkBtn(pnlTop, "Tick hàng đang hiện", 762, 7, 140)
        AddHandler btnTick.Click, AddressOf OnTickAll
        Dim btnUntick As WF.Button = MkBtn(pnlTop, "Bỏ tick tất cả", 908, 7, 110)
        AddHandler btnUntick.Click, AddressOf OnUntickAll

        UpdateTargetLabel()
    End Sub

    Private Sub UpdateTargetLabel()
        Dim names As New List(Of String)
        For Each d As PropDef In defs
            If targetKeys.Contains(d.Key) Then names.Add(d.Header)
        Next
        If names.Count = 0 Then
            lblTargets.Text = "(chưa chọn cột nào)"
        Else
            lblTargets.Text = String.Join(", ", names.ToArray())
        End If
    End Sub

    ' ================= COT CUA BANG =================
    Private Sub BuildGridColumns()
        Dim cChk As New WF.DataGridViewCheckBoxColumn()
        cChk.Name = "colChk"
        cChk.HeaderText = "✓"
        cChk.Width = 34
        grid.Columns.Add(cChk)

        Dim cF As New WF.DataGridViewTextBoxColumn()
        cF.Name = "colFile"
        cF.HeaderText = "Tên file"
        cF.Width = 260
        cF.ReadOnly = True
        cF.DefaultCellStyle.BackColor = DR.Color.FromArgb(242, 242, 242)
        grid.Columns.Add(cF)

        Dim cK As New WF.DataGridViewTextBoxColumn()
        cK.Name = "colKind"
        cK.HeaderText = "Loại"
        cK.Width = 120
        cK.ReadOnly = True
        cK.DefaultCellStyle.BackColor = DR.Color.FromArgb(242, 242, 242)
        grid.Columns.Add(cK)

        Dim cL As New WF.DataGridViewTextBoxColumn()
        cL.Name = "colLevel"
        cL.HeaderText = "Bậc"
        cL.Width = 45
        cL.ReadOnly = True
        cL.DefaultCellStyle.BackColor = DR.Color.FromArgb(242, 242, 242)
        grid.Columns.Add(cL)

        Dim cQ As New WF.DataGridViewTextBoxColumn()
        cQ.Name = "colQty"
        cQ.HeaderText = "Số lượng"
        cQ.Width = 70
        cQ.ReadOnly = True
        cQ.DefaultCellStyle.BackColor = DR.Color.FromArgb(242, 242, 242)
        grid.Columns.Add(cQ)

        Dim cS As New WF.DataGridViewCheckBoxColumn()
        cS.Name = "colSkip"
        cS.HeaderText = "Bỏ qua"
        cS.Width = 55
        grid.Columns.Add(cS)

        Dim cT As New WF.DataGridViewTextBoxColumn()
        cT.Name = "colStatus"
        cT.HeaderText = "Trạng thái đổi tên"
        cT.Width = 150
        cT.ReadOnly = True
        cT.DefaultCellStyle.BackColor = DR.Color.FromArgb(242, 242, 242)
        grid.Columns.Add(cT)

        For Each d As PropDef In defs
            AddGridColumn(d)
        Next
    End Sub

    Private Sub AddGridColumn(d As PropDef)
        Dim c As New WF.DataGridViewTextBoxColumn()
        c.Name = d.Key
        c.HeaderText = d.Header
        c.Width = 170
        c.ReadOnly = d.IsReadOnly
        c.Visible = visKeys.Contains(d.Key)
        If d.IsReadOnly Then c.DefaultCellStyle.BackColor = DR.Color.FromArgb(242, 242, 242)
        grid.Columns.Add(c)
    End Sub

    ' ================= DOC DU LIEU =================
    Private Sub Walk(def As Inventor.AssemblyComponentDefinition, counts As Dictionary(Of String, Integer), order As List(Of String), docs As Dictionary(Of String, Inventor.Document), libs As HashSet(Of String))
        For Each occ As Inventor.ComponentOccurrence In def.Occurrences
            Try
                If occ.Suppressed Then Continue For
                Dim cd As Inventor.ComponentDefinition = occ.Definition
                If TypeOf cd Is Inventor.VirtualComponentDefinition Then Continue For
                Dim d As Inventor.Document = CType(cd.Document, Inventor.Document)
                Dim nm As String = d.FullDocumentName
                If counts.ContainsKey(nm) Then
                    counts(nm) = counts(nm) + 1
                Else
                    counts(nm) = 1
                    order.Add(nm)
                    docs(nm) = d
                    Try
                        If occ.ReferencedFileDescriptor.LibraryName <> "" Then libs.Add(nm)
                    Catch
                    End Try
                End If
                If TypeOf cd Is Inventor.AssemblyComponentDefinition Then
                    Walk(CType(cd, Inventor.AssemblyComponentDefinition), counts, order, docs, libs)
                End If
            Catch
            End Try
        Next
    End Sub

    ' Duyet theo bac: gom file theo bac lap rap nong nhat, cung bac theo thu tu trong Model browser
    Private Sub BuildLevels(top As Inventor.AssemblyDocument, levels As Dictionary(Of String, Integer), order As List(Of String))
        Dim topName As String = top.FullDocumentName
        levels(topName) = 0
        order.Add(topName)
        Dim cur As New List(Of Inventor.AssemblyDocument)
        cur.Add(top)
        Dim lv As Integer = 0
        While cur.Count > 0
            lv += 1
            Dim nxt As New List(Of Inventor.AssemblyDocument)
            For Each ad As Inventor.AssemblyDocument In cur
                For Each occ As Inventor.ComponentOccurrence In ad.ComponentDefinition.Occurrences
                    Try
                        If occ.Suppressed Then Continue For
                        Dim cd As Inventor.ComponentDefinition = occ.Definition
                        If TypeOf cd Is Inventor.VirtualComponentDefinition Then Continue For
                        Dim d As Inventor.Document = CType(cd.Document, Inventor.Document)
                        Dim nm As String = d.FullDocumentName
                        If levels.ContainsKey(nm) Then Continue For
                        levels(nm) = lv
                        order.Add(nm)
                        If d.DocumentType = Inventor.DocumentTypeEnum.kAssemblyDocumentObject Then
                            nxt.Add(CType(d, Inventor.AssemblyDocument))
                        End If
                    Catch
                    End Try
                Next
            Next
            cur = nxt
        End While
    End Sub

    Private Function ReadVal(d As Inventor.Document, def As PropDef) As String
        Try
            If def.Key = "Thickness" Then
                If d.SubType = SM_GUID Then
                    Dim smd As Inventor.SheetMetalComponentDefinition = CType(CType(d, Inventor.PartDocument).ComponentDefinition, Inventor.SheetMetalComponentDefinition)
                    Return Math.Round(CDbl(smd.Thickness.Value) * 10, 3).ToString(System.Globalization.CultureInfo.InvariantCulture)
                End If
                Return ""
            End If
            Dim ps As Inventor.PropertySet = d.PropertySets.Item(def.SetName)
            Dim p As Inventor.[Property] = ps.Item(def.PropName)
            If p.Value Is Nothing Then Return ""
            Return p.Value.ToString()
        Catch
            Return ""
        End Try
    End Function

    Private Sub LoadData()
        Dim ad As Inventor.Document = inv.ActiveDocument
        If ad Is Nothing OrElse ad.DocumentType <> Inventor.DocumentTypeEnum.kAssemblyDocumentObject Then
            WF.MessageBox.Show("Tài liệu đang hoạt động không phải Assembly. Hãy kích hoạt cửa sổ Assembly rồi bấm Tải lại.", "Sửa hàng loạt iProperty")
            Return
        End If
        busy = True
        Me.Cursor = WF.Cursors.WaitCursor
        grid.SuspendLayout()
        Try
            grid.Rows.Clear()
            asmDoc = CType(ad, Inventor.AssemblyDocument)
            Dim counts As New Dictionary(Of String, Integer)
            Dim order As New List(Of String)
            Dim docs As New Dictionary(Of String, Inventor.Document)
            Dim libs As New HashSet(Of String)
            Dim top As String = asmDoc.FullDocumentName
            counts(top) = 1
            docs(top) = asmDoc
            Dim dummy As New List(Of String)
            Walk(asmDoc.ComponentDefinition, counts, dummy, docs, libs)
            Dim levels As New Dictionary(Of String, Integer)
            BuildLevels(asmDoc, levels, order)
            Dim seq As Integer = 0
            Dim nA As Integer = 0
            Dim nP As Integer = 0
            Dim nT As Integer = 0
            Dim nL As Integer = 0

            For Each nm As String In order
                Dim d As Inventor.Document = docs(nm)
                Dim info As New RowInfo()
                info.Doc = d
                info.FullName = nm
                If d.DocumentType = Inventor.DocumentTypeEnum.kAssemblyDocumentObject Then
                    info.DocType = "Assembly"
                ElseIf d.SubType = SM_GUID Then
                    info.DocType = "Sheet Metal"
                Else
                    info.DocType = "Part"
                End If
                info.IsLib = libs.Contains(nm) OrElse nm.ToLower().Contains("content center files")
                Try
                    info.IsRO = (System.IO.File.GetAttributes(nm) And System.IO.FileAttributes.ReadOnly) = System.IO.FileAttributes.ReadOnly
                Catch
                End Try
                Dim kind As String = info.DocType
                If nm = top Then kind = "Assembly (gốc)"
                If info.IsLib Then kind = kind & " (Thư viện)"

                Dim vals(FIXED + defs.Count - 1) As Object
                Dim orig(defs.Count - 1) As String
                info.Level = levels(nm)
                info.Seq = seq
                seq += 1
                Select Case info.DocType
                    Case "Assembly"
                        nA += 1
                    Case "Sheet Metal"
                        nT += 1
                    Case Else
                        nP += 1
                End Select
                If info.IsLib Then nL += 1
                vals(0) = False
                vals(1) = System.IO.Path.GetFileName(nm)
                vals(2) = kind
                vals(3) = info.Level
                vals(4) = counts(nm)
                vals(5) = False
                vals(6) = ""
                For j As Integer = 0 To defs.Count - 1
                    orig(j) = ReadVal(d, defs(j))
                    vals(FIXED + j) = orig(j)
                Next
                Dim idx As Integer = grid.Rows.Add(vals)
                Dim row As WF.DataGridViewRow = grid.Rows(idx)
                row.Tag = info
                For j As Integer = 0 To defs.Count - 1
                    row.Cells(FIXED + j).Tag = orig(j)
                Next
                If info.IsLib OrElse info.IsRO Then row.Cells("colFile").Style.ForeColor = DR.Color.Gray
            Next
            lblCount.Text = "Assembly: " & nA & "  |  Part: " & nP & "  |  Sheet Metal: " & nT & "  |  Thư viện: " & nL
            Log("Đã tải " & order.Count & " file từ " & System.IO.Path.GetFileName(top))
        Catch ex As Exception
            WF.MessageBox.Show("Lỗi khi đọc assembly: " & ex.Message)
        End Try
        grid.ResumeLayout()
        busy = False
        Me.Cursor = WF.Cursors.Default
        RefreshStyles()
        ApplyFilter()
    End Sub

    ' ================= TIEN ICH =================
    Private Function CellStr(c As WF.DataGridViewCell) As String
        If c.Value Is Nothing Then Return ""
        Return c.Value.ToString()
    End Function

    Private Sub Log(msg As String)
        txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") & "  " & msg & vbCrLf)
    End Sub

    Private Function IsTicked(r As WF.DataGridViewRow) As Boolean
        Dim v As Object = r.Cells("colChk").Value
        If v Is Nothing Then Return False
        Return CBool(v)
    End Function

    Private Function ScopeRows() As List(Of WF.DataGridViewRow)
        Dim res As New List(Of WF.DataGridViewRow)
        For Each r As WF.DataGridViewRow In grid.Rows
            Select Case cmbScope.SelectedIndex
                Case 0
                    If IsTicked(r) Then res.Add(r)
                Case 1
                    If r.Visible Then res.Add(r)
                Case Else
                    res.Add(r)
            End Select
        Next
        Return res
    End Function

    Private Function CountChanges() As Integer
        Dim n As Integer = 0
        For Each r As WF.DataGridViewRow In grid.Rows
            For j As Integer = FIXED To grid.Columns.Count - 1
                Dim c As WF.DataGridViewCell = r.Cells(j)
                If c.ReadOnly Then Continue For
                Dim orig As String = ""
                If c.Tag IsNot Nothing Then orig = CStr(c.Tag)
                If CellStr(c) <> orig Then n += 1
            Next
        Next
        Return n
    End Function

    Private Sub RefreshStyles()
        If grid.Columns.Count <= FIXED Then Return
        Dim cnt As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        For Each r As WF.DataGridViewRow In grid.Rows
            Dim v As String = CellStr(r.Cells("PartNumber")).Trim()
            If v <> "" Then
                If cnt.ContainsKey(v) Then
                    cnt(v) = cnt(v) + 1
                Else
                    cnt(v) = 1
                End If
            End If
        Next
        Dim changes As Integer = 0
        Dim dups As Integer = 0
        For Each r As WF.DataGridViewRow In grid.Rows
            For j As Integer = FIXED To grid.Columns.Count - 1
                Dim c As WF.DataGridViewCell = r.Cells(j)
                If c.ReadOnly Then Continue For
                Dim cur As String = CellStr(c)
                Dim orig As String = ""
                If c.Tag IsNot Nothing Then orig = CStr(c.Tag)
                If cur <> orig Then
                    c.Style.BackColor = DR.Color.FromArgb(255, 235, 156)
                    changes += 1
                Else
                    c.Style.BackColor = DR.Color.Empty
                End If
                If c.OwningColumn.Name = "PartNumber" Then
                    Dim v As String = cur.Trim()
                    If v <> "" AndAlso cnt(v) > 1 Then
                        c.Style.ForeColor = DR.Color.Red
                        dups += 1
                    Else
                        c.Style.ForeColor = DR.Color.Empty
                    End If
                End If
            Next
        Next
        Dim s As String = changes & " ô đã sửa chờ áp dụng"
        If dups > 0 Then s = s & "   |   CẢNH BÁO: " & dups & " ô Part Number bị trùng (chữ đỏ)"
        lblStatus.Text = s
    End Sub

    Private Sub SetColVisible(key As String, vis As Boolean)
        grid.Columns(key).Visible = vis
        If vis Then
            visKeys.Add(key)
        Else
            visKeys.Remove(key)
        End If
        SaveCfg()
    End Sub

    ' ================= SU KIEN BANG =================
    Private Sub OnCellChanged(sender As Object, e As WF.DataGridViewCellEventArgs)
        If busy Then Return
        If e.RowIndex < 0 Then Return
        RefreshStyles()
    End Sub

    Private Sub OnDirty(sender As Object, e As EventArgs)
        If grid.CurrentCell Is Nothing Then Return
        Dim cn As String = grid.CurrentCell.OwningColumn.Name
        If (cn = "colChk" OrElse cn = "colSkip") AndAlso grid.IsCurrentCellDirty Then
            grid.CommitEdit(WF.DataGridViewDataErrorContexts.Commit)
        End If
    End Sub

    Private Sub OnDataError(sender As Object, e As WF.DataGridViewDataErrorEventArgs)
        e.ThrowException = False
    End Sub

    Private Sub OnCellDbl(sender As Object, e As WF.DataGridViewCellEventArgs)
        If e.RowIndex < 0 OrElse e.ColumnIndex <> 1 Then Return
        Dim info As RowInfo = CType(grid.Rows(e.RowIndex).Tag, RowInfo)
        Try
            asmDoc.SelectSet.Clear()
            If info.FullName = asmDoc.FullDocumentName Then Return
            Dim occs As Inventor.ComponentOccurrencesEnumerator = asmDoc.ComponentDefinition.Occurrences.AllReferencedOccurrences(info.Doc)
            If occs.Count > 0 Then asmDoc.SelectSet.Select(occs.Item(1))
        Catch ex As Exception
            Log("Không chọn được trong mô hình: " & ex.Message)
        End Try
    End Sub

    Private Sub OnGridKey(sender As Object, e As WF.KeyEventArgs)
        If grid.IsCurrentCellInEditMode Then Return
        If e.Control AndAlso e.KeyCode = WF.Keys.V Then
            PasteClip()
            e.Handled = True
        ElseIf e.Control AndAlso e.KeyCode = WF.Keys.D Then
            FillDown()
            e.Handled = True
        ElseIf e.KeyCode = WF.Keys.Delete Then
            busy = True
            For Each c As WF.DataGridViewCell In grid.SelectedCells
                SetIfEditable(c, "")
            Next
            busy = False
            RefreshStyles()
            e.Handled = True
        End If
    End Sub

    Private Sub SetIfEditable(c As WF.DataGridViewCell, v As String)
        If c.ColumnIndex < FIXED OrElse c.ReadOnly Then Return
        c.Value = v
    End Sub

    Private Sub PasteClip()
        Dim txt As String = WF.Clipboard.GetText()
        If txt = "" OrElse grid.SelectedCells.Count = 0 Then Return
        grid.EndEdit()
        txt = txt.Replace(vbCrLf, vbLf).TrimEnd(ChrW(10))
        Dim data As New List(Of String())
        For Each ln As String In txt.Split(ChrW(10))
            data.Add(ln.Split(ChrW(9)))
        Next
        busy = True
        If data.Count = 1 AndAlso data(0).Length = 1 AndAlso grid.SelectedCells.Count > 1 Then
            For Each c As WF.DataGridViewCell In grid.SelectedCells
                SetIfEditable(c, data(0)(0))
            Next
        Else
            Dim visCols As New List(Of WF.DataGridViewColumn)
            For Each col As WF.DataGridViewColumn In grid.Columns
                If col.Visible Then visCols.Add(col)
            Next
            visCols.Sort(Function(a, b) a.DisplayIndex.CompareTo(b.DisplayIndex))
            Dim visRows As New List(Of WF.DataGridViewRow)
            For Each r As WF.DataGridViewRow In grid.Rows
                If r.Visible Then visRows.Add(r)
            Next
            Dim minRow As Integer = Integer.MaxValue
            Dim minDisp As Integer = Integer.MaxValue
            For Each c As WF.DataGridViewCell In grid.SelectedCells
                If c.RowIndex < minRow Then minRow = c.RowIndex
                If c.OwningColumn.DisplayIndex < minDisp Then minDisp = c.OwningColumn.DisplayIndex
            Next
            Dim r0 As Integer = -1
            For i As Integer = 0 To visRows.Count - 1
                If visRows(i).Index = minRow Then r0 = i
            Next
            Dim c0 As Integer = -1
            For i As Integer = 0 To visCols.Count - 1
                If visCols(i).DisplayIndex = minDisp Then c0 = i
            Next
            If r0 >= 0 AndAlso c0 >= 0 Then
                For i As Integer = 0 To data.Count - 1
                    If r0 + i >= visRows.Count Then Exit For
                    For j As Integer = 0 To data(i).Length - 1
                        If c0 + j >= visCols.Count Then Exit For
                        SetIfEditable(visRows(r0 + i).Cells(visCols(c0 + j).Index), data(i)(j))
                    Next
                Next
            End If
        End If
        busy = False
        RefreshStyles()
    End Sub

    Private Sub FillDown()
        Dim byCol As New Dictionary(Of Integer, List(Of WF.DataGridViewCell))
        For Each c As WF.DataGridViewCell In grid.SelectedCells
            If Not byCol.ContainsKey(c.ColumnIndex) Then byCol(c.ColumnIndex) = New List(Of WF.DataGridViewCell)
            byCol(c.ColumnIndex).Add(c)
        Next
        busy = True
        For Each kv As KeyValuePair(Of Integer, List(Of WF.DataGridViewCell)) In byCol
            Dim lst As List(Of WF.DataGridViewCell) = kv.Value
            lst.Sort(Function(a, b) a.RowIndex.CompareTo(b.RowIndex))
            If lst.Count < 2 Then Continue For
            Dim v As String = CellStr(lst(0))
            For i As Integer = 1 To lst.Count - 1
                SetIfEditable(lst(i), v)
            Next
        Next
        busy = False
        RefreshStyles()
    End Sub

    ' ================= THANH CONG CU =================
    Private Sub OnReload(sender As Object, e As EventArgs)
        If CountChanges() > 0 Then
            If WF.MessageBox.Show("Còn " & CountChanges() & " ô đã sửa chưa áp dụng. Tải lại sẽ mất các thay đổi này. Tiếp tục?", "Tải lại", WF.MessageBoxButtons.YesNo) <> WF.DialogResult.Yes Then Return
        End If
        LoadData()
    End Sub

    Private Sub OnFilterChanged(sender As Object, e As EventArgs)
        ApplyFilter()
    End Sub

    Private Sub ApplyFilter()
        If busy Then Return
        grid.EndEdit()
        grid.CurrentCell = Nothing
        Dim t As String = txtFilter.Text.Trim().ToLower()
        Dim ty As String = cmbType.SelectedItem.ToString()
        For Each r As WF.DataGridViewRow In grid.Rows
            Dim info As RowInfo = CType(r.Tag, RowInfo)
            Dim ok As Boolean = True
            Select Case ty
                Case "Assembly", "Part", "Sheet Metal"
                    ok = (info.DocType = ty)
                Case "Thư viện"
                    ok = info.IsLib
            End Select
            If ok AndAlso t <> "" Then
                ok = False
                For Each c As WF.DataGridViewCell In r.Cells
                    If c.ColumnIndex > 0 AndAlso TypeOf c.Value Is String AndAlso c.OwningColumn.Visible Then
                        If CellStr(c).ToLower().Contains(t) Then
                            ok = True
                            Exit For
                        End If
                    End If
                Next
            End If
            r.Visible = ok
        Next
    End Sub

    Private Sub OnTickAll(sender As Object, e As EventArgs)
        grid.EndEdit()
        For Each r As WF.DataGridViewRow In grid.Rows
            If r.Visible Then r.Cells("colChk").Value = True
        Next
    End Sub

    Private Sub OnUntickAll(sender As Object, e As EventArgs)
        grid.EndEdit()
        For Each r As WF.DataGridViewRow In grid.Rows
            r.Cells("colChk").Value = False
        Next
    End Sub

    Private Sub KeepMenuOpen(sender As Object, ev As WF.ToolStripDropDownClosingEventArgs)
        If ev.CloseReason = WF.ToolStripDropDownCloseReason.ItemClicked Then ev.Cancel = True
    End Sub

    Private Sub OnPickCols(sender As Object, e As EventArgs)
        Dim m As New WF.ContextMenuStrip()
        AddHandler m.Closing, AddressOf KeepMenuOpen
        For Each d As PropDef In defs
            Dim it As New WF.ToolStripMenuItem(d.Header)
            it.CheckOnClick = True
            it.Checked = visKeys.Contains(d.Key)
            it.Tag = d.Key
            AddHandler it.Click, AddressOf OnColItem
            m.Items.Add(it)
        Next
        m.Show(btnCols, 0, btnCols.Height)
    End Sub

    Private Sub OnColItem(sender As Object, e As EventArgs)
        Dim it As WF.ToolStripMenuItem = CType(sender, WF.ToolStripMenuItem)
        SetColVisible(CStr(it.Tag), it.Checked)
    End Sub

    Private Sub OnPickTargets(sender As Object, e As EventArgs)
        Dim m As New WF.ContextMenuStrip()
        For Each d As PropDef In defs
            If d.IsReadOnly Then Continue For
            Dim it As New WF.ToolStripMenuItem(d.Header)
            it.CheckOnClick = False
            it.Checked = targetKeys.Contains(d.Key)
            it.Tag = d.Key
            AddHandler it.Click, AddressOf OnTargetItem
            m.Items.Add(it)
        Next
        m.Show(btnTargets, 0, btnTargets.Height)
    End Sub

    Private Sub OnTargetItem(sender As Object, e As EventArgs)
        Dim it As WF.ToolStripMenuItem = CType(sender, WF.ToolStripMenuItem)
        Dim k As String = CStr(it.Tag)
        targetKeys.Clear()
        targetKeys.Add(k)
        SetColVisible(k, True)
        UpdateTargetLabel()
    End Sub

    Private Sub OnAddCustom(sender As Object, e As EventArgs)
        Dim nm As String = Microsoft.VisualBasic.Interaction.InputBox("Nhập tên Custom iProperty (đúng như trong iProperties > Custom):", "Thêm cột Custom").Trim()
        If nm = "" Then Return
        For Each d0 As PropDef In defs
            If d0.Key = "CUS:" & nm Then
                WF.MessageBox.Show("Cột này đã có.")
                Return
            End If
        Next
        Dim d As New PropDef("CUS:" & nm, nm & " (Custom)", SET_CUS, nm, False, True)
        defs.Add(d)
        cusNames.Add(nm)
        visKeys.Add(d.Key)
        AddGridColumn(d)
        busy = True
        For Each r As WF.DataGridViewRow In grid.Rows
            Dim info As RowInfo = CType(r.Tag, RowInfo)
            Dim v As String = ReadVal(info.Doc, d)
            r.Cells(d.Key).Value = v
            r.Cells(d.Key).Tag = v
        Next
        busy = False
        SaveCfg()
        RefreshStyles()
    End Sub

    ' ================= TIM & THAY THE =================
    Private Function BuildRegex() As Regex
        Dim pat As String = txtFind.Text
        If Not chkRegex.Checked Then pat = Regex.Escape(pat)
        If chkWord.Checked Then pat = "(?<![\p{L}\p{N}_])(?:" & pat & ")(?![\p{L}\p{N}_])"
        Dim opt As RegexOptions = RegexOptions.None
        If Not chkCase.Checked Then opt = RegexOptions.IgnoreCase
        Try
            Return New Regex(pat, opt)
        Catch ex As ArgumentException
            WF.MessageBox.Show("Biểu thức tìm kiếm không hợp lệ: " & ex.Message)
            Return Nothing
        End Try
    End Function

    Private Function CheckTargets() As Boolean
        If targetKeys.Count = 0 Then
            WF.MessageBox.Show("Hãy chọn ít nhất một cột áp dụng (nút 'Cột áp dụng').")
            Return False
        End If
        Return True
    End Function

    Private Sub OnReplace(sender As Object, e As EventArgs)
        grid.EndEdit()
        If Not CheckTargets() Then Return
        If txtFind.Text = "" Then
            WF.MessageBox.Show("Nhập nội dung cần tìm.")
            Return
        End If
        Dim rx As Regex = BuildRegex()
        If rx Is Nothing Then Return
        Dim rep As String = txtRepl.Text
        If Not chkRegex.Checked Then rep = rep.Replace("$", "$$")
        Dim n As Integer = 0
        Dim scanned As Integer = 0
        Dim empties As Integer = 0
        Dim colName As String = ""
        busy = True
        For Each r As WF.DataGridViewRow In ScopeRows()
            For Each k As String In targetKeys
                Dim c As WF.DataGridViewCell = r.Cells(k)
                If c.ReadOnly Then Continue For
                colName = c.OwningColumn.HeaderText
                scanned += 1
                Dim s As String = CellStr(c)
                If s = "" Then empties += 1
                Dim ns As String = rx.Replace(s, rep)
                If ns <> s Then
                    c.Value = ns
                    n += 1
                End If
            Next
        Next
        busy = False
        RefreshStyles()
        Log("Thay thế (xem trước) cột [" & colName & "]: quét " & scanned & " ô, " & empties & " ô trống, " & n & " ô được đổi. Bấm 'ÁP DỤNG VÀO FILE' để ghi.")
        If scanned = 0 Then
            Log("  → Không có hàng nào trong phạm vi. Kiểm tra ô 'Phạm vi' (hàng đã tick / đang hiển thị / tất cả).")
        ElseIf empties = scanned Then
            Log("  → Cột [" & colName & "] đang TRỐNG ở tất cả hàng nên không có gì để thay. Hãy chọn cột khác ở 'Cột áp dụng', hoặc dùng 'Đổi tên Part Number' để điền mã.")
        ElseIf n = 0 Then
            Log("  → Không ô nào chứa '" & txtFind.Text & "'. Kiểm tra lại nội dung tìm, 'Phân biệt hoa/thường', 'Khớp nguyên từ', 'Regex'.")
        End If
    End Sub

    Private Sub OnTickMatch(sender As Object, e As EventArgs)
        grid.EndEdit()
        If Not CheckTargets() Then Return
        If txtFind.Text = "" Then Return
        Dim rx As Regex = BuildRegex()
        If rx Is Nothing Then Return
        Dim n As Integer = 0
        For Each r As WF.DataGridViewRow In grid.Rows
            If Not r.Visible Then Continue For
            Dim hit As Boolean = False
            For Each k As String In targetKeys
                If rx.IsMatch(CellStr(r.Cells(k))) Then hit = True
            Next
            r.Cells("colChk").Value = hit
            If hit Then n += 1
        Next
        Log("Đã tick " & n & " hàng có chứa nội dung tìm.")
    End Sub

    ' ================= DOI TEN PART NUMBER THEO PHAN CAP =================
    Private Function CodeOf(prefix As String, letter As String, n As Integer, digits As Integer) As String
        Return prefix & letter & n.ToString("D" & digits)
    End Function

    Private Function IsSkip(r As WF.DataGridViewRow) As Boolean
        Dim v As Object = r.Cells("colSkip").Value
        If v Is Nothing Then Return False
        Return CBool(v)
    End Function

    Private Sub OnPreviewRename(sender As Object, e As EventArgs)
        grid.EndEdit()
        Dim prefix As String = txtPrefix.Text.Trim()
        If prefix = "" Then
            WF.MessageBox.Show("Hãy nhập Prefix trước khi xem trước.")
            Return
        End If
        Dim digits As Integer = CInt(numDigits.Value)
        Dim stdRx As New Regex("^" & Regex.Escape(prefix) & "[APT]\d+$", RegexOptions.IgnoreCase)

        ' Sap xep tat ca cac hang theo bac roi theo thu tu duyet trong Model browser
        Dim rows As New List(Of WF.DataGridViewRow)
        For Each r As WF.DataGridViewRow In grid.Rows
            rows.Add(r)
        Next
        rows.Sort(Function(a, b)
                      Dim ia As RowInfo = CType(a.Tag, RowInfo)
                      Dim ib As RowInfo = CType(b.Tag, RowInfo)
                      If ia.Level <> ib.Level Then Return ia.Level.CompareTo(ib.Level)
                      Return ia.Seq.CompareTo(ib.Seq)
                  End Function)

        ' Phan loai: hang nao giu nguyen, hang nao se duoc doi
        Dim status As New Dictionary(Of WF.DataGridViewRow, String)
        Dim used As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim todo As New List(Of WF.DataGridViewRow)
        For Each r As WF.DataGridViewRow In rows
            Dim info As RowInfo = CType(r.Tag, RowInfo)
            Dim cur As String = CellStr(r.Cells("PartNumber")).Trim()
            Dim why As String = ""
            If IsSkip(r) Then
                why = "Giữ (Bỏ qua)"
            ElseIf info.IsLib AndAlso Not chkLib.Checked Then
                why = "Giữ (file thư viện)"
            ElseIf info.IsRO Then
                why = "Giữ (file chỉ đọc)"
            ElseIf Not chkOverwrite.Checked AndAlso stdRx.IsMatch(cur) Then
                why = "Giữ (đã đúng chuẩn)"
            End If
            If why <> "" Then
                status(r) = why
                If cur <> "" Then used.Add(cur)
            Else
                todo.Add(r)
            End If
        Next

        ' Danh ma moi: moi chu cai dem rieng, file goc = A00
        Dim cA As Integer = 0
        Dim cP As Integer = 0
        Dim cT As Integer = 0
        Dim changed As Integer = 0
        busy = True
        For Each r As WF.DataGridViewRow In todo
            Dim info As RowInfo = CType(r.Tag, RowInfo)
            Dim code As String = ""
            If info.Level = 0 Then
                code = CodeOf(prefix, "A", 0, digits)
            ElseIf info.DocType = "Assembly" Then
                Do
                    cA += 1
                    code = CodeOf(prefix, "A", cA, digits)
                Loop While used.Contains(code)
            ElseIf info.DocType = "Sheet Metal" Then
                Do
                    cT += 1
                    code = CodeOf(prefix, "T", cT, digits)
                Loop While used.Contains(code)
            Else
                Do
                    cP += 1
                    code = CodeOf(prefix, "P", cP, digits)
                Loop While used.Contains(code)
            End If
            used.Add(code)
            Dim c As WF.DataGridViewCell = r.Cells("PartNumber")
            If CellStr(c) <> code Then
                c.Value = code
                changed += 1
                status(r) = "Đổi → " & code
            Else
                status(r) = "Không đổi (đã đúng)"
            End If
        Next
        For Each kv As KeyValuePair(Of WF.DataGridViewRow, String) In status
            kv.Key.Cells("colStatus").Value = kv.Value
        Next
        busy = False
        SetColVisible("PartNumber", True)
        RefreshStyles()
        Log("Xem trước đổi tên: " & changed & " ô Part Number được đổi, " & (rows.Count - todo.Count) & " hàng giữ nguyên. Kiểm tra rồi bấm 'ÁP DỤNG VÀO FILE'.")
    End Sub

    ' ================= AP DUNG VAO FILE =================
    Private Sub SetProp(d As Inventor.Document, def As PropDef, v As String)
        Dim ps As Inventor.PropertySet = d.PropertySets.Item(def.SetName)
        Dim p As Inventor.[Property] = Nothing
        Try
            p = ps.Item(def.PropName)
        Catch
            p = Nothing
        End Try
        If p Is Nothing Then
            If def.IsCustom Then
                ps.Add(v, def.PropName)
                Return
            End If
            Throw New Exception("Không tìm thấy iProperty '" & def.PropName & "'")
        End If
        If def.Key = "Material" AndAlso d.DocumentType = Inventor.DocumentTypeEnum.kPartDocumentObject Then
            Try
                p.Value = v
            Catch
                Dim cdef As Object = CType(d, Inventor.PartDocument).ComponentDefinition
                Dim mats As Object = CType(d, Inventor.PartDocument).Materials
                cdef.Material = mats.Item(v)
            End Try
            Return
        End If
        p.Value = v
    End Sub

    Private Sub OnApply(sender As Object, e As EventArgs)
        grid.EndEdit()
        Dim total As Integer = CountChanges()
        If total = 0 AndAlso Not chkBrowser.Checked Then
            WF.MessageBox.Show("Không có thay đổi nào để áp dụng.")
            Return
        End If
        Dim msg As String = "Ghi " & total & " thay đổi vào iProperty của các file?"
        If chkBrowser.Checked Then msg = msg & vbCrLf & "Đồng thời đổi tên Browser (occurrence) theo Part Number."
        If WF.MessageBox.Show(msg, "Áp dụng", WF.MessageBoxButtons.YesNo) <> WF.DialogResult.Yes Then Return

        Me.Cursor = WF.Cursors.WaitCursor
        busy = True
        Dim ok As Integer = 0
        Dim fail As Integer = 0
        Dim skip As Integer = 0
        For Each r As WF.DataGridViewRow In grid.Rows
            Dim info As RowInfo = CType(r.Tag, RowInfo)
            Dim changedCells As New List(Of WF.DataGridViewCell)
            For j As Integer = FIXED To grid.Columns.Count - 1
                Dim c As WF.DataGridViewCell = r.Cells(j)
                If c.ReadOnly Then Continue For
                Dim orig As String = ""
                If c.Tag IsNot Nothing Then orig = CStr(c.Tag)
                If CellStr(c) <> orig Then changedCells.Add(c)
            Next
            If changedCells.Count = 0 Then Continue For
            Dim fname As String = System.IO.Path.GetFileName(info.FullName)
            If info.IsLib AndAlso Not chkLib.Checked Then
                Log("BỎ QUA (file thư viện): " & fname)
                skip += changedCells.Count
                Continue For
            End If
            If info.IsRO Then
                Log("BỎ QUA (file chỉ đọc): " & fname)
                skip += changedCells.Count
                Continue For
            End If
            Dim anyOk As Boolean = False
            For Each c As WF.DataGridViewCell In changedCells
                Dim d As PropDef = Nothing
                For Each x As PropDef In defs
                    If x.Key = c.OwningColumn.Name Then d = x
                Next
                Dim oldV As String = CStr(c.Tag)
                Dim newV As String = CellStr(c)
                Try
                    SetProp(info.Doc, d, newV)
                    c.Tag = newV
                    ok += 1
                    anyOk = True
                    Log("OK   " & fname & "  [" & d.Header & "]  '" & oldV & "' → '" & newV & "'")
                Catch ex As Exception
                    fail += 1
                    Log("LỖI  " & fname & "  [" & d.Header & "]: " & ex.Message)
                End Try
            Next
            If anyOk AndAlso chkSave.Checked Then
                Try
                    info.Doc.Save()
                Catch ex As Exception
                    Log("LỖI lưu file " & fname & ": " & ex.Message)
                End Try
            End If
        Next
        If chkBrowser.Checked Then RenameBrowserNodes()
        Try
            asmDoc.Update()
        Catch
        End Try
        busy = False
        Me.Cursor = WF.Cursors.Default
        RefreshStyles()
        Log("XONG: " & ok & " ô đã ghi, " & fail & " lỗi, " & skip & " bỏ qua.")
    End Sub

    ' Doi ten occurrence trong cay Browser = Part Number (:1, :2, ...), lam trong tung assembly chua occurrence do
    Private Sub RenameBrowserNodes()
        Dim pnMap As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim skipFiles As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each r As WF.DataGridViewRow In grid.Rows
            Dim info As RowInfo = CType(r.Tag, RowInfo)
            Dim pn As String = CellStr(r.Cells("PartNumber")).Trim()
            If pn = "" Then
                skipFiles.Add(info.FullName)
            ElseIf info.IsLib AndAlso Not chkLib.Checked Then
                skipFiles.Add(info.FullName)
            Else
                pnMap(info.FullName) = pn
            End If
        Next
        Dim counters As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        Dim renamed As Integer = 0
        Dim failed As Integer = 0
        Dim kept As Integer = 0
        For Each r As WF.DataGridViewRow In grid.Rows
            Dim info As RowInfo = CType(r.Tag, RowInfo)
            If info.DocType <> "Assembly" Then Continue For
            Dim ad As Inventor.AssemblyDocument = CType(info.Doc, Inventor.AssemblyDocument)
            Dim aName As String = System.IO.Path.GetFileName(info.FullName)
            If info.IsRO Then
                Log("BỎ QUA đổi tên Browser (assembly chỉ đọc): " & aName)
                Continue For
            End If
            Dim anyRenamed As Boolean = False
            For Each occ As Inventor.ComponentOccurrence In ad.ComponentDefinition.Occurrences
                Try
                    Dim cd As Inventor.ComponentDefinition = occ.Definition
                    If TypeOf cd Is Inventor.VirtualComponentDefinition Then Continue For
                    Dim fn As String = CType(cd.Document, Inventor.Document).FullDocumentName
                    If Not pnMap.ContainsKey(fn) Then
                        kept += 1
                        Continue For
                    End If
                    Dim pn As String = pnMap(fn)
                    Dim n As Integer = 1
                    If counters.ContainsKey(aName & "|" & pn) Then n = counters(aName & "|" & pn) + 1
                    counters(aName & "|" & pn) = n
                    Dim newName As String = pn & ":" & n
                    If occ.Name = newName Then Continue For
                    Dim oldName As String = occ.Name
                    occ.Name = newName
                    renamed += 1
                    anyRenamed = True
                    Log("Browser  [" & aName & "]  '" & oldName & "' → '" & newName & "'")
                Catch ex As Exception
                    failed += 1
                    Log("LỖI đổi tên Browser trong " & aName & ": " & ex.Message)
                End Try
            Next
            If anyRenamed AndAlso chkSave.Checked Then
                Try
                    ad.Save()
                Catch ex As Exception
                    Log("LỖI lưu assembly " & aName & ": " & ex.Message)
                End Try
            End If
        Next
        Log("Tên Browser: " & renamed & " occurrence đã đổi, " & failed & " lỗi, " & kept & " giữ nguyên (Part Number trống hoặc file thư viện).")
        If renamed > 0 AndAlso Not chkSave.Checked Then Log("Nhớ LƯU các assembly (tên Browser lưu trong file assembly, không phải file chi tiết).")
    End Sub
End Class
