' ======================================================================
' KIỂM TRA LỖI THIẾT KẾ TRONG ASSEMBLY (va chạm, lệch lỗ, quét toàn Assembly)
' Loại rule : Text Rule (iLogic) - Inventor 2027 - chạy trong file Assembly (.iam)
' Hỗ trợ    : lỗ tròn, lỗ vuông/chữ nhật, slot, chữ nhật bo góc, hình khác
'
' CHỨC NĂNG
'   1. Va chạm toàn Assembly   : chọn A, kiểm tra va chạm A với mọi chi tiết khác.
'   2. Kiểm tra lệch lỗ A-B    : chọn A và B, ghép cặp lỗ và báo độ lệch.
'   3. Quét toàn Assembly (MỚI): thu thập lỗ của tất cả Part, gom các lỗ đồng trục
'      thuộc các Part KHÁC NHAU thành "nhóm" (= 1 vị trí bắt bulong), rồi thống kê:
'        - nhóm ĐẠT (lệch <= dung sai)  -> đếm số vị trí bulong, theo Ø và số lớp kẹp
'        - nhóm LỆCH (lệch > dung sai)  -> nghi lỗi thiết kế
'        - lỗ LẺ (không có lỗ đối ứng)  -> nghi thiếu lỗ
'
' TĂNG TỐC KHI PART CÓ NHIỀU LỖ
'   - "Phạm vi lệch tối đa": cặp lỗ có độ lệch ngang lớn hơn giá trị này bị BỎ QUA ngay,
'     không tính tiếp (không ghép, không gom nhóm).
'   - "Khoảng cách trục tối đa": cặp lỗ cách nhau dọc trục xa hơn giá trị này cũng bị bỏ qua.
'   - Lọc theo Ø (từ - đến), chỉ lỗ tròn, chỉ các Part đang chọn: loại lỗ từ lúc thu thập.
'   - Lỗ tròn đọc tâm trực tiếp từ hình học (không lấy mẫu); cạnh thẳng chỉ cần 1 đoạn.
'
' ĐÁNH DẤU LỖ LỆCH TRÊN INVENTOR (MỚI)
'   Sau khi quét / kiểm tra A-B, bảng kết quả hiện ngay trong Inventor (không khóa Inventor):
'     - Chọn một dòng -> chọn sẵn các chi tiết liên quan (bấm chuột phải > Isolate, hoặc nút Isolate trên bảng),
'       vẽ đồ họa tạm màu ĐỎ (vòng miệng lỗ, trục lỗ, mũi tên chỉ hướng lệch) và highlight đỏ mặt thành lỗ, rồi zoom tới lỗ.
'     - Dòng ĐẠT vẽ màu xanh lá, lỗ lẻ màu cam. Đồ họa là tạm, không ghi vào file Assembly; đóng bảng là mất.
' XUẤT KẾT QUẢ : hộp thoại tóm tắt + file log .txt + 2 file .csv (UTF-16 + Tab, mở bằng Excel không lỗi font).
'
' User Parameters (TÙY CHỌN - chỉ để đặt giá trị khởi tạo cho bảng; không tạo thì dùng mặc định):
'   Tol_Dongtam        mm       dung sai đồng tâm                     (mặc định 0.05)
'   Tol_Nghi           mm       phạm vi lệch tối đa                   (mặc định 3)
'   Dongtam_KhoangCach mm       khoảng cách tối đa dọc trục 2 lỗ      (mặc định 100)
'   Dongtam_GhiLog     Boolean  ghi file log .txt                     (mặc định True)
' ======================================================================

Sub Main()
    Dim st As New DlgState
    Dim oDoc As Inventor.AssemblyDocument = TryCast(ThisApplication.ActiveDocument, Inventor.AssemblyDocument)
    If oDoc Is Nothing Then
        ShowMsg("Rule này chỉ chạy trong file Assembly (.iam).", st.AppTitle, True)
        Return
    End If

    Try
        ' ---- giá trị khởi tạo từ User Parameters (nếu có) ----
        Dim oUP As Inventor.UserParameters = oDoc.ComponentDefinition.Parameters.UserParameters
        st.TolMM = ReadLengthMM(oUP, "Tol_Dongtam", st.TolMM)
        st.SuspectMM = ReadLengthMM(oUP, "Tol_Nghi", st.SuspectMM)
        st.GapMM = ReadLengthMM(oUP, "Dongtam_KhoangCach", st.GapMM)
        st.DoLog = ReadBool(oUP, "Dongtam_GhiLog", st.DoLog)
        If st.SuspectMM < st.TolMM Then st.SuspectMM = st.TolMM

        ' ---- nếu đã chọn sẵn đúng 2 chi tiết thì lấy luôn ----
        LoadSelection(oDoc, st)

        ' ---- vòng lặp: hiện bảng -> chạy -> hiện lại, đến khi bấm Đóng ----
        Do
            ShowMainDialog(oDoc, st)
            If st.ActionId = 1 Then
                RunCheck(oDoc, st)
            ElseIf st.ActionId = 2 Then
                RunClear(oDoc, st)
            ElseIf st.ActionId = 3 Then
                RunCollisionCheck(oDoc, st)
            ElseIf st.ActionId = 4 Then
                RunScanAll(oDoc, st)
            Else
                Exit Do
            End If
        Loop
    Catch ex As Exception
        ShowMsg("Lỗi khi chạy rule: " & ex.Message & vbCrLf & vbCrLf & ex.StackTrace, st.AppTitle, True)
    End Try
End Sub

' ======================================================================
' QUÉT TOÀN ASSEMBLY: gom nhóm lỗ đồng trục giữa các Part khác nhau
' ======================================================================
Sub RunScanAll(oDoc As Inventor.AssemblyDocument, st As DlgState)
    Dim sw As New System.Diagnostics.Stopwatch
    sw.Start()
    Try
        Dim angCos As Double = System.Math.Cos(st.AngleDeg * System.Math.PI / 180.0)
        Dim rangeCm As Double = st.SuspectMM / 10.0
        Dim gapCm As Double = st.GapMM / 10.0

        ' ---- 1. Danh sách Part cần quét ----
        Dim occs As New System.Collections.Generic.List(Of Inventor.ComponentOccurrence)
        If st.OnlySelected Then
            For Each o As Object In oDoc.SelectSet
                Dim sel As Inventor.ComponentOccurrence = TryCast(o, Inventor.ComponentOccurrence)
                If sel IsNot Nothing AndAlso CheckPart(sel, st.AppTitle, False) Then occs.Add(sel)
            Next
        Else
            For Each leaf As Inventor.ComponentOccurrence In oDoc.ComponentDefinition.Occurrences.AllLeafOccurrences
                If CheckPart(leaf, st.AppTitle, False) Then occs.Add(leaf)
            Next
        End If
        If occs.Count < 2 Then
            ShowMsg("Cần ít nhất 2 Part để quét. Nếu bật 'Chỉ các Part đang chọn' hãy chọn các Part trong Inventor trước.", st.AppTitle, True)
            Return
        End If

        ' ---- 2. Thu thập lỗ ----
        Dim all As New System.Collections.Generic.List(Of HoleInfo)
        For i As Integer = 0 To occs.Count - 1
            ThisApplication.StatusBarText = "Quét lỗ " & (i + 1) & "/" & occs.Count & ": " & occs(i).Name
            Dim partHoles As System.Collections.Generic.List(Of HoleInfo) = GroupHoles(CollectHoles(occs(i), st.DiaMinMM, st.DiaMaxMM, st.RoundOnly), angCos)
            all.AddRange(partHoles)
        Next
        Dim n As Integer = all.Count
        If n < 1 Then
            ThisApplication.StatusBarText = ""
            ShowMsg("Không tìm thấy lỗ nào thỏa bộ lọc trong " & occs.Count & " Part.", st.AppTitle, True)
            Return
        End If

        ' ---- 3. Ghép cặp (bỏ qua ngay cặp ngoài phạm vi) + Union-Find ----
        Dim parent(n - 1) As Integer
        For i As Integer = 0 To n - 1
            parent(i) = i
        Next
        Dim eI As New System.Collections.Generic.List(Of Integer)
        Dim eJ As New System.Collections.Generic.List(Of Integer)
        Dim eLat As New System.Collections.Generic.List(Of Double)
        Dim pairTested As Long = 0
        For i As Integer = 0 To n - 2
            If i Mod 50 = 0 Then ThisApplication.StatusBarText = "Ghép lỗ " & i & "/" & n & " ..."
            Dim hi As HoleInfo = all(i)
            For j As Integer = i + 1 To n - 1
                Dim hj As HoleInfo = all(j)
                If hi.OccName = hj.OccName Then Continue For                           ' chỉ tính lỗ ở các Part khác nhau
                If System.Math.Abs(hi.NX * hj.NX + hi.NY * hj.NY + hi.NZ * hj.NZ) < angCos Then Continue For   ' trục không song song
                pairTested += 1
                Dim lat As Double = Len3(AxisSeparation(hi, hj))
                If lat > rangeCm Then Continue For                                      ' lệch quá phạm vi -> bỏ qua
                If MinGap(hi, hj) > gapCm Then Continue For                             ' cách nhau quá xa dọc trục -> bỏ qua
                eI.Add(i)
                eJ.Add(j)
                eLat.Add(lat)
                Dim ri As Integer = UfFind(parent, i)
                Dim rj As Integer = UfFind(parent, j)
                If ri <> rj Then parent(ri) = rj
            Next
        Next

        ' ---- 4. Gom nhóm ----
        Dim groupMap As New System.Collections.Generic.Dictionary(Of Integer, HoleGroup)
        Dim allGroups As New System.Collections.Generic.List(Of HoleGroup)
        For i As Integer = 0 To n - 1
            Dim r As Integer = UfFind(parent, i)
            Dim g As HoleGroup = Nothing
            If Not groupMap.TryGetValue(r, g) Then
                g = New HoleGroup
                groupMap.Add(r, g)
                allGroups.Add(g)
            End If
            g.Members.Add(i)
        Next
        For e As Integer = 0 To eI.Count - 1
            Dim g2 As HoleGroup = groupMap(UfFind(parent, eI(e)))
            If eLat(e) > g2.MaxLat Then
                g2.MaxLat = eLat(e)
                g2.WorstI = eI(e)
                g2.WorstJ = eJ(e)
            End If
        Next

        Dim okList As New System.Collections.Generic.List(Of HoleGroup)
        Dim badList As New System.Collections.Generic.List(Of HoleGroup)
        Dim singles As New System.Collections.Generic.List(Of HoleGroup)
        Dim skipped As Integer = 0
        For Each g As HoleGroup In allGroups
            FinishGroup(g, all)
            If g.Members.Count = 1 Then
                singles.Add(g)
            ElseIf g.Members.Count >= st.MinHoles Then
                If g.MaxLat * 10.0 <= st.TolMM Then okList.Add(g) Else badList.Add(g)
            Else
                skipped += 1
            End If
        Next
        badList.Sort(Function(p As HoleGroup, q As HoleGroup) q.MaxLat.CompareTo(p.MaxLat))
        Dim gid As Integer = 0
        For Each g As HoleGroup In okList
            gid += 1
            g.Id = "G" & gid.ToString("000")
        Next
        For Each g As HoleGroup In badList
            gid += 1
            g.Id = "G" & gid.ToString("000")
        Next
        For Each g As HoleGroup In singles
            gid += 1
            g.Id = "G" & gid.ToString("000")
        Next

        ' ---- 5. Thống kê bulong theo Ø và số lớp ----
        Dim stats As New System.Collections.Generic.SortedDictionary(Of String, Integer)
        For Each g As HoleGroup In okList
            Dim key As String = DiaLabel(g) & " | " & g.PartCount & " lớp"
            If stats.ContainsKey(key) Then stats(key) = stats(key) + 1 Else stats.Add(key, 1)
        Next
        Dim mixedCount As Integer = 0
        For Each g As HoleGroup In okList
            If g.Mixed Then mixedCount += 1
        Next
        sw.Stop()
        ThisApplication.StatusBarText = ""

        ' ---- 6. Báo cáo ----
        Dim sb As New System.Text.StringBuilder
        sb.AppendLine("QUÉT LỖ ĐỒNG TÂM TOÀN ASSEMBLY")
        sb.AppendLine("Thời gian : " & System.DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss") & "  (xử lý " & Fmt(sw.Elapsed.TotalSeconds, "0.0") & " s)")
        sb.AppendLine("Assembly  : " & oDoc.DisplayName)
        sb.AppendLine("Số Part quét: " & occs.Count & " | Số lỗ: " & n & " | Cặp lỗ đã xét (cùng trục, khác Part): " & pairTested)
        sb.AppendLine("Dung sai đồng tâm: " & Fmt(st.TolMM, "0.###") & " mm | Phạm vi lệch tối đa: " & Fmt(st.SuspectMM, "0.###") & _
                      " mm | Khoảng cách trục tối đa: " & Fmt(st.GapMM, "0.###") & " mm | Số lỗ tối thiểu/nhóm: " & st.MinHoles)
        sb.AppendLine("Bộ lọc Ø: " & Fmt(st.DiaMinMM, "0.###") & " - " & IIf(st.DiaMaxMM > 0, Fmt(st.DiaMaxMM, "0.###"), "không giới hạn").ToString() & _
                      " mm | Chỉ lỗ tròn: " & IIf(st.RoundOnly, "có", "không").ToString())
        sb.AppendLine(New String("-"c, 100))
        sb.AppendLine("VỊ TRÍ BẮT BULONG (nhóm ĐẠT): " & okList.Count & "   (trong đó khác Ø giữa các lớp: " & mixedCount & ")")
        sb.AppendLine("NHÓM LỆCH (nghi lỗi thiết kế) : " & badList.Count)
        sb.AppendLine("LỖ LẺ (không có lỗ đối ứng)   : " & singles.Count)
        If skipped > 0 Then sb.AppendLine("Nhóm ít lỗ hơn yêu cầu (bỏ qua): " & skipped)
        sb.AppendLine(New String("-"c, 100))
        If stats.Count > 0 Then
            sb.AppendLine("THỐNG KÊ VỊ TRÍ BULONG THEO Ø (nhỏ nhất trong nhóm) VÀ SỐ LỚP KẸP:")
            For Each kv As System.Collections.Generic.KeyValuePair(Of String, Integer) In stats
                sb.AppendLine("  " & kv.Key & " : " & kv.Value & " vị trí")
            Next
            sb.AppendLine(New String("-"c, 100))
        End If
        If badList.Count > 0 Then
            sb.AppendLine("CÁC NHÓM LỆCH (sắp theo độ lệch giảm dần, mm):")
            For Each g As HoleGroup In badList
                sb.AppendLine("  [" & g.Id & " LỆCH " & Fmt(g.MaxLat * 10.0, "0.000") & "] tâm ~ " & GroupLocation(g) & " | " & GroupParts(g, all))
            Next
            sb.AppendLine(New String("-"c, 100))
        End If
        If okList.Count > 0 Then
            sb.AppendLine("CÁC VỊ TRÍ BULONG (nhóm ĐẠT, thứ tự dọc trục):")
            For Each g As HoleGroup In okList
                Dim note As String = ""
                If g.Mixed Then note = " | KHÁC Ø " & Fmt(g.MinDia, "0.###") & "-" & Fmt(g.MaxDia, "0.###")
                sb.AppendLine("  [" & g.Id & "] " & g.PartCount & " lớp | kẹp ~ " & Fmt(g.Thick, "0.0") & " mm | lệch " & Fmt(g.MaxLat * 10.0, "0.000") & _
                              " | tâm ~ " & GroupLocation(g) & note & " | " & GroupParts(g, all))
            Next
            sb.AppendLine(New String("-"c, 100))
        End If
        If singles.Count > 0 Then
            sb.AppendLine("LỖ LẺ (không có lỗ đối ứng trong phạm vi):")
            For Each g As HoleGroup In singles
                sb.AppendLine("  [" & g.Id & "] " & all(g.Members(0)).Desc & " @ " & GroupLocation(g))
            Next
        End If
        sb.AppendLine(New String("-"c, 100))
        sb.AppendLine("Ghi chú: 'kẹp' = khoảng cách giữa hai mặt lỗ ngoài cùng dọc trục (xấp xỉ, dùng để chọn chiều dài bulong). Lỗ cùng Part không ghép với nhau.")

        Dim logPath As String = ""
        If st.DoLog Then logPath = WriteTextFile(oDoc, "QuetLoDongTam_" & System.DateTime.Now.ToString("yyyyMMdd_HHmmss") & ".txt", sb.ToString())

        Dim csvPath1 As String = ""
        Dim csvPath2 As String = ""
        If st.DoCsv Then
            Dim stamp As String = System.DateTime.Now.ToString("yyyyMMdd_HHmmss")
            csvPath1 = WriteTextFile(oDoc, "QuetLo_ViTriBulong_" & stamp & ".csv", BuildGroupCsv(okList, badList, singles, all))
            csvPath2 = WriteTextFile(oDoc, "QuetLo_CapLo_" & stamp & ".csv", BuildPairCsv(okList, badList, all))
        End If

        Dim dlg As New System.Text.StringBuilder
        dlg.AppendLine("Quét " & occs.Count & " Part, " & n & " lỗ trong " & Fmt(sw.Elapsed.TotalSeconds, "0.0") & " s")
        dlg.AppendLine()
        dlg.AppendLine("Vị trí bulong (đạt): " & okList.Count & "   |   Nhóm LỆCH: " & badList.Count & "   |   Lỗ lẻ: " & singles.Count)
        If mixedCount > 0 Then dlg.AppendLine("Trong nhóm đạt có " & mixedCount & " nhóm khác Ø giữa các lớp (lỗ ren/giật cấp?).")
        If stats.Count > 0 Then
            dlg.AppendLine()
            Dim sh As Integer = 0
            For Each kv As System.Collections.Generic.KeyValuePair(Of String, Integer) In stats
                sh += 1
                If sh > 10 Then
                    dlg.AppendLine("... (xem file log)")
                    Exit For
                End If
                dlg.AppendLine("  " & kv.Key & ": " & kv.Value)
            Next
        End If
        If badList.Count > 0 Then
            dlg.AppendLine()
            dlg.AppendLine("Nhóm lệch nhiều nhất:")
            Dim shown As Integer = 0
            For Each g As HoleGroup In badList
                shown += 1
                If shown > 8 Then
                    dlg.AppendLine("... còn " & (badList.Count - 8) & " nhóm khác (xem file log).")
                    Exit For
                End If
                dlg.AppendLine(shown & ". lệch " & Fmt(g.MaxLat * 10.0, "0.000") & " mm @ " & GroupLocation(g))
            Next
        End If
        If logPath <> "" Then dlg.AppendLine(vbCrLf & "Log: " & logPath)
        If csvPath1 <> "" Then dlg.AppendLine("CSV: " & csvPath1 & vbCrLf & "         " & csvPath2)
        dlg.AppendLine(vbCrLf & "Bấm OK để mở bảng kết quả: chọn một dòng để đánh dấu đỏ lỗ lệch và chọn sẵn các chi tiết (dùng Isolate).")
        ShowMsg(dlg.ToString(), st.AppTitle, badList.Count > 0)
        ShowResultForm(oDoc, st, BuildGroupRows(badList, okList, singles, all))

    Catch ex As Exception
        ThisApplication.StatusBarText = ""
        ShowMsg("Lỗi khi quét toàn Assembly: " & ex.Message & vbCrLf & vbCrLf & ex.StackTrace, st.AppTitle, True)
    End Try
End Sub

Function UfFind(parent() As Integer, x As Integer) As Integer
    Dim r As Integer = x
    While parent(r) <> r
        r = parent(r)
    End While
    While parent(x) <> r
        Dim nx As Integer = parent(x)
        parent(x) = r
        x = nx
    End While
    Return r
End Function

' Tính thông số nhóm: sắp thành viên theo vị trí dọc trục, Ø, chiều dày kẹp, tâm trung bình (mm).
Sub FinishGroup(g As HoleGroup, all As System.Collections.Generic.List(Of HoleInfo))
    Dim first As HoleInfo = all(g.Members(0))
    Dim nx As Double = first.NX
    Dim ny As Double = first.NY
    Dim nz As Double = first.NZ
    Dim proj As New System.Collections.Generic.Dictionary(Of Integer, Double)
    Dim occSet As New System.Collections.Generic.HashSet(Of String)
    Dim sx As Double = 0
    Dim sy As Double = 0
    Dim sz As Double = 0
    Dim pmin As Double = Double.MaxValue
    Dim pmax As Double = Double.MinValue
    g.MinDia = 0
    g.MaxDia = 0
    For Each m As Integer In g.Members
        Dim h As HoleInfo = all(m)
        proj(m) = h.CX * nx + h.CY * ny + h.CZ * nz
        occSet.Add(h.OccName)
        sx += h.CX
        sy += h.CY
        sz += h.CZ
        For Each pt As Double() In h.AxialPts
            Dim pp As Double = pt(0) * nx + pt(1) * ny + pt(2) * nz
            If pp < pmin Then pmin = pp
            If pp > pmax Then pmax = pp
        Next
        If h.Diam > 0 Then
            If g.MinDia = 0 OrElse h.Diam < g.MinDia Then g.MinDia = h.Diam
            If h.Diam > g.MaxDia Then g.MaxDia = h.Diam
        End If
    Next
    g.PartCount = occSet.Count
    g.Thick = (pmax - pmin) * 10.0
    g.CX = sx / g.Members.Count * 10.0
    g.CY = sy / g.Members.Count * 10.0
    g.CZ = sz / g.Members.Count * 10.0
    g.Mixed = (g.MaxDia - g.MinDia) > 0.01
    g.Members.Sort(Function(p As Integer, q As Integer) proj(p).CompareTo(proj(q)))
End Sub

Function DiaLabel(g As HoleGroup) As String
    If g.MinDia > 0 Then Return "Ø" & Fmt(g.MinDia, "0.###")
    Return "Lỗ không tròn"
End Function

Function GroupLocation(g As HoleGroup) As String
    Return "X=" & Fmt(g.CX, "0.###") & ", Y=" & Fmt(g.CY, "0.###") & ", Z=" & Fmt(g.CZ, "0.###")
End Function

Function GroupParts(g As HoleGroup, all As System.Collections.Generic.List(Of HoleInfo)) As String
    Dim parts As New System.Collections.Generic.List(Of String)
    For Each m As Integer In g.Members
        parts.Add(all(m).Desc)
    Next
    Return System.String.Join("  ->  ", parts)
End Function

' ---- CSV: phân tách bằng Tab, ghi UTF-16 LE có BOM (Excel đọc đúng tiếng Việt, không phụ thuộc cài đặt vùng) ----
Function CsvCell(s As String) As String
    If s Is Nothing Then Return ""
    If s.IndexOfAny(New Char() {ChrW(9), """"c, ChrW(10), ChrW(13)}) >= 0 Then
        Return """" & s.Replace("""", """""") & """"
    End If
    Return s
End Function

Function BuildGroupCsv(okList As System.Collections.Generic.List(Of HoleGroup), badList As System.Collections.Generic.List(Of HoleGroup), singles As System.Collections.Generic.List(Of HoleGroup), all As System.Collections.Generic.List(Of HoleInfo)) As String
    Dim sb As New System.Text.StringBuilder
    sb.AppendLine("Nhóm" & vbTab & "Trạng thái" & vbTab & "Số lỗ" & vbTab & "Số Part" & vbTab & "Ø nhỏ nhất (mm)" & vbTab & "Ø lớn nhất (mm)" & vbTab & "Lệch lớn nhất (mm)" & vbTab & "Chiều dày kẹp (mm)" & vbTab & "X (mm)" & vbTab & "Y (mm)" & vbTab & "Z (mm)" & vbTab & "Ghi chú" & vbTab & "Các Part theo thứ tự dọc trục")
    For Each pass As Integer In New Integer() {0, 1, 2}
        Dim lst As System.Collections.Generic.List(Of HoleGroup) = okList
        Dim status As String = "Đạt"
        If pass = 1 Then
            lst = badList
            status = "Lệch"
        ElseIf pass = 2 Then
            lst = singles
            status = "Lỗ lẻ"
        End If
        For Each g As HoleGroup In lst
            Dim note As String = ""
            If g.Mixed Then note = "Khác Ø giữa các lớp"
            sb.AppendLine(CsvCell(g.Id) & vbTab & status & vbTab & g.Members.Count & vbTab & g.PartCount & vbTab & Fmt(g.MinDia, "0.###") & vbTab & Fmt(g.MaxDia, "0.###") & vbTab & _
                          Fmt(g.MaxLat * 10.0, "0.000") & vbTab & Fmt(g.Thick, "0.0") & vbTab & Fmt(g.CX, "0.###") & vbTab & Fmt(g.CY, "0.###") & vbTab & Fmt(g.CZ, "0.###") & vbTab & _
                          CsvCell(note) & vbTab & CsvCell(GroupParts(g, all)))
        Next
    Next
    Return sb.ToString()
End Function

Function BuildPairCsv(okList As System.Collections.Generic.List(Of HoleGroup), badList As System.Collections.Generic.List(Of HoleGroup), all As System.Collections.Generic.List(Of HoleInfo)) As String
    Dim sb As New System.Text.StringBuilder
    sb.AppendLine("Nhóm" & vbTab & "Trạng thái" & vbTab & "Lỗ 1" & vbTab & "Lỗ 2" & vbTab & "Lệch ngang (mm)" & vbTab & "dX (mm)" & vbTab & "dY (mm)" & vbTab & "dZ (mm)" & vbTab & "Cách nhau dọc trục (mm)")
    For Each pass As Integer In New Integer() {0, 1}
        Dim lst As System.Collections.Generic.List(Of HoleGroup) = okList
        If pass = 1 Then lst = badList
        For Each g As HoleGroup In lst
            For k As Integer = 0 To g.Members.Count - 2
                Dim ha As HoleInfo = all(g.Members(k))
                Dim hb As HoleInfo = all(g.Members(k + 1))
                Dim lv As Double() = AxisSeparation(ha, hb)
                Dim lat As Double = Len3(lv) * 10.0
                Dim stt As String = "Đạt"
                If g.MaxLat * 10.0 > 0 AndAlso pass = 1 Then stt = "Lệch"
                sb.AppendLine(CsvCell(g.Id) & vbTab & stt & vbTab & CsvCell(ha.Desc) & vbTab & CsvCell(hb.Desc) & vbTab & Fmt(lat, "0.000") & vbTab & _
                              Fmt(lv(0) * 10.0, "0.000") & vbTab & Fmt(lv(1) * 10.0, "0.000") & vbTab & Fmt(lv(2) * 10.0, "0.000") & vbTab & Fmt(MinGap(ha, hb) * 10.0, "0.0"))
            Next
        Next
    Next
    Return sb.ToString()
End Function

' ======================================================================
' XỬ LÝ A-B (giữ nguyên chức năng cũ)
' ======================================================================
Sub RunCheck(oDoc As Inventor.AssemblyDocument, st As DlgState)
    Dim APP_TITLE As String = st.AppTitle
    Dim ANGLE_DEG As Double = st.AngleDeg
    Dim tolMM As Double = st.TolMM
    Dim suspectMM As Double = st.SuspectMM
    Dim gapMM As Double = st.GapMM
    Dim doLog As Boolean = st.DoLog
    Dim occA As Inventor.ComponentOccurrence = st.OccA
    Dim occB As Inventor.ComponentOccurrence = st.OccB
    Dim logPath As String = ""

    Try
        ' ---- 1. Thu thập lỗ ----
        Dim angCos As Double = System.Math.Cos(ANGLE_DEG * System.Math.PI / 180.0)
        Dim holesA As System.Collections.Generic.List(Of HoleInfo) = GroupHoles(CollectHoles(occA, 0, 0, False), angCos)
        Dim holesB As System.Collections.Generic.List(Of HoleInfo) = GroupHoles(CollectHoles(occB, 0, 0, False), angCos)
        If holesA.Count = 0 OrElse holesB.Count = 0 Then
            ShowMsg("Không tìm thấy lỗ trong chi tiết:" & vbCrLf & _
                    "  A (" & occA.Name & "): " & holesA.Count & " lỗ" & vbCrLf & _
                    "  B (" & occB.Name & "): " & holesB.Count & " lỗ", APP_TITLE, True)
            Return
        End If

        ' ---- 2. Ghép tối đa số cặp hợp lệ, sau đó tối thiểu tổng độ lệch ----
        Dim suspectCm As Double = suspectMM / 10.0
        Dim gapCm As Double = gapMM / 10.0
        Dim candidates As New System.Collections.Generic.List(Of PairInfo)
        For Each a As HoleInfo In holesA
            For Each b As HoleInfo In holesB
                If System.Math.Abs(a.NX * b.NX + a.NY * b.NY + a.NZ * b.NZ) < angCos Then Continue For
                Dim lv As Double() = AxisSeparation(a, b)
                Dim lat As Double = Len3(lv)
                If lat > suspectCm Then Continue For
                Dim gp As Double = MinGap(a, b)
                If gp > gapCm Then Continue For
                Dim p As New PairInfo
                p.A = a
                p.B = b
                p.Lat = lat
                p.Gap = gp
                p.DX = lv(0) * 10.0
                p.DY = lv(1) * 10.0
                p.DZ = lv(2) * 10.0
                candidates.Add(p)
            Next
        Next

        Dim okList As New System.Collections.Generic.List(Of PairInfo)
        Dim badList As New System.Collections.Generic.List(Of PairInfo)
        For Each p As PairInfo In MatchPairs(holesA, holesB, candidates)
            p.A.Used = True
            p.B.Used = True
            If p.Lat * 10.0 <= tolMM Then
                okList.Add(p)
            Else
                badList.Add(p)
            End If
        Next
        Dim freeA As Integer = 0
        Dim freeB As Integer = 0
        For Each a As HoleInfo In holesA
            If Not a.Used Then freeA += 1
        Next
        For Each b As HoleInfo In holesB
            If Not b.Used Then freeB += 1
        Next

        Dim colorMsg As String = "Chọn dòng trong bảng kết quả (hiện sau hộp thoại này) để đánh dấu đỏ lỗ lệch trên Inventor."

        ' ---- 4. Báo cáo ----
        Dim sb As New System.Text.StringBuilder
        sb.AppendLine("KIỂM TRA LỖ ĐỒNG TÂM")
        sb.AppendLine("Thời gian : " & System.DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"))
        sb.AppendLine("Assembly  : " & oDoc.DisplayName)
        sb.AppendLine("Chi tiết A: " & occA.Name & "  (" & holesA.Count & " lỗ)")
        sb.AppendLine("Chi tiết B: " & occB.Name & "  (" & holesB.Count & " lỗ)")
        sb.AppendLine("Dung sai đồng tâm: " & Fmt(tolMM, "0.###") & " mm | Phạm vi lệch tối đa: " & Fmt(suspectMM, "0.###") & _
                      " mm | Khoảng cách trục tối đa: " & Fmt(gapMM, "0.###") & " mm | Sai số góc: " & Fmt(ANGLE_DEG, "0.##") & " độ")
        sb.AppendLine(New String("-"c, 100))
        sb.AppendLine("ĐỒNG TÂM : " & okList.Count & " cặp")
        sb.AppendLine("LỆCH     : " & badList.Count & " cặp")
        sb.AppendLine("Không có lỗ đối ứng (trong phạm vi lệch tối đa): A = " & freeA & ", B = " & freeB)
        sb.AppendLine(colorMsg)
        sb.AppendLine(New String("-"c, 100))
        If badList.Count > 0 Then
            sb.AppendLine("CÁC CẶP LỆCH (lệch ngang, dX/dY/dZ theo hệ tọa độ Assembly, đơn vị mm):")
            For Each p As PairInfo In badList
                sb.AppendLine("  [LỆCH " & Fmt(p.Lat * 10.0, "0.000") & " mm] A: " & p.A.Desc & "  <->  B: " & p.B.Desc & _
                              " | tâm A=" & HoleLocation(p.A) & " mm; tâm B=" & HoleLocation(p.B) & " mm" & _
                              "  | dX=" & Fmt(p.DX, "0.000") & " dY=" & Fmt(p.DY, "0.000") & " dZ=" & Fmt(p.DZ, "0.000") & _
                              " | cách trục " & Fmt(p.Gap * 10.0, "0.0") & " mm")
            Next
        End If
        If okList.Count > 0 Then
            sb.AppendLine("CÁC CẶP ĐỒNG TÂM:")
            For Each p As PairInfo In okList
                sb.AppendLine("  [OK " & Fmt(p.Lat * 10.0, "0.000") & " mm] A: " & p.A.Desc & "  <->  B: " & p.B.Desc & _
                              " | tâm A=" & HoleLocation(p.A) & " mm; tâm B=" & HoleLocation(p.B) & " mm" & _
                              " | cách trục " & Fmt(p.Gap * 10.0, "0.0") & " mm")
            Next
        End If
        sb.AppendLine(New String("-"c, 100))
        sb.AppendLine("Ghi chú: lỗ chỉ được ghép cặp khi trục song song, lệch ngang <= phạm vi lệch tối đa và cách nhau dọc trục <= khoảng cách tối đa.")

        If doLog Then logPath = WriteLog(oDoc, sb.ToString())

        Dim dlg As New System.Text.StringBuilder
        dlg.AppendLine("A: " & occA.Name & "   |   B: " & occB.Name)
        dlg.AppendLine("Dung sai: " & Fmt(tolMM, "0.###") & " mm")
        dlg.AppendLine()
        dlg.AppendLine("Đồng tâm: " & okList.Count & " cặp   |   LỆCH: " & badList.Count & " cặp")
        dlg.AppendLine("Lỗ không có đối ứng: A = " & freeA & ", B = " & freeB)
        If badList.Count > 0 Then
            dlg.AppendLine()
            Dim shown As Integer = 0
            For Each p As PairInfo In badList
                shown += 1
                If shown > 12 Then
                    dlg.AppendLine("... và " & (badList.Count - 12) & " cặp khác (xem file log).")
                    Exit For
                End If
                dlg.AppendLine(shown & ". lệch " & Fmt(p.Lat * 10.0, "0.000") & " mm:  " & p.A.Desc & " @ " & HoleLocation(p.A) & _
                               " <-> " & p.B.Desc & " @ " & HoleLocation(p.B))
            Next
        End If
        dlg.AppendLine()
        dlg.AppendLine(colorMsg)
        If logPath <> "" Then dlg.AppendLine("Log: " & logPath)
        ShowMsg(dlg.ToString(), APP_TITLE, badList.Count > 0)
        ShowResultForm(oDoc, st, BuildPairRows(badList, okList))

    Catch ex As Exception
        ShowMsg("Lỗi khi kiểm tra: " & ex.Message & vbCrLf & vbCrLf & ex.StackTrace, APP_TITLE, True)
    End Try
End Sub

Sub RunClear(oDoc As Inventor.AssemblyDocument, st As DlgState)
    Dim tx As Inventor.Transaction = Nothing
    Try
        Dim selectedOccurrences As New System.Collections.Generic.List(Of Inventor.ComponentOccurrence)
        If st.OccA IsNot Nothing Then selectedOccurrences.Add(st.OccA)
        If st.OccB IsNot Nothing AndAlso Not System.Object.ReferenceEquals(st.OccA, st.OccB) Then
            selectedOccurrences.Add(st.OccB)
        End If
        If selectedOccurrences.Count = 0 Then
            ShowMsg("Hãy chọn ít nhất một chi tiết để xóa màu cũ.", st.AppTitle, True)
            Return
        End If
        tx = ThisApplication.TransactionManager.StartTransaction(oDoc, "Kiểm tra lỗ đồng tâm - xóa màu")
        Dim n As Integer = ClearOurColors(oDoc, selectedOccurrences.ToArray(), st.AssetName)
        tx.End()
        ShowMsg("Đã xóa màu cũ trên " & n & " mặt.", st.AppTitle, False)
    Catch ex As Exception
        If tx IsNot Nothing Then tx.Abort()
        ShowMsg("Lỗi khi xóa màu: " & ex.Message, st.AppTitle, True)
    End Try
End Sub

Sub RunCollisionCheck(oDoc As Inventor.AssemblyDocument, st As DlgState)
    If st.OccA Is Nothing Then
        ShowMsg("Hãy chọn chi tiết A để kiểm tra va chạm với toàn bộ Assembly.", st.AppTitle, True)
        Return
    End If

    Try
        Dim asmDef As Inventor.AssemblyComponentDefinition = oDoc.ComponentDefinition
        Dim selectedSet As Inventor.ObjectCollection = ThisApplication.TransientObjects.CreateObjectCollection()
        selectedSet.Add(st.OccA)

        Dim otherSet As Inventor.ObjectCollection = ThisApplication.TransientObjects.CreateObjectCollection()
        For Each occ As Inventor.ComponentOccurrence In asmDef.Occurrences.AllLeafOccurrences
            If Not occ.Suppressed AndAlso Not System.Object.ReferenceEquals(occ, st.OccA) Then
                otherSet.Add(occ)
            End If
        Next
        If otherSet.Count = 0 Then
            ShowMsg("Assembly không có chi tiết nào khác để so sánh với " & st.OccA.Name & ".", st.AppTitle, False)
            Return
        End If

        Dim results As Inventor.InterferenceResults = asmDef.AnalyzeInterference(selectedSet, otherSet)
        Dim summaries As New System.Collections.Generic.Dictionary(Of String, CollisionSummary)
        Dim ordered As New System.Collections.Generic.List(Of CollisionSummary)
        If results IsNot Nothing Then
            For i As Integer = 1 To results.Count
                Dim result As Inventor.InterferenceResult = results.Item(i)
                Dim name1 As String = result.OccurrenceOne.Name
                Dim name2 As String = result.OccurrenceTwo.Name
                Dim key As String
                If System.String.Compare(name1, name2, System.StringComparison.Ordinal) <= 0 Then
                    key = name1 & ChrW(31) & name2
                Else
                    key = name2 & ChrW(31) & name1
                End If

                Dim summary As CollisionSummary = Nothing
                If Not summaries.TryGetValue(key, summary) Then
                    summary = New CollisionSummary
                    summary.OccurrenceOne = name1
                    summary.OccurrenceTwo = name2
                    summaries.Add(key, summary)
                    ordered.Add(summary)
                End If
                summary.RegionCount += 1
                summary.TotalVolume += result.Volume
            Next
        End If

        Dim totalRegions As Integer = 0
        For Each summary As CollisionSummary In ordered
            totalRegions += summary.RegionCount
        Next

        Dim sb As New System.Text.StringBuilder
        sb.AppendLine("KIỂM TRA VA CHẠM")
        sb.AppendLine("Thời gian : " & System.DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"))
        sb.AppendLine("Assembly  : " & oDoc.DisplayName)
        sb.AppendLine("Chi tiết kiểm tra: " & st.OccA.Name)
        sb.AppendLine("Tổng vùng va chạm: " & totalRegions & " | Cặp chi tiết bị va chạm: " & ordered.Count)
        sb.AppendLine(New String("-"c, 80))
        If ordered.Count = 0 Then
            sb.AppendLine("Không phát hiện va chạm.")
        Else
            sb.AppendLine("Các cặp được gộp theo occurrence (không lặp dòng cho nhiều vùng cùng cặp):")
            For Each summary As CollisionSummary In ordered
                sb.AppendLine("  " & summary.OccurrenceOne & " <-> " & summary.OccurrenceTwo & _
                              " | " & summary.RegionCount & " vùng | tổng thể tích " & _
                              Fmt(summary.TotalVolume, "0.####") & " cm³")
            Next
        End If

        Dim logPath As String = ""
        If st.DoLog Then logPath = WriteLog(oDoc, sb.ToString())

        Dim dialogText As New System.Text.StringBuilder
        dialogText.AppendLine("Chi tiết kiểm tra: " & st.OccA.Name)
        dialogText.AppendLine("Vùng va chạm: " & totalRegions & " | Cặp chi tiết: " & ordered.Count)
        If ordered.Count = 0 Then
            dialogText.AppendLine("Không phát hiện va chạm.")
        Else
            dialogText.AppendLine()
            Dim shown As Integer = 0
            For Each summary As CollisionSummary In ordered
                shown += 1
                If shown > 12 Then
                    dialogText.AppendLine("... còn " & (ordered.Count - 12) & " cặp khác (xem log).")
                    Exit For
                End If
                dialogText.AppendLine(shown & ". " & summary.OccurrenceOne & " <-> " & summary.OccurrenceTwo & _
                                      " (" & summary.RegionCount & " vùng; " & Fmt(summary.TotalVolume, "0.####") & " cm³)")
            Next
        End If
        If logPath <> "" Then dialogText.AppendLine(vbCrLf & "Log: " & logPath)
        ShowMsg(dialogText.ToString(), st.AppTitle, ordered.Count > 0)
    Catch ex As Exception
        ShowMsg("Lỗi khi phân tích va chạm: " & ex.Message & vbCrLf & vbCrLf & ex.StackTrace, st.AppTitle, True)
    End Try
End Sub

' ======================================================================
' BẢNG GUI
' ======================================================================
Sub ShowMainDialog(oDoc As Inventor.AssemblyDocument, st As DlgState)
    st.ActionId = 0
    Dim frm As New System.Windows.Forms.Form
    frm.Text = st.AppTitle
    frm.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog
    frm.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen
    frm.MaximizeBox = False
    frm.MinimizeBox = False
    frm.TopMost = True
    frm.Width = 536          ' không dùng System.Drawing (Inventor 2027 chạy .NET 10, thiếu tham chiếu)
    frm.Height = 640

    ' ---- Nhóm 1: chọn chi tiết ----
    Dim g1 As System.Windows.Forms.GroupBox = MkGroup(frm, "1. Chọn chi tiết (A dùng cho va chạm; A-B dùng cho lệch lỗ)", 10, 10, 500, 135)
    MkLabel(g1, "Chi tiết A:", 12, 31, 80)
    Dim txtA As System.Windows.Forms.TextBox = MkText(g1, 95, 28, 300)
    txtA.ReadOnly = True
    Dim btnA As System.Windows.Forms.Button = MkButton(g1, "Chọn...", 405, 27, 80, 26)
    MkLabel(g1, "Chi tiết B:", 12, 63, 80)
    Dim txtB As System.Windows.Forms.TextBox = MkText(g1, 95, 60, 300)
    txtB.ReadOnly = True
    Dim btnB As System.Windows.Forms.Button = MkButton(g1, "Chọn...", 405, 59, 80, 26)
    Dim btnSel As System.Windows.Forms.Button = MkButton(g1, "Lấy 2 chi tiết đang chọn", 95, 95, 200, 26)
    If st.OccA IsNot Nothing Then txtA.Text = st.OccA.Name
    If st.OccB IsNot Nothing Then txtB.Text = st.OccB.Name

    ' ---- Nhóm 2: điều kiện ghép lỗ ----
    Dim g2 As System.Windows.Forms.GroupBox = MkGroup(frm, "2. Điều kiện ghép lỗ (mm)", 10, 155, 500, 125)
    MkLabel(g2, "Dung sai đồng tâm:", 12, 31, 190)
    Dim txtTol As System.Windows.Forms.TextBox = MkText(g2, 205, 28, 70)
    txtTol.Text = Fmt(st.TolMM, "0.###")
    MkLabel(g2, "lệch ≤ giá trị này = đồng tâm (đạt)", 285, 31, 205)
    MkLabel(g2, "Phạm vi lệch tối đa:", 12, 63, 190)
    Dim txtSus As System.Windows.Forms.TextBox = MkText(g2, 205, 60, 70)
    txtSus.Text = Fmt(st.SuspectMM, "0.###")
    MkLabel(g2, "lệch xa hơn = BỎ QUA, không tính", 285, 63, 205)
    MkLabel(g2, "Khoảng cách trục tối đa:", 12, 95, 190)
    Dim txtGap As System.Windows.Forms.TextBox = MkText(g2, 205, 92, 70)
    txtGap.Text = Fmt(st.GapMM, "0.###")
    MkLabel(g2, "khoảng cách dọc trục giữa 2 lỗ", 285, 95, 205)

    ' ---- Nhóm 3: bộ lọc quét toàn Assembly ----
    Dim g3 As System.Windows.Forms.GroupBox = MkGroup(frm, "3. Bộ lọc quét toàn Assembly", 10, 290, 500, 130)
    MkLabel(g3, "Số lỗ tối thiểu mỗi nhóm:", 12, 31, 190)
    Dim txtMin As System.Windows.Forms.TextBox = MkText(g3, 205, 28, 70)
    txtMin.Text = st.MinHoles.ToString()
    MkLabel(g3, "2 = mọi vị trí có ít nhất 2 lớp", 285, 31, 205)
    MkLabel(g3, "Đường kính Ø từ:", 12, 63, 190)
    Dim txtDMin As System.Windows.Forms.TextBox = MkText(g3, 205, 60, 70)
    txtDMin.Text = Fmt(st.DiaMinMM, "0.###")
    MkLabel(g3, "đến", 285, 63, 30)
    Dim txtDMax As System.Windows.Forms.TextBox = MkText(g3, 320, 60, 70)
    txtDMax.Text = Fmt(st.DiaMaxMM, "0.###")
    MkLabel(g3, "(0 = không giới hạn)", 395, 63, 100)
    Dim chkRound As System.Windows.Forms.CheckBox = MkCheck(g3, "Chỉ lỗ tròn", 12, 95, 150, st.RoundOnly)
    Dim chkSel As System.Windows.Forms.CheckBox = MkCheck(g3, "Chỉ các Part đang chọn trong Inventor", 170, 95, 320, st.OnlySelected)

    ' ---- Nhóm 4: tùy chọn ----
    Dim g4 As System.Windows.Forms.GroupBox = MkGroup(frm, "4. Xuất kết quả", 10, 430, 500, 60)
    Dim chkLog As System.Windows.Forms.CheckBox = MkCheck(g4, "Ghi file log .txt", 12, 26, 230, st.DoLog)
    Dim chkCsv As System.Windows.Forms.CheckBox = MkCheck(g4, "Xuất CSV (mở bằng Excel)", 260, 26, 230, st.DoCsv)

    ' ---- Nút lệnh ----
    Dim btnScan As System.Windows.Forms.Button = MkButton(frm, "Quét toàn Assembly", 10, 500, 240, 34)
    Dim btnCollision As System.Windows.Forms.Button = MkButton(frm, "Va chạm toàn Assembly (chi tiết A)", 260, 500, 250, 34)
    Dim btnCheck As System.Windows.Forms.Button = MkButton(frm, "Kiểm tra lệch lỗ A-B", 10, 542, 160, 32)
    Dim btnClear As System.Windows.Forms.Button = MkButton(frm, "Xóa màu cũ", 180, 542, 160, 32)
    Dim btnClose As System.Windows.Forms.Button = MkButton(frm, "Đóng", 350, 542, 160, 32)

    ' ---- Sự kiện ----
    AddHandler btnA.Click, Sub(s As Object, e As System.EventArgs)
                               Dim o As Inventor.ComponentOccurrence = PickFromDialog(frm, "Chọn chi tiết A (Esc để hủy)", st.AppTitle)
                               If o IsNot Nothing Then
                                   st.OccA = o
                                   txtA.Text = o.Name
                               End If
                           End Sub
    AddHandler btnB.Click, Sub(s As Object, e As System.EventArgs)
                               Dim o As Inventor.ComponentOccurrence = PickFromDialog(frm, "Chọn chi tiết B (Esc để hủy)", st.AppTitle)
                               If o IsNot Nothing Then
                                   st.OccB = o
                                   txtB.Text = o.Name
                               End If
                           End Sub
    AddHandler btnSel.Click, Sub(s As Object, e As System.EventArgs)
                                 If LoadSelection(oDoc, st) Then
                                     txtA.Text = st.OccA.Name
                                     txtB.Text = st.OccB.Name
                                 Else
                                     ShowMsg("Hãy chọn đúng 2 chi tiết (Part) trong cửa sổ Inventor trước, rồi bấm lại nút này.", st.AppTitle, True)
                                 End If
                             End Sub
    AddHandler btnCheck.Click, Sub(s As Object, e As System.EventArgs)
                                   If Not ReadDialogValues(st, txtTol, txtSus, txtGap, chkLog) Then Return
                                   st.DoCsv = chkCsv.Checked
                                   st.ActionId = 1
                                   frm.Hide()
                               End Sub
    AddHandler btnScan.Click, Sub(s As Object, e As System.EventArgs)
                                  If Not ReadScanValues(st, txtTol, txtSus, txtGap, txtMin, txtDMin, txtDMax, chkRound, chkSel, chkLog, chkCsv) Then Return
                                  st.ActionId = 4
                                  frm.Hide()
                              End Sub
    AddHandler btnCollision.Click, Sub(s As Object, e As System.EventArgs)
                                       If st.OccA Is Nothing Then
                                           ShowMsg("Hãy chọn chi tiết A trước. Va chạm sẽ được kiểm tra giữa A và các chi tiết còn lại trong Assembly.", st.AppTitle, True)
                                           Return
                                       End If
                                       st.DoLog = chkLog.Checked
                                       st.ActionId = 3
                                       frm.Hide()
                                   End Sub
    AddHandler btnClear.Click, Sub(s As Object, e As System.EventArgs)
                                   If st.OccA Is Nothing AndAlso st.OccB Is Nothing Then
                                       ShowMsg("Hãy chọn ít nhất một chi tiết trước.", st.AppTitle, True)
                                       Return
                                   End If
                                   st.DoLog = chkLog.Checked
                                   st.ActionId = 2
                                   frm.Hide()
                               End Sub
    AddHandler btnClose.Click, Sub(s As Object, e As System.EventArgs)
                                   frm.Close()
                               End Sub

    frm.Show()
    While Not frm.IsDisposed AndAlso frm.Visible AndAlso st.ActionId = 0
        System.Windows.Forms.Application.DoEvents()
        System.Threading.Thread.Sleep(15)
    End While
    frm.Dispose()
End Sub

' Đọc điều kiện cho chế độ A-B.
Function ReadDialogValues(st As DlgState, txtTol As System.Windows.Forms.TextBox, txtSus As System.Windows.Forms.TextBox, txtGap As System.Windows.Forms.TextBox, chkLog As System.Windows.Forms.CheckBox) As Boolean
    If st.OccA Is Nothing OrElse st.OccB Is Nothing Then
        ShowMsg("Hãy chọn đủ chi tiết A và B.", st.AppTitle, True)
        Return False
    End If
    If System.Object.ReferenceEquals(st.OccA, st.OccB) Then
        ShowMsg("Chi tiết A và B phải là hai occurrence khác nhau.", st.AppTitle, True)
        Return False
    End If
    If Not ReadCommonValues(st, txtTol, txtSus, txtGap) Then Return False
    st.DoLog = chkLog.Checked
    Return True
End Function

' Đọc điều kiện cho chế độ quét toàn Assembly.
Function ReadScanValues(st As DlgState, txtTol As System.Windows.Forms.TextBox, txtSus As System.Windows.Forms.TextBox, txtGap As System.Windows.Forms.TextBox, txtMin As System.Windows.Forms.TextBox, txtDMin As System.Windows.Forms.TextBox, txtDMax As System.Windows.Forms.TextBox, chkRound As System.Windows.Forms.CheckBox, chkSel As System.Windows.Forms.CheckBox, chkLog As System.Windows.Forms.CheckBox, chkCsv As System.Windows.Forms.CheckBox) As Boolean
    If Not ReadCommonValues(st, txtTol, txtSus, txtGap) Then Return False
    Dim vMin As Double = 0
    Dim vDMin As Double = 0
    Dim vDMax As Double = 0
    If Not ParseNum(txtMin.Text, vMin) OrElse vMin < 2 Then
        ShowMsg("Số lỗ tối thiểu mỗi nhóm phải là số nguyên từ 2 trở lên.", st.AppTitle, True)
        Return False
    End If
    If Not ParseNum(txtDMin.Text, vDMin) OrElse Not ParseNum(txtDMax.Text, vDMax) Then
        ShowMsg("Đường kính từ / đến phải là số không âm (0 = không giới hạn).", st.AppTitle, True)
        Return False
    End If
    If vDMax > 0 AndAlso vDMax < vDMin Then
        ShowMsg("Đường kính 'đến' phải lớn hơn hoặc bằng 'từ'.", st.AppTitle, True)
        Return False
    End If
    st.MinHoles = CInt(System.Math.Floor(vMin))
    st.DiaMinMM = vDMin
    st.DiaMaxMM = vDMax
    st.RoundOnly = chkRound.Checked
    st.OnlySelected = chkSel.Checked
    st.DoLog = chkLog.Checked
    st.DoCsv = chkCsv.Checked
    Return True
End Function

Function ReadCommonValues(st As DlgState, txtTol As System.Windows.Forms.TextBox, txtSus As System.Windows.Forms.TextBox, txtGap As System.Windows.Forms.TextBox) As Boolean
    Dim vTol As Double = 0
    Dim vSus As Double = 0
    Dim vGap As Double = 0
    If Not ParseNum(txtTol.Text, vTol) Then
        ShowMsg("Dung sai đồng tâm phải là số không âm.", st.AppTitle, True)
        Return False
    End If
    If Not ParseNum(txtSus.Text, vSus) Then
        ShowMsg("Phạm vi lệch tối đa phải là số không âm.", st.AppTitle, True)
        Return False
    End If
    If Not ParseNum(txtGap.Text, vGap) Then
        ShowMsg("Khoảng cách trục tối đa phải là số không âm.", st.AppTitle, True)
        Return False
    End If
    If vSus < vTol Then
        ShowMsg("Phạm vi lệch tối đa phải lớn hơn hoặc bằng dung sai đồng tâm.", st.AppTitle, True)
        Return False
    End If
    st.TolMM = vTol
    st.SuspectMM = vSus
    st.GapMM = vGap
    Return True
End Function

' Chấp nhận cả dấu phẩy và dấu chấm thập phân.
Function ParseNum(Text As String, ByRef v As Double) As Boolean
    Dim s As String = text.Trim().Replace(",", ".")
    If Not System.Double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, v) Then Return False
    Return v >= 0 AndAlso Not System.Double.IsNaN(v) AndAlso Not System.Double.IsInfinity(v)
End Function

' Ẩn bảng -> bấm chọn chi tiết trong Inventor -> hiện lại bảng.
Function PickFromDialog(frm As System.Windows.Forms.Form, prompt As String, title As String) As Inventor.ComponentOccurrence
    Dim o As Inventor.ComponentOccurrence = Nothing
    frm.Visible = False
    Try
        o = PickPart(prompt)
    Finally
        frm.Visible = True
    End Try
    If o IsNot Nothing AndAlso Not CheckPart(o, title, True) Then o = Nothing
    Return o
End Function

' Lấy 2 chi tiết đang được chọn sẵn trong Assembly. True nếu lấy được.
Function LoadSelection(oDoc As Inventor.AssemblyDocument, st As DlgState) As Boolean
    Dim oSel As Inventor.SelectSet = oDoc.SelectSet
    If oSel.Count <> 2 Then Return False
    Dim a As Inventor.ComponentOccurrence = TryCast(oSel.Item(1), Inventor.ComponentOccurrence)
    Dim b As Inventor.ComponentOccurrence = TryCast(oSel.Item(2), Inventor.ComponentOccurrence)
    If a Is Nothing OrElse b Is Nothing Then Return False
    If System.Object.ReferenceEquals(a, b) Then Return False
    If Not CheckPart(a, st.AppTitle, False) OrElse Not CheckPart(b, st.AppTitle, False) Then Return False
    st.OccA = a
    st.OccB = b
    Return True
End Function

Function CheckPart(o As Inventor.ComponentOccurrence, title As String, showWarn As Boolean) As Boolean
    If o.DefinitionDocumentType <> Inventor.DocumentTypeEnum.kPartDocumentObject Then
        If showWarn Then ShowMsg("'" & o.Name & "' không phải chi tiết (Part). Hãy chọn chi tiết.", title, True)
        Return False
    End If
    If o.Suppressed Then
        If showWarn Then ShowMsg("'" & o.Name & "' đang bị Suppress.", title, True)
        Return False
    End If
    Return True
End Function

Function MkGroup(parent As System.Windows.Forms.Control, Text As String, x As Integer, y As Integer, w As Integer, h As Integer) As System.Windows.Forms.GroupBox
    Dim c As New System.Windows.Forms.GroupBox
    c.Text = text
    c.Left = x
    c.Top = y
    c.Width = w
    c.Height = h
    parent.Controls.Add(c)
    Return c
End Function

Function MkLabel(parent As System.Windows.Forms.Control, Text As String, x As Integer, y As Integer, w As Integer) As System.Windows.Forms.Label
    Dim c As New System.Windows.Forms.Label
    c.AutoSize = False
    c.Text = text
    c.Left = x
    c.Top = y
    c.Width = w
    c.Height = 20
    parent.Controls.Add(c)
    Return c
End Function

Function MkText(parent As System.Windows.Forms.Control, x As Integer, y As Integer, w As Integer) As System.Windows.Forms.TextBox
    Dim c As New System.Windows.Forms.TextBox
    c.Left = x
    c.Top = y
    c.Width = w
    c.Height = 24
    parent.Controls.Add(c)
    Return c
End Function

Function MkButton(parent As System.Windows.Forms.Control, Text As String, x As Integer, y As Integer, w As Integer, h As Integer) As System.Windows.Forms.Button
    Dim c As New System.Windows.Forms.Button
    c.Text = text
    c.Left = x
    c.Top = y
    c.Width = w
    c.Height = h
    parent.Controls.Add(c)
    Return c
End Function

Function MkCheck(parent As System.Windows.Forms.Control, Text As String, x As Integer, y As Integer, w As Integer, isChecked As Boolean) As System.Windows.Forms.CheckBox
    Dim c As New System.Windows.Forms.CheckBox
    c.Text = text
    c.Left = x
    c.Top = y
    c.Width = w
    c.Height = 22
    c.Checked = isChecked
    parent.Controls.Add(c)
    Return c
End Function

' Trạng thái dùng chung giữa bảng GUI và phần xử lý
Class DlgState
    Public AppTitle As String = "Kiểm tra lỗi thiết kế"
    Public AssetName As String = "DongTam_Lech_Do"
    Public AngleDeg As Double = 0.5           ' sai số góc giữa 2 trục lỗ (độ)
    Public OccA As Inventor.ComponentOccurrence
    Public OccB As Inventor.ComponentOccurrence
    Public TolMM As Double = 0.05
    Public SuspectMM As Double = 3.0          ' phạm vi lệch tối đa: lệch xa hơn thì bỏ qua
    Public GapMM As Double = 100.0
    Public DoLog As Boolean = True
    Public DoCsv As Boolean = True
    Public MinHoles As Integer = 2
    Public DiaMinMM As Double = 0
    Public DiaMaxMM As Double = 0
    Public RoundOnly As Boolean = False
    Public OnlySelected As Boolean = False
    Public ActionId As Integer = 0              ' 0 = đóng, 1 = lệch lỗ A-B, 2 = xóa màu, 3 = va chạm, 4 = quét toàn Assembly
End Class

' ======================================================================
' CÁC LỚP DỮ LIỆU
' ======================================================================
Class HoleInfo
    Public Desc As String                 ' mô tả: chi tiết | hình dạng | kích thước
    Public OccName As String              ' khóa duy nhất của occurrence (gồm cả đường dẫn sub-assembly)
    Public Diam As Double                 ' đường kính (mm), 0 nếu không phải lỗ tròn
    Public CX, CY, CZ As Double           ' tâm lỗ (cm, hệ Assembly)
    Public NX, NY, NZ As Double           ' phương trục lỗ (vector đơn vị)
    Public AxialPts As New System.Collections.Generic.List(Of Double())   ' tâm các vòng cạnh thuộc lỗ
    Public Walls As New System.Collections.Generic.HashSet(Of String)     ' khóa các mặt thành lỗ
    Public Used As Boolean
    Public Occ As Inventor.ComponentOccurrence                           ' occurrence chủ (để chọn / highlight)
    Public RadCm As Double                                               ' bán kính lỗ (cm); lỗ không tròn = bán kính tương đương theo chu vi
    Public WallFaces As System.Collections.Generic.List(Of Object)       ' mặt thành lỗ (FaceProxy), tạo khi cần highlight
End Class

Class PairInfo
    Public A As HoleInfo
    Public B As HoleInfo
    Public Lat As Double                  ' độ lệch ngang (cm)
    Public Gap As Double                  ' khoảng cách dọc trục nhỏ nhất (cm)
    Public DX, DY, DZ As Double           ' vector lệch ngang (mm)
End Class

Class HoleGroup
    Public Id As String
    Public Members As New System.Collections.Generic.List(Of Integer)   ' chỉ số lỗ, sắp theo vị trí dọc trục
    Public MaxLat As Double               ' độ lệch ngang lớn nhất giữa các cặp trong nhóm (cm)
    Public PartCount As Integer
    Public MinDia, MaxDia As Double       ' mm
    Public Thick As Double                ' chiều dày kẹp xấp xỉ (mm)
    Public CX, CY, CZ As Double           ' tâm trung bình (mm)
    Public Mixed As Boolean               ' khác Ø giữa các lớp
    Public WorstI As Integer = -1         ' cặp lỗ lệch nhất trong nhóm (chỉ số trong danh sách lỗ chung)
    Public WorstJ As Integer = -1
End Class

Class CollisionSummary
    Public OccurrenceOne As String
    Public OccurrenceTwo As String
    Public RegionCount As Integer
    Public TotalVolume As Double
End Class

' ======================================================================
' ĐỌC USER PARAMETER
' ======================================================================
' Value của tham số chiều dài là đơn vị CSDL (cm) -> đổi sang mm. Tham số "ul" lấy nguyên giá trị.
Function ReadLengthMM(oUP As Inventor.UserParameters, pName As String, defMM As Double) As Double
    For Each oP As Inventor.UserParameter In oUP
        If oP.Name = pName Then
            Dim raw As Double = System.Convert.ToDouble(oP.Value)
            If oP.Units = "ul" Then Return raw
            Return raw * 10.0
        End If
    Next
    Return defMM
End Function

Function ReadBool(oUP As Inventor.UserParameters, pName As String, defVal As Boolean) As Boolean
    For Each oP As Inventor.UserParameter In oUP
        If oP.Name = pName Then Return System.Convert.ToBoolean(oP.Value)
    Next
    Return defVal
End Function

' ======================================================================
' CHỌN CHI TIẾT (bấm chọn trong Inventor)
' ======================================================================
Function PickPart(prompt As String) As Inventor.ComponentOccurrence
    Dim o As Object = Nothing
    Try
        o = ThisApplication.CommandManager.Pick(Inventor.SelectionFilterEnum.kAssemblyLeafOccurrenceFilter, prompt)
    Catch ex As Exception
        Return Nothing        ' người dùng bấm Esc/hủy lệnh chọn
    End Try
    Return TryCast(o, Inventor.ComponentOccurrence)
End Function

' ======================================================================
' THU THẬP LỖ
' ======================================================================
' diaMinMM/diaMaxMM (0 = không giới hạn) và roundOnly: loại lỗ ngay từ lúc thu thập để đỡ tốn thời gian.
Function CollectHoles(oOcc As Inventor.ComponentOccurrence, diaMinMM As Double, diaMaxMM As Double, roundOnly As Boolean) As System.Collections.Generic.List(Of HoleInfo)
    Dim res As New System.Collections.Generic.List(Of HoleInfo)
    For Each oBody As Inventor.SurfaceBody In oOcc.SurfaceBodies
        For Each oFace As Inventor.Face In oBody.Faces
            If oFace.SurfaceType <> Inventor.SurfaceTypeEnum.kPlaneSurface Then Continue For
            Dim oPlane As Inventor.Plane = CType(oFace.Geometry, Inventor.Plane)
            For Each oLoop As Inventor.EdgeLoop In oFace.EdgeLoops
                If oLoop.IsOuterEdgeLoop Then Continue For
                Dim h As HoleInfo = BuildHole(oLoop, oFace, oPlane, oOcc, diaMinMM, diaMaxMM, roundOnly)
                If h IsNot Nothing Then res.Add(h)
            Next
        Next
    Next
    Return res
End Function

Sub AddWalls(h As HoleInfo, oEdge As Inventor.Edge, faceKey As String)
    For Each oAdj As Inventor.Face In oEdge.Faces
        Dim k As String = oAdj.InternalName
        If k <> faceKey Then h.Walls.Add(k)
    Next
End Sub

' Lỗ tròn 1 cạnh: đọc tâm trực tiếp. Hình khác: tâm = trọng tâm chu vi từ các đoạn lấy mẫu.
Function BuildHole(oLoop As Inventor.EdgeLoop, oFace As Inventor.Face, oPlane As Inventor.Plane, oOcc As Inventor.ComponentOccurrence, diaMinMM As Double, diaMaxMM As Double, roundOnly As Boolean) As HoleInfo
    Dim h As New HoleInfo
    h.OccName = OccKey(oOcc)
    h.Occ = oOcc
    Dim faceKey As String = oFace.InternalName
    Dim shape As String

    Dim fastCircle As Boolean = False
    If oLoop.Edges.Count = 1 Then
        fastCircle = (oLoop.Edges.Item(1).GeometryType = Inventor.CurveTypeEnum.kCircleCurve)
    End If

    If fastCircle Then
        Dim oEdge1 As Inventor.Edge = oLoop.Edges.Item(1)
        Dim c As Inventor.Circle = CType(oEdge1.Geometry, Inventor.Circle)
        Dim dia As Double = 2 * c.Radius * 10.0
        If diaMinMM > 0 AndAlso dia < diaMinMM - 0.0001 Then Return Nothing
        If diaMaxMM > 0 AndAlso dia > diaMaxMM + 0.0001 Then Return Nothing
        h.CX = c.Center.X
        h.CY = c.Center.Y
        h.CZ = c.Center.Z
        h.Diam = dia
        h.RadCm = c.Radius
        AddWalls(h, oEdge1, faceKey)
        shape = "Tròn Ø" & Fmt(dia, "0.###")
    Else
        If roundOnly Then Return Nothing
        Dim sx As Double = 0
        Dim sy As Double = 0
        Dim sz As Double = 0
        Dim sw As Double = 0
        Dim nEdge As Integer = 0
        Dim nLine As Integer = 0
        Dim nArc As Integer = 0
        Dim nCircle As Integer = 0
        Dim nEllipse As Integer = 0
        Dim circR As Double = 0
        Dim arcR As Double = 0
        Dim lineLens As New System.Collections.Generic.List(Of Double)

        For Each oEdge As Inventor.Edge In oLoop.Edges
            nEdge += 1
            Dim oEval As Inventor.CurveEvaluator = oEdge.Evaluator
            Dim p0 As Double = 0
            Dim p1 As Double = 0
            oEval.GetParamExtents(p0, p1)
            Dim edgeLen As Double = 0
            oEval.GetLengthAtParam(p0, p1, edgeLen)

            Dim N As Integer = 48
            If oEdge.GeometryType = Inventor.CurveTypeEnum.kLineSegmentCurve Then N = 1   ' cạnh thẳng: 1 đoạn là chính xác
            Dim prm(N) As Double
            For i As Integer = 0 To N
                prm(i) = p0 + i * (p1 - p0) / N
            Next
            Dim pts(3 * (N + 1) - 1) As Double
            oEval.GetPointAtParam(prm, pts)
            For i As Integer = 0 To N - 1
                Dim dx As Double = pts(3 * (i + 1)) - pts(3 * i)
                Dim dy As Double = pts(3 * (i + 1) + 1) - pts(3 * i + 1)
                Dim dz As Double = pts(3 * (i + 1) + 2) - pts(3 * i + 2)
                Dim segLen As Double = System.Math.Sqrt(dx * dx + dy * dy + dz * dz)
                sx += segLen * (pts(3 * (i + 1)) + pts(3 * i)) / 2.0
                sy += segLen * (pts(3 * (i + 1) + 1) + pts(3 * i + 1)) / 2.0
                sz += segLen * (pts(3 * (i + 1) + 2) + pts(3 * i + 2)) / 2.0
                sw += segLen
            Next

            Select Case oEdge.GeometryType
                Case Inventor.CurveTypeEnum.kCircleCurve
                    nCircle += 1
                    circR = CType(oEdge.Geometry, Inventor.Circle).Radius
                Case Inventor.CurveTypeEnum.kCircularArcCurve
                    nArc += 1
                    arcR = CType(oEdge.Geometry, Inventor.Arc3d).Radius
                Case Inventor.CurveTypeEnum.kLineSegmentCurve
                    nLine += 1
                    lineLens.Add(edgeLen)
                Case Inventor.CurveTypeEnum.kEllipseFullCurve
                    nEllipse += 1
            End Select
            AddWalls(h, oEdge, faceKey)
        Next
        If sw <= 0 Then Return Nothing
        h.CX = sx / sw
        h.CY = sy / sw
        h.CZ = sz / sw
        h.RadCm = sw / (2.0 * System.Math.PI)      ' bán kính tương đương theo chu vi

        lineLens.Sort()
        If nEdge = 1 AndAlso nEllipse = 1 Then
            shape = "Elip"
        ElseIf nEdge = 4 AndAlso nLine = 4 Then
            Dim sh As Double = lineLens(0) * 10.0
            Dim lg As Double = lineLens(3) * 10.0
            If System.Math.Abs(lg - sh) < 0.01 Then
                shape = "Vuông " & Fmt(sh, "0.###")
            Else
                shape = "Chữ nhật " & Fmt(sh, "0.###") & "x" & Fmt(lg, "0.###")
            End If
        ElseIf nEdge = 4 AndAlso nLine = 2 AndAlso nArc = 2 Then
            shape = "Slot rộng " & Fmt(2 * arcR * 10.0, "0.###") & " x dài " & Fmt((lineLens(0) + 2 * arcR) * 10.0, "0.###")
        ElseIf nEdge = 8 AndAlso nLine = 4 AndAlso nArc = 4 Then
            shape = "CN bo góc " & Fmt((lineLens(0) + 2 * arcR) * 10.0, "0.###") & "x" & Fmt((lineLens(3) + 2 * arcR) * 10.0, "0.###") & " R" & Fmt(arcR * 10.0, "0.###")
        Else
            shape = "Hình khác (" & nEdge & " cạnh)"
        End If
    End If

    h.NX = oPlane.Normal.X
    h.NY = oPlane.Normal.Y
    h.NZ = oPlane.Normal.Z
    h.AxialPts.Add(New Double() {h.CX, h.CY, h.CZ})
    h.Desc = h.OccName & " | " & shape
    Return h
End Function

Function OccKey(o As Inventor.ComponentOccurrence) As String
    Dim p As Inventor.ComponentOccurrenceProxy = TryCast(o, Inventor.ComponentOccurrenceProxy)
    If p Is Nothing Then Return o.Name
    Return OccKey(p.ContainingOccurrence) & "\" & o.Name
End Function

Function FaceProxyForOccurrence(oOcc As Inventor.ComponentOccurrence, oFace As Inventor.Face) As Inventor.FaceProxy
    Dim existingProxy As Inventor.FaceProxy = TryCast(oFace, Inventor.FaceProxy)
    If existingProxy IsNot Nothing Then Return existingProxy
    Dim proxyObject As Object = Nothing
    oOcc.CreateGeometryProxy(oFace, proxyObject)
    Dim proxyFace As Inventor.FaceProxy = TryCast(proxyObject, Inventor.FaceProxy)
    If proxyFace Is Nothing Then Throw New System.Exception("Không tạo được FaceProxy trong assembly cho occurrence '" & oOcc.Name & "'.")
    Return proxyFace
End Function

' Gộp vòng cùng trục và có chung mặt thành lỗ (thường là mặt thành của lỗ xuyên).
Function GroupHoles(list As System.Collections.Generic.List(Of HoleInfo), angCos As Double) As System.Collections.Generic.List(Of HoleInfo)
    Const MERGE_TOL_CM As Double = 0.002        ' 0.02 mm
    Dim res As New System.Collections.Generic.List(Of HoleInfo)
    For Each h As HoleInfo In list
        Dim merged As Boolean = False
        For Each g As HoleInfo In res
            If System.Math.Abs(g.NX * h.NX + g.NY * h.NY + g.NZ * h.NZ) < angCos Then Continue For
            If Len3(LateralVec(g, h.CX, h.CY, h.CZ)) > MERGE_TOL_CM Then Continue For
            If Not ShareWall(g, h) Then Continue For
            g.AxialPts.AddRange(h.AxialPts)
            g.Walls.UnionWith(h.Walls)
            merged = True
            Exit For
        Next
        If Not merged Then res.Add(h)
    Next
    Return res
End Function

Function ShareWall(a As HoleInfo, b As HoleInfo) As Boolean
    For Each key As String In a.Walls
        If b.Walls.Contains(key) Then Return True
    Next
    Return False
End Function

' ======================================================================
' HÌNH HỌC
' ======================================================================
' Vector lệch ngang từ tâm lỗ g tới điểm P (thành phần vuông góc với trục của g)
Function LateralVec(g As HoleInfo, px As Double, py As Double, pz As Double) As Double()
    Dim dx As Double = px - g.CX
    Dim dy As Double = py - g.CY
    Dim dz As Double = pz - g.CZ
    Dim along As Double = dx * g.NX + dy * g.NY + dz * g.NZ
    Return New Double() {dx - along * g.NX, dy - along * g.NY, dz - along * g.NZ}
End Function

Function Len3(v As Double()) As Double
    Return System.Math.Sqrt(v(0) * v(0) + v(1) * v(1) + v(2) * v(2))
End Function

' Khoảng cách ngắn nhất giữa hai trục; không phụ thuộc vị trí dọc trục của mặt lỗ.
Function AxisSeparation(a As HoleInfo, b As HoleInfo) As Double()
    Dim dx As Double = b.CX - a.CX
    Dim dy As Double = b.CY - a.CY
    Dim dz As Double = b.CZ - a.CZ
    Dim cx As Double = a.NY * b.NZ - a.NZ * b.NY
    Dim cy As Double = a.NZ * b.NX - a.NX * b.NZ
    Dim cz As Double = a.NX * b.NY - a.NY * b.NX
    Dim crossSq As Double = cx * cx + cy * cy + cz * cz
    If crossSq < 1.0E-20 Then
        Dim along As Double = dx * a.NX + dy * a.NY + dz * a.NZ
        Return New Double() {dx - along * a.NX, dy - along * a.NY, dz - along * a.NZ}
    End If
    Dim scale As Double = (dx * cx + dy * cy + dz * cz) / crossSq
    Return New Double() {scale * cx, scale * cy, scale * cz}
End Function

' Tìm matching có số cặp tối đa; trong các matching đó giảm tổng độ lệch trục.
Function MatchPairs(holesA As System.Collections.Generic.List(Of HoleInfo), holesB As System.Collections.Generic.List(Of HoleInfo), candidates As System.Collections.Generic.List(Of PairInfo)) As System.Collections.Generic.List(Of PairInfo)
    Dim result As New System.Collections.Generic.List(Of PairInfo)
    If candidates.Count = 0 Then Return result

    Dim source As Integer = 0
    Dim aBase As Integer = 1
    Dim bBase As Integer = aBase + holesA.Count
    Dim sink As Integer = bBase + holesB.Count
    Dim nodeCount As Integer = sink + 1
    Dim capacity(nodeCount - 1, nodeCount - 1) As Integer
    Dim cost(nodeCount - 1, nodeCount - 1) As Double
    Dim pairMap(holesA.Count - 1, holesB.Count - 1) As PairInfo
    Dim potential(nodeCount - 1) As Double

    For i As Integer = 0 To holesA.Count - 1
        capacity(source, aBase + i) = 1
    Next
    For j As Integer = 0 To holesB.Count - 1
        capacity(bBase + j, sink) = 1
    Next
    For Each p As PairInfo In candidates
        Dim i As Integer = holesA.IndexOf(p.A)
        Dim j As Integer = holesB.IndexOf(p.B)
        If i < 0 OrElse j < 0 Then Continue For
        Dim aNode As Integer = aBase + i
        Dim bNode As Integer = bBase + j
        capacity(aNode, bNode) = 1
        cost(aNode, bNode) = p.Lat
        cost(bNode, aNode) = -p.Lat
        pairMap(i, j) = p
    Next

    Do
        Dim dist(nodeCount - 1) As Double
        Dim prevNode(nodeCount - 1) As Integer
        Dim visited(nodeCount - 1) As Boolean
        For i As Integer = 0 To nodeCount - 1
            dist(i) = Double.PositiveInfinity
            prevNode(i) = -1
        Next
        dist(source) = 0

        For pass As Integer = 0 To nodeCount - 1
            Dim u As Integer = -1
            For i As Integer = 0 To nodeCount - 1
                If Not visited(i) AndAlso (u < 0 OrElse dist(i) < dist(u)) Then u = i
            Next
            If u < 0 OrElse Double.IsInfinity(dist(u)) Then Exit For
            visited(u) = True
            For v As Integer = 0 To nodeCount - 1
                If capacity(u, v) <= 0 OrElse visited(v) Then Continue For
                Dim reducedCost As Double = cost(u, v) + potential(u) - potential(v)
                Dim nextDist As Double = dist(u) + reducedCost
                If nextDist < dist(v) Then
                    dist(v) = nextDist
                    prevNode(v) = u
                End If
            Next
        Next
        If prevNode(sink) < 0 Then Exit Do
        For i As Integer = 0 To nodeCount - 1
            If Not Double.IsInfinity(dist(i)) Then potential(i) += dist(i)
        Next

        Dim node As Integer = sink
        While node <> source
            Dim previous As Integer = prevNode(node)
            capacity(previous, node) -= 1
            capacity(node, previous) += 1
            node = previous
        End While
    Loop

    For i As Integer = 0 To holesA.Count - 1
        For j As Integer = 0 To holesB.Count - 1
            If pairMap(i, j) IsNot Nothing AndAlso capacity(aBase + i, bBase + j) = 0 Then
                result.Add(pairMap(i, j))
            End If
        Next
    Next
    Return result
End Function

' Khoảng cách dọc trục nhỏ nhất giữa các vòng cạnh của 2 lỗ
Function MinGap(a As HoleInfo, b As HoleInfo) As Double
    Dim best As Double = Double.MaxValue
    For Each pa As Double() In a.AxialPts
        For Each pb As Double() In b.AxialPts
            Dim d As Double = System.Math.Abs((pb(0) - pa(0)) * a.NX + (pb(1) - pa(1)) * a.NY + (pb(2) - pa(2)) * a.NZ)
            If d < best Then best = d
        Next
    Next
    Return best
End Function

' Xóa override cũ do rule này tạo, không thay đổi màu gốc của chi tiết.
Function ClearOurColors(oDoc As Inventor.AssemblyDocument, occs() As Inventor.ComponentOccurrence, assetName As String) As Integer
    Dim coll As Inventor.ObjectCollection = ThisApplication.TransientObjects.CreateObjectCollection()
    For Each oOcc As Inventor.ComponentOccurrence In occs
        For Each oBody As Inventor.SurfaceBody In oOcc.SurfaceBodies
            For Each oFc As Inventor.Face In oBody.Faces
                Dim proxyFace As Inventor.FaceProxy = FaceProxyForOccurrence(oOcc, oFc)
                Dim ap As Inventor.Asset = proxyFace.Appearance
                If ap IsNot Nothing AndAlso ap.DisplayName = assetName Then coll.Add(proxyFace)
            Next
        Next
    Next
    If coll.Count > 0 Then oDoc.ComponentDefinition.ClearAppearanceOverrides(coll)
    Return coll.Count
End Function

' ======================================================================
' TIỆN ÍCH
' ======================================================================
Function Fmt(v As Double, f As String) As String
    Return v.ToString(f, System.Globalization.CultureInfo.InvariantCulture)
End Function

Function HoleLocation(h As HoleInfo) As String
    Return "X=" & Fmt(h.CX * 10.0, "0.###") & ", Y=" & Fmt(h.CY * 10.0, "0.###") & ", Z=" & Fmt(h.CZ * 10.0, "0.###")
End Function

Sub ShowMsg(Text As String, title As String, isWarning As Boolean)
    Dim icon As System.Windows.Forms.MessageBoxIcon = System.Windows.Forms.MessageBoxIcon.Information
    If isWarning Then icon = System.Windows.Forms.MessageBoxIcon.Warning
    System.Windows.Forms.MessageBox.Show(text, title, System.Windows.Forms.MessageBoxButtons.OK, icon)
End Sub

' Ghi file cạnh file Assembly; nếu chưa lưu hoặc thư mục không ghi được thì ghi vào thư mục Temp (UTF-8 có BOM).
Function WriteTextFile(oDoc As Inventor.AssemblyDocument, fileName As String, content As String) As String
    Dim folder As String = System.IO.Path.GetTempPath()
    If oDoc.FullFileName <> "" Then folder = System.IO.Path.GetDirectoryName(oDoc.FullFileName)
    Dim fullPath As String = System.IO.Path.Combine(folder, fileName)
    Dim enc As System.Text.Encoding = New System.Text.UTF8Encoding(True)
    If fileName.EndsWith(".csv", System.StringComparison.OrdinalIgnoreCase) Then enc = New System.Text.UnicodeEncoding(False, True)   ' CSV: UTF-16 LE + BOM
    Try
        System.IO.File.WriteAllText(fullPath, content, enc)
    Catch ex As Exception
        fullPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), fileName)
        System.IO.File.WriteAllText(fullPath, content, enc)
    End Try
    Return fullPath
End Function

Function WriteLog(oDoc As Inventor.AssemblyDocument, content As String) As String
    Return WriteTextFile(oDoc, "KiemTraLoiThietKe_" & System.DateTime.Now.ToString("yyyyMMdd_HHmmss") & ".txt", content)
End Function

' ======================================================================
' BẢNG KẾT QUẢ TRÊN INVENTOR + ĐÁNH DẤU LỖ (đỏ = lệch, xanh lá = đạt, cam = lỗ lẻ)
' ======================================================================
Class ResultRow
    Public Kind As Integer                ' 0 = lệch, 1 = đạt, 2 = lỗ lẻ
    Public Id As String
    Public LatMM As Double                ' độ lệch ngang lớn nhất (mm)
    Public Layers As Integer
    Public DiaText As String
    Public PartsText As String
    Public LocText As String
    Public Extra As String
    Public Holes As New System.Collections.Generic.List(Of HoleInfo)
    Public WA As HoleInfo                 ' cặp lỗ lệch nhất (vẽ mũi tên lệch)
    Public WB As HoleInfo
End Class

Class HlState
    Public Hs As Inventor.HighlightSet    ' highlight mặt thành lỗ (B)
    Public Gfx As Object                  ' ClientGraphics (A) - gọi kiểu late-bound để không lỗi biên dịch nếu API khác
    Public Ds As Object                   ' GraphicsDataSets
    Public GraphicsError As String = ""
    Public CmdSearched As Boolean
    Public IsolateCmd As Inventor.ControlDefinition
    Public RestoreCmd As Inventor.ControlDefinition
    Public IsolateNames As New System.Collections.Generic.List(Of String)
End Class

Function DiaOf(h As HoleInfo) As String
    If h.Diam > 0 Then Return "Ø" & Fmt(h.Diam, "0.###")
    Return "không tròn"
End Function

Function BuildGroupRows(badList As System.Collections.Generic.List(Of HoleGroup), okList As System.Collections.Generic.List(Of HoleGroup), singles As System.Collections.Generic.List(Of HoleGroup), all As System.Collections.Generic.List(Of HoleInfo)) As System.Collections.Generic.List(Of ResultRow)
    Dim rows As New System.Collections.Generic.List(Of ResultRow)
    For pass As Integer = 0 To 2
        Dim lst As System.Collections.Generic.List(Of HoleGroup) = badList
        If pass = 1 Then
            lst = okList
        ElseIf pass = 2 Then
            lst = singles
        End If
        For Each g As HoleGroup In lst
            Dim r As New ResultRow
            r.Kind = pass
            r.Id = g.Id
            r.LatMM = g.MaxLat * 10.0
            r.Layers = g.PartCount
            If g.MinDia > 0 Then
                If g.Mixed Then
                    r.DiaText = "Ø" & Fmt(g.MinDia, "0.###") & " ~ Ø" & Fmt(g.MaxDia, "0.###")
                Else
                    r.DiaText = "Ø" & Fmt(g.MinDia, "0.###")
                End If
            Else
                r.DiaText = "không tròn"
            End If
            r.PartsText = GroupParts(g, all)
            r.LocText = GroupLocation(g)
            r.Extra = ""
            If g.Members.Count >= 2 Then r.Extra = "kẹp ~ " & Fmt(g.Thick, "0.0") & " mm"
            If g.Mixed Then r.Extra = (r.Extra & " | khác Ø giữa các lớp").Trim(" "c, "|"c)
            For Each m As Integer In g.Members
                r.Holes.Add(all(m))
            Next
            If g.WorstI >= 0 AndAlso g.WorstJ >= 0 Then
                r.WA = all(g.WorstI)
                r.WB = all(g.WorstJ)
            ElseIf r.Holes.Count >= 2 Then
                r.WA = r.Holes(0)
                r.WB = r.Holes(r.Holes.Count - 1)
            End If
            rows.Add(r)
        Next
    Next
    Return rows
End Function

Function BuildPairRows(badList As System.Collections.Generic.List(Of PairInfo), okList As System.Collections.Generic.List(Of PairInfo)) As System.Collections.Generic.List(Of ResultRow)
    Dim rows As New System.Collections.Generic.List(Of ResultRow)
    Dim idx As Integer = 0
    For pass As Integer = 0 To 1
        Dim lst As System.Collections.Generic.List(Of PairInfo) = badList
        If pass = 1 Then lst = okList
        For Each p As PairInfo In lst
            idx += 1
            Dim r As New ResultRow
            r.Kind = pass
            r.Id = "P" & idx.ToString("000")
            r.LatMM = p.Lat * 10.0
            r.Layers = 2
            r.DiaText = DiaOf(p.A) & " / " & DiaOf(p.B)
            r.PartsText = p.A.Desc & "  ->  " & p.B.Desc
            r.LocText = HoleLocation(p.A)
            r.Extra = "cách trục " & Fmt(p.Gap * 10.0, "0.0") & " mm"
            r.Holes.Add(p.A)
            r.Holes.Add(p.B)
            r.WA = p.A
            r.WB = p.B
            rows.Add(r)
        Next
    Next
    rows.Sort(Function(x As ResultRow, y As ResultRow)
                  If x.Kind <> y.Kind Then Return x.Kind.CompareTo(y.Kind)
                  If x.Kind = 0 AndAlso x.LatMM <> y.LatMM Then Return y.LatMM.CompareTo(x.LatMM)
                  Return System.String.CompareOrdinal(x.Id, y.Id)
              End Function)
    Return rows
End Function

' ---- bảng kết quả: không khóa Inventor, chạy vòng DoEvents như bảng chính ----
Sub ShowResultForm(oDoc As Inventor.AssemblyDocument, st As DlgState, rows As System.Collections.Generic.List(Of ResultRow))
    If rows Is Nothing OrElse rows.Count = 0 Then Return
    Dim hl As New HlState
    CleanupLeftoverGraphics(oDoc)

    Dim frm As New System.Windows.Forms.Form
    frm.Text = st.AppTitle & " - Bảng kết quả (chọn dòng để đánh dấu lỗ)"
    frm.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen
    frm.MinimizeBox = True
    frm.TopMost = True
    frm.Width = 1100
    frm.Height = 580

    MkLabel(frm, "Hiển thị:", 10, 12, 60)
    Dim cmb As New System.Windows.Forms.ComboBox
    cmb.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
    cmb.Left = 75
    cmb.Top = 8
    cmb.Width = 220
    cmb.Items.Add("Chỉ lỗ LỆCH")
    cmb.Items.Add("Lệch + lỗ lẻ")
    cmb.Items.Add("Tất cả (lệch, đạt, lỗ lẻ)")
    cmb.SelectedIndex = 0
    frm.Controls.Add(cmb)
    Dim chkZoom As System.Windows.Forms.CheckBox = MkCheck(frm, "Tự zoom tới lỗ khi chọn dòng", 310, 9, 260, True)

    Dim lv As New System.Windows.Forms.ListView
    lv.Left = 10
    lv.Top = 40
    lv.Width = 1065
    lv.Height = 385
    lv.View = System.Windows.Forms.View.Details
    lv.FullRowSelect = True
    lv.GridLines = True
    lv.HideSelection = False
    lv.MultiSelect = False
    lv.ShowGroups = True
    lv.Anchor = System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Left Or System.Windows.Forms.AnchorStyles.Right
    lv.Columns.Add("Trạng thái", 80)
    lv.Columns.Add("Lệch (mm)", 75)
    lv.Columns.Add("Nhóm", 55)
    lv.Columns.Add("Lớp", 40)
    lv.Columns.Add("Ø", 95)
    lv.Columns.Add("Chi tiết (theo thứ tự dọc trục)", 380)
    lv.Columns.Add("Tâm lỗ (mm, hệ Assembly)", 230)
    lv.Columns.Add("Ghi chú", 160)
    frm.Controls.Add(lv)

    Dim grp(2) As System.Windows.Forms.ListViewGroup
    grp(0) = New System.Windows.Forms.ListViewGroup("LỆCH")
    grp(1) = New System.Windows.Forms.ListViewGroup("ĐẠT (vị trí bắt bulong)")
    grp(2) = New System.Windows.Forms.ListViewGroup("LỖ LẺ (không có lỗ đối ứng)")
    For i As Integer = 0 To 2
        lv.Groups.Add(grp(i))
    Next

    Dim lblSt As System.Windows.Forms.Label = MkLabel(frm, "Chọn một dòng trong bảng.", 10, 432, 1065)
    lblSt.Height = 38
    lblSt.Anchor = System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Left Or System.Windows.Forms.AnchorStyles.Right

    Dim btnIso As System.Windows.Forms.Button = MkButton(frm, "Isolate (đang chọn)", 10, 478, 170, 30)
    Dim btnRestore As System.Windows.Forms.Button = MkButton(frm, "Hiện lại tất cả", 190, 478, 140, 30)
    Dim btnClear As System.Windows.Forms.Button = MkButton(frm, "Xóa đánh dấu", 340, 478, 130, 30)
    Dim btnClose As System.Windows.Forms.Button = MkButton(frm, "Đóng bảng", 965, 478, 110, 30)
    btnIso.Anchor = System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Left
    btnRestore.Anchor = System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Left
    btnClear.Anchor = System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Left
    btnClose.Anchor = System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Right

    ' ---- nạp danh sách theo bộ lọc ----
    Dim populate As System.Action = Sub()
                                        Dim mode As Integer = cmb.SelectedIndex
                                        Dim cnt(2) As Integer
                                        lv.BeginUpdate()
                                        lv.Items.Clear()
                                        For Each r As ResultRow In rows
                                            If mode = 0 AndAlso r.Kind <> 0 Then Continue For
                                            If mode = 1 AndAlso r.Kind = 1 Then Continue For
                                            Dim stt As String = "LỆCH"
                                            If r.Kind = 1 Then stt = "Đạt"
                                            If r.Kind = 2 Then stt = "Lỗ lẻ"
                                            Dim lat As String = ""
                                            If r.Kind <> 2 Then lat = Fmt(r.LatMM, "0.000")
                                            Dim it As New System.Windows.Forms.ListViewItem(stt)
                                            it.SubItems.Add(lat)
                                            it.SubItems.Add(r.Id)
                                            it.SubItems.Add(r.Layers.ToString())
                                            it.SubItems.Add(r.DiaText)
                                            it.SubItems.Add(r.PartsText)
                                            it.SubItems.Add(r.LocText)
                                            it.SubItems.Add(r.Extra)
                                            it.Tag = r
                                            it.Group = grp(r.Kind)
                                            lv.Items.Add(it)
                                            cnt(r.Kind) += 1
                                        Next
                                        grp(0).Header = "LỆCH (" & cnt(0) & ")"
                                        grp(1).Header = "ĐẠT - vị trí bắt bulong (" & cnt(1) & ")"
                                        grp(2).Header = "LỖ LẺ - không có lỗ đối ứng (" & cnt(2) & ")"
                                        lv.EndUpdate()
                                        Dim nBad As Integer = 0
                                        Dim nOk As Integer = 0
                                        Dim nSingle As Integer = 0
                                        For Each r As ResultRow In rows
                                            If r.Kind = 0 Then nBad += 1
                                            If r.Kind = 1 Then nOk += 1
                                            If r.Kind = 2 Then nSingle += 1
                                        Next
                                        lblSt.Text = "Tổng: " & nBad & " lệch | " & nOk & " đạt | " & nSingle & " lỗ lẻ.  Chọn một dòng để chọn chi tiết, đánh dấu và zoom tới lỗ."
                                    End Sub
    populate()

    ' ---- sự kiện ----
    AddHandler cmb.SelectedIndexChanged, Sub(s As Object, e As System.EventArgs)
                                             ClearHighlight(oDoc, hl)
                                             populate()
                                         End Sub
    AddHandler lv.SelectedIndexChanged, Sub(s As Object, e As System.EventArgs)
                                            If lv.SelectedItems.Count = 0 Then Return
                                            Dim r As ResultRow = TryCast(lv.SelectedItems(0).Tag, ResultRow)
                                            If r Is Nothing Then Return
                                            Try
                                                ApplyRow(oDoc, r, hl, chkZoom.Checked)
                                                lblSt.Text = DescribeRow(r, hl)
                                            Catch ex As Exception
                                                lblSt.Text = "Lỗi khi đánh dấu: " & ex.Message
                                            End Try
                                        End Sub
    AddHandler btnIso.Click, Sub(s As Object, e As System.EventArgs)
                                 Try
                                     If lv.SelectedItems.Count > 0 AndAlso oDoc.SelectSet.Count = 0 Then
                                         SelectRowParts(oDoc, TryCast(lv.SelectedItems(0).Tag, ResultRow))
                                     End If
                                     lblSt.Text = RunIsolateCmd(hl, False)
                                 Catch ex As Exception
                                     lblSt.Text = "Lỗi Isolate: " & ex.Message
                                 End Try
                             End Sub
    AddHandler btnRestore.Click, Sub(s As Object, e As System.EventArgs)
                                     Try
                                         lblSt.Text = RunIsolateCmd(hl, True)
                                     Catch ex As Exception
                                         lblSt.Text = "Lỗi khi hiện lại: " & ex.Message
                                     End Try
                                 End Sub
    AddHandler btnClear.Click, Sub(s As Object, e As System.EventArgs)
                                   ClearHighlight(oDoc, hl)
                                   lv.SelectedItems.Clear()
                                   lblSt.Text = "Đã xóa đánh dấu."
                               End Sub
    AddHandler btnClose.Click, Sub(s As Object, e As System.EventArgs)
                                   frm.Close()
                               End Sub

    frm.Show()
    Try
        While Not frm.IsDisposed AndAlso frm.Visible
            System.Windows.Forms.Application.DoEvents()
            System.Threading.Thread.Sleep(15)
        End While
    Finally
        ClearHighlight(oDoc, hl)
        If hl.Hs IsNot Nothing Then
            Try
                LCall(hl.Hs, "Delete")
            Catch
            End Try
            hl.Hs = Nothing
        End If
        frm.Dispose()
    End Try
End Sub

' Mô tả dòng đang chọn hiển thị ở thanh trạng thái của bảng.
Function DescribeRow(r As ResultRow, hl As HlState) As String
    Dim sb As New System.Text.StringBuilder
    If r.Kind = 0 Then
        sb.Append("LỆCH " & Fmt(r.LatMM, "0.000") & " mm")
    ElseIf r.Kind = 1 Then
        sb.Append("ĐẠT (lệch " & Fmt(r.LatMM, "0.000") & " mm)")
    Else
        sb.Append("LỖ LẺ")
    End If
    sb.Append(" | " & r.Id & " | " & r.Holes.Count & " lỗ")
    If r.WA IsNot Nothing AndAlso r.WB IsNot Nothing Then
        Dim lv3 As Double() = AxisSeparation(r.WA, r.WB)
        sb.Append(" | dX=" & Fmt(lv3(0) * 10.0, "0.000") & " dY=" & Fmt(lv3(1) * 10.0, "0.000") & " dZ=" & Fmt(lv3(2) * 10.0, "0.000"))
        If r.Kind = 0 AndAlso Len3(lv3) < 0.4 Then sb.Append(" | mũi tên đỏ chỉ hướng lệch (phóng đại x10)")
    End If
    sb.Append(vbCrLf & "Đã chọn " & CountRowParts(r) & " chi tiết trong Inventor: bấm chuột phải > Isolate hoặc nút Isolate bên dưới.")
    If hl.GraphicsError <> "" Then sb.Append("  [Đồ họa đỏ không vẽ được: " & hl.GraphicsError & "]")
    Return sb.ToString()
End Function

Function CountRowParts(r As ResultRow) As Integer
    Dim seen As New System.Collections.Generic.HashSet(Of String)
    For Each h As HoleInfo In r.Holes
        seen.Add(h.OccName)
    Next
    Return seen.Count
End Function

' ---- chọn dòng: chọn chi tiết, đánh dấu, zoom ----
Sub ApplyRow(oDoc As Inventor.AssemblyDocument, r As ResultRow, hl As HlState, doZoom As Boolean)
    SelectRowParts(oDoc, r)
    ClearHighlight(oDoc, hl)
    Dim rr As Integer = 255
    Dim gg As Integer = 0
    Dim bb As Integer = 0
    If r.Kind = 1 Then
        rr = 0
        gg = 170
        bb = 60
    ElseIf r.Kind = 2 Then
        rr = 255
        gg = 140
        bb = 0
    End If
    DrawHoleGraphics(oDoc, r, hl, rr, gg, bb)
    If r.Kind = 0 Then HighlightWalls(oDoc, r, hl)
    If doZoom Then ZoomToHoles(r)
    Try
        ThisApplication.ActiveView.Update()
    Catch
    End Try
End Sub

Sub SelectRowParts(oDoc As Inventor.AssemblyDocument, r As ResultRow)
    If r Is Nothing Then Return
    oDoc.SelectSet.Clear()
    Dim seen As New System.Collections.Generic.HashSet(Of String)
    For Each h As HoleInfo In r.Holes
        If h.Occ Is Nothing Then Continue For
        If Not seen.Add(h.OccName) Then Continue For
        Try
            oDoc.SelectSet.Select(h.Occ)
        Catch
        End Try
    Next
End Sub

' ---- B: highlight đỏ mặt thành lỗ (HighlightSet) ----
Sub HighlightWalls(oDoc As Inventor.AssemblyDocument, r As ResultRow, hl As HlState)
    If hl.Hs Is Nothing Then
        hl.Hs = oDoc.CreateHighlightSet()
        hl.Hs.Color = ThisApplication.TransientObjects.CreateColor(255, 0, 0)
    End If
    For Each h As HoleInfo In r.Holes
        For Each f As Object In ResolveWalls(h)
            Try
                hl.Hs.AddItem(f)
            Catch
            End Try
        Next
    Next
End Sub

Function ResolveWalls(h As HoleInfo) As System.Collections.Generic.List(Of Object)
    If h.WallFaces IsNot Nothing Then Return h.WallFaces
    Dim res As New System.Collections.Generic.List(Of Object)
    If h.Occ IsNot Nothing AndAlso h.Walls.Count > 0 Then
        For Each oBody As Inventor.SurfaceBody In h.Occ.SurfaceBodies
            For Each oFace As Inventor.Face In oBody.Faces
                If h.Walls.Contains(oFace.InternalName) Then
                    res.Add(oFace)
                    If res.Count >= h.Walls.Count Then Exit For
                End If
            Next
            If res.Count >= h.Walls.Count Then Exit For
        Next
    End If
    h.WallFaces = res
    Return res
End Function

Sub ClearHighlight(oDoc As Inventor.AssemblyDocument, hl As HlState)
    If hl.Hs IsNot Nothing Then
        Try
            hl.Hs.Clear()
        Catch
        End Try
    End If
    ClearGraphics(hl)
    Try
        ThisApplication.ActiveView.Update()
    Catch
    End Try
End Sub

' ---- A: đồ họa tạm (ClientGraphics) - gọi late-bound, lỗi thì chỉ báo ở thanh trạng thái ----
Function LGet(o As Object, name As String, ParamArray args() As Object) As Object
    Return Microsoft.VisualBasic.Interaction.CallByName(o, name, Microsoft.VisualBasic.CallType.Get, args)
End Function

Function LCall(o As Object, name As String, ParamArray args() As Object) As Object
    Return Microsoft.VisualBasic.Interaction.CallByName(o, name, Microsoft.VisualBasic.CallType.Method, args)
End Function

Sub LSet(o As Object, name As String, value As Object)
    Dim ct As Microsoft.VisualBasic.CallType = Microsoft.VisualBasic.CallType.Set
    If TypeOf value Is System.ValueType OrElse TypeOf value Is String Then ct = Microsoft.VisualBasic.CallType.Let
    Microsoft.VisualBasic.Interaction.CallByName(o, name, ct, value)
End Sub

Const GFX_CG As String = "KTLDT_CG"
Const GFX_DS As String = "KTLDT_DS"

' Xóa đồ họa còn sót lại từ lần chạy trước bị lỗi giữa chừng.
Sub CleanupLeftoverGraphics(oDoc As Inventor.AssemblyDocument)
    Try
        LCall(LCall(LGet(oDoc.ComponentDefinition, "ClientGraphicsCollection"), "Item", GFX_CG), "Delete")
    Catch
    End Try
    Try
        LCall(LCall(LGet(oDoc, "GraphicsDataSetsCollection"), "Item", GFX_DS), "Delete")
    Catch
    End Try
End Sub

Sub ClearGraphics(hl As HlState)
    If hl.Gfx IsNot Nothing Then
        Try
            LCall(hl.Gfx, "Delete")
        Catch
        End Try
    End If
    If hl.Ds IsNot Nothing Then
        Try
            LCall(hl.Ds, "Delete")
        Catch
        End Try
    End If
    hl.Gfx = Nothing
    hl.Ds = Nothing
End Sub

Sub DrawHoleGraphics(oDoc As Inventor.AssemblyDocument, r As ResultRow, hl As HlState, rr As Integer, gg As Integer, bb As Integer)
    hl.GraphicsError = ""
    Try
        Dim dsColl As Object = LGet(oDoc, "GraphicsDataSetsCollection")
        Dim cgColl As Object = LGet(oDoc.ComponentDefinition, "ClientGraphicsCollection")
        Dim ds As Object = LCall(dsColl, "Add", GFX_DS)
        hl.Ds = ds
        Dim gfx As Object = LCall(cgColl, "Add", GFX_CG)
        hl.Gfx = gfx
        Dim node As Object = LCall(gfx, "AddNode", 1)
        Dim colorSet As Object = LCall(ds, "CreateColorSet", 1)
        LCall(colorSet, "Add", 1, CByte(rr), CByte(gg), CByte(bb))
        Dim csId As Integer = 0

        For Each h As HoleInfo In r.Holes
            Dim rad As Double = h.RadCm
            If rad <= 0.001 Then rad = 0.3
            Dim ext As Double = System.Math.Max(0.5, 1.5 * rad)
            Dim isWorst As Boolean = (r.Kind = 0 AndAlso (System.Object.ReferenceEquals(h, r.WA) OrElse System.Object.ReferenceEquals(h, r.WB)))
            Dim weight As Double = 2.0
            If isWorst Then weight = 3.5

            ' hệ trục vuông góc với trục lỗ
            Dim rx As Double = 0
            Dim ry As Double = 0
            Dim rz As Double = 1
            If System.Math.Abs(h.NZ) > 0.9 Then
                rx = 1
                rz = 0
            End If
            Dim ux As Double = h.NY * rz - h.NZ * ry
            Dim uy As Double = h.NZ * rx - h.NX * rz
            Dim uz As Double = h.NX * ry - h.NY * rx
            Dim ul As Double = System.Math.Sqrt(ux * ux + uy * uy + uz * uz)
            ux /= ul
            uy /= ul
            uz /= ul
            Dim vx As Double = h.NY * uz - h.NZ * uy
            Dim vy As Double = h.NZ * ux - h.NX * uz
            Dim vz As Double = h.NX * uy - h.NY * ux

            ' vòng tròn tại mỗi miệng lỗ
            Dim tmin As Double = 0
            Dim tmax As Double = 0
            For Each pt As Double() In h.AxialPts
                Dim t As Double = (pt(0) - h.CX) * h.NX + (pt(1) - h.CY) * h.NY + (pt(2) - h.CZ) * h.NZ
                If t < tmin Then tmin = t
                If t > tmax Then tmax = t
                Const SEG As Integer = 40
                Dim ring(3 * (SEG + 1) - 1) As Double
                For i As Integer = 0 To SEG
                    Dim a As Double = 2.0 * System.Math.PI * i / SEG
                    Dim ca As Double = System.Math.Cos(a) * rad
                    Dim sa As Double = System.Math.Sin(a) * rad
                    ring(3 * i) = pt(0) + ca * ux + sa * vx
                    ring(3 * i + 1) = pt(1) + ca * uy + sa * vy
                    ring(3 * i + 2) = pt(2) + ca * uz + sa * vz
                Next
                AddStrip(node, ds, colorSet, csId, ring, weight)
            Next

            ' trục lỗ (kéo dài 2 đầu)
            Dim axis As Double() = New Double() { _
                h.CX + h.NX * (tmin - ext), h.CY + h.NY * (tmin - ext), h.CZ + h.NZ * (tmin - ext), _
                h.CX + h.NX * (tmax + ext), h.CY + h.NY * (tmax + ext), h.CZ + h.NZ * (tmax + ext)}
            AddStrip(node, ds, colorSet, csId, axis, weight)
        Next

        ' mũi tên (đoạn thẳng) từ trục lỗ 1 sang trục lỗ 2 của cặp lệch nhất; lệch nhỏ thì phóng đại x10 cho dễ thấy
        If r.Kind = 0 AndAlso r.WA IsNot Nothing AndAlso r.WB IsNot Nothing Then
            Dim lv3 As Double() = AxisSeparation(r.WA, r.WB)
            Dim lat As Double = Len3(lv3)
            If lat > 0.000001 Then
                Dim scale As Double = 1.0
                If lat < 0.4 Then scale = 10.0
                Dim arrow As Double() = New Double() { _
                    r.WA.CX, r.WA.CY, r.WA.CZ, _
                    r.WA.CX + lv3(0) * scale, r.WA.CY + lv3(1) * scale, r.WA.CZ + lv3(2) * scale}
                AddStrip(node, ds, colorSet, csId, arrow, 5.0)
            End If
        End If
    Catch ex As Exception
        hl.GraphicsError = ex.Message
    End Try
End Sub

Sub AddStrip(node As Object, ds As Object, colorSet As Object, ByRef csId As Integer, coords() As Double, weight As Double)
    csId += 1
    Dim cs As Object = LCall(ds, "CreateCoordinateSet", csId)
    Try
        LCall(cs, "PutCoordinates", coords)
    Catch
        For i As Integer = 0 To coords.Length \ 3 - 1
            LCall(cs, "Add", i + 1, ThisApplication.TransientGeometry.CreatePoint(coords(3 * i), coords(3 * i + 1), coords(3 * i + 2)))
        Next
    End Try
    Dim strip As Object = LCall(node, "AddLineStripGraphics")
    LSet(strip, "CoordinateSet", cs)
    LSet(strip, "ColorSet", colorSet)
    Try
        LSet(strip, "LineWeight", weight)
    Catch
    End Try
    Try
        LSet(strip, "BurnThrough", True)        ' vẽ đè lên hình để thấy cả khi lỗ nằm khuất
    Catch
    End Try
End Sub

' ---- zoom tới nhóm lỗ, giữ nguyên hướng nhìn hiện tại ----
Sub ZoomToHoles(r As ResultRow)
    Dim minX As Double = Double.MaxValue
    Dim minY As Double = Double.MaxValue
    Dim minZ As Double = Double.MaxValue
    Dim maxX As Double = Double.MinValue
    Dim maxY As Double = Double.MinValue
    Dim maxZ As Double = Double.MinValue
    For Each h As HoleInfo In r.Holes
        For Each pt As Double() In h.AxialPts
            If pt(0) < minX Then minX = pt(0)
            If pt(1) < minY Then minY = pt(1)
            If pt(2) < minZ Then minZ = pt(2)
            If pt(0) > maxX Then maxX = pt(0)
            If pt(1) > maxY Then maxY = pt(1)
            If pt(2) > maxZ Then maxZ = pt(2)
        Next
    Next
    If minX > maxX Then Return
    Dim cx As Double = (minX + maxX) / 2.0
    Dim cy As Double = (minY + maxY) / 2.0
    Dim cz As Double = (minZ + maxZ) / 2.0
    Dim rad As Double = System.Math.Sqrt((maxX - minX) ^ 2 + (maxY - minY) ^ 2 + (maxZ - minZ) ^ 2) / 2.0
    If rad < 1.5 Then rad = 1.5            ' tối thiểu 15 mm để thấy được ngữ cảnh xung quanh

    Dim cam As Inventor.Camera = ThisApplication.ActiveView.Camera
    Dim tg As Inventor.TransientGeometry = ThisApplication.TransientGeometry
    Dim vx As Double = cam.Eye.X - cam.Target.X
    Dim vy As Double = cam.Eye.Y - cam.Target.Y
    Dim vz As Double = cam.Eye.Z - cam.Target.Z
    Dim len0 As Double = System.Math.Sqrt(vx * vx + vy * vy + vz * vz)
    If len0 < 0.000000001 Then Return
    Dim newLen As Double = len0
    If cam.Perspective Then newLen = rad * 5.0
    cam.Target = tg.CreatePoint(cx, cy, cz)
    cam.Eye = tg.CreatePoint(cx + vx / len0 * newLen, cy + vy / len0 * newLen, cz + vz / len0 * newLen)
    If Not cam.Perspective Then
        Dim w As Double = 0
        Dim hgt As Double = 0
        cam.GetExtents(w, hgt)
        If w > 0 Then
            Dim newW As Double = rad * 5.0
            cam.SetExtents(newW, newW * hgt / w)
        End If
    End If
    cam.Apply()
End Sub

' ---- Isolate: tìm lệnh có sẵn của Inventor theo tên nội bộ (chưa kiểm chứng tên trên Inventor 2027) ----
Function RunIsolateCmd(hl As HlState, restore As Boolean) As String
    If Not hl.CmdSearched Then
        hl.CmdSearched = True
        For Each cd As Inventor.ControlDefinition In ThisApplication.CommandManager.ControlDefinitions
            Dim nm As String = ""
            Try
                nm = cd.InternalName
            Catch
                Continue For
            End Try
            If nm.IndexOf("Isolate", System.StringComparison.OrdinalIgnoreCase) < 0 Then Continue For
            hl.IsolateNames.Add(nm)
            Dim isUndo As Boolean = nm.IndexOf("Undo", System.StringComparison.OrdinalIgnoreCase) >= 0 OrElse nm.IndexOf("Restore", System.StringComparison.OrdinalIgnoreCase) >= 0
            If isUndo Then
                If hl.RestoreCmd Is Nothing Then hl.RestoreCmd = cd
            Else
                If hl.IsolateCmd Is Nothing Then hl.IsolateCmd = cd
            End If
        Next
    End If
    Dim cmd As Inventor.ControlDefinition = hl.IsolateCmd
    If restore Then cmd = hl.RestoreCmd
    If cmd Is Nothing Then
        Dim names As String = System.String.Join(", ", hl.IsolateNames.ToArray())
        If names = "" Then names = "(không có lệnh nào chứa 'Isolate')"
        Return "Không gọi được lệnh tự động. Anh bấm chuột phải vào chi tiết đã chọn > Isolate (hoặc Undo Isolate). Lệnh tìm thấy: " & names
    End If
    cmd.Execute2(False)
    If restore Then Return "Đã gọi lệnh: " & cmd.InternalName
    Return "Đã gọi lệnh Isolate: " & cmd.InternalName
End Function
