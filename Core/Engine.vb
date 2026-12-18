Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Text

''' <summary>
''' 引っ越し写真台帳の中核ロジック(UI分離)。
''' QRコードは外部ライブラリを使わず自前実装(バイトモード、誤り訂正レベルM、バージョン1〜10、マスク0)。
''' PDFは証拠シートを画像化して埋め込む自前生成。実ファイルの削除・移動・上書きは行わない。
''' </summary>
Public Module Engine

    Public ReadOnly Rooms As String() = {"リビング", "寝室", "キッチン", "玄関", "浴室・洗面", "書斎", "その他"}
    Public ReadOnly Categories As String() = {"箱", "家具", "家電", "貴重品", "割れ物", "その他"}
    Public ReadOnly Conditions As String() = {"未確認", "良好", "小傷あり", "破損あり", "要確認"}

    Public Function ValidateItem(item As LedgerItem) As List(Of String)
        Dim errors As New List(Of String)()
        If item Is Nothing Then
            errors.Add("項目がありません")
            Return errors
        End If
        If String.IsNullOrWhiteSpace(item.Id) Then errors.Add("IDが空です")
        If String.IsNullOrWhiteSpace(item.Name) Then errors.Add("名前が空です")
        If String.IsNullOrWhiteSpace(item.Room) Then errors.Add("部屋が空です")
        If Not Categories.Contains(item.Category) Then errors.Add("カテゴリが不正です: " & item.Category)
        If Not Conditions.Contains(item.Condition) Then errors.Add("状態が不正です: " & item.Condition)
        Return errors
    End Function

    Public Function NextId(items As List(Of LedgerItem)) As String
        Dim maxN = 0
        For Each it In items
            Dim n As Integer
            If it.Id IsNot Nothing AndAlso it.Id.StartsWith("BOX-") AndAlso
               Integer.TryParse(it.Id.Substring(4), n) AndAlso n > maxN Then
                maxN = n
            End If
        Next
        Return "BOX-" & (maxN + 1).ToString("000")
    End Function

    Public Function Search(items As List(Of LedgerItem), keyword As String) As List(Of LedgerItem)
        If String.IsNullOrWhiteSpace(keyword) Then Return New List(Of LedgerItem)(items)
        Dim kw = keyword.Trim()
        Return items.Where(Function(it) (it.Id & " " & it.Name & " " & it.Room & " " &
            it.Category & " " & it.Condition & " " & it.Memo).Contains(kw)).ToList()
    End Function

    Public Function ToCsv(items As List(Of LedgerItem)) As String
        Dim sb As New StringBuilder()
        sb.AppendLine("ID,名前,部屋,カテゴリ,状態,記録日,メモ")
        For Each it In items
            sb.AppendLine(String.Join(",", Csv(it.Id), Csv(it.Name), Csv(it.Room),
                Csv(it.Category), Csv(it.Condition), Csv(it.RecordedOn), Csv(it.Memo)))
        Next
        Return sb.ToString()
    End Function

    Public Function Csv(value As String) As String
        Dim v = If(value, "")
        If v.Contains(",") OrElse v.Contains("""") OrElse v.Contains(vbLf) OrElse v.Contains(vbCr) Then
            Return """" & v.Replace("""", """""") & """"
        End If
        Return v
    End Function

    Public Function WriteNewText(path As String, text As String) As String
        Dim actual = LedgerStore.UniquePath(path)
        Directory.CreateDirectory(IO.Path.GetDirectoryName(IO.Path.GetFullPath(actual)))
        File.WriteAllText(actual, text, New UTF8Encoding(True))
        Return actual
    End Function

    Public Function WriteNewBytes(path As String, bytes As Byte()) As String
        Dim actual = LedgerStore.UniquePath(path)
        Directory.CreateDirectory(IO.Path.GetDirectoryName(IO.Path.GetFullPath(actual)))
        File.WriteAllBytes(actual, bytes)
        Return actual
    End Function

    ' ================= QRコード自前生成 =================
    Private ReadOnly QrTable As Integer(,) = {
        {10, 1, 16, 0, 0}, {16, 1, 28, 0, 0}, {26, 1, 44, 0, 0}, {18, 2, 32, 0, 0},
        {24, 2, 43, 0, 0}, {16, 4, 27, 0, 0}, {18, 4, 31, 0, 0}, {22, 2, 38, 2, 39},
        {22, 3, 36, 2, 37}, {26, 4, 43, 1, 44}}
    Private ReadOnly AlignCenters As Integer()() = {
        New Integer() {}, New Integer() {6, 18}, New Integer() {6, 22}, New Integer() {6, 26},
        New Integer() {6, 30}, New Integer() {6, 34}, New Integer() {6, 22, 38},
        New Integer() {6, 24, 42}, New Integer() {6, 26, 46}, New Integer() {6, 28, 50}}
    Private ReadOnly RemainderBits As Integer() = {0, 7, 7, 7, 7, 7, 0, 0, 0, 0}
    Private ReadOnly GfExp As Integer() = BuildGfExp()
    Private ReadOnly GfLog As Integer() = BuildGfLog()

    Private Function BuildGfExp() As Integer()
        Dim exp(511) As Integer
        Dim x = 1
        For i = 0 To 254
            exp(i) = x
            x <<= 1
            If (x And &H100) <> 0 Then x = x Xor &H11D
        Next
        For i = 255 To 511
            exp(i) = exp(i - 255)
        Next
        Return exp
    End Function

    Private Function BuildGfLog() As Integer()
        Dim log(255) As Integer
        Dim x = 1
        For i = 0 To 254
            log(x) = i
            x <<= 1
            If (x And &H100) <> 0 Then x = x Xor &H11D
        Next
        Return log
    End Function

    Private Function GfMul(a As Integer, b As Integer) As Integer
        If a = 0 OrElse b = 0 Then Return 0
        Return GfExp(GfLog(a) + GfLog(b))
    End Function

    Private Function RsGenerator(degree As Integer) As Integer()
        Dim poly As Integer() = {1}
        For i = 0 To degree - 1
            Dim nextPoly(poly.Length) As Integer
            For j = 0 To poly.Length - 1
                nextPoly(j) = nextPoly(j) Xor GfMul(poly(j), GfExp(i))
                nextPoly(j + 1) = nextPoly(j + 1) Xor poly(j)
            Next
            poly = nextPoly
        Next
        Return poly
    End Function

    Public Function RsComputeEc(data As Byte(), ecLength As Integer) As Byte()
        Dim gen = RsGenerator(ecLength)
        Dim result(ecLength - 1) As Integer
        For Each b In data
            Dim factor = b Xor result(0)
            For i = 0 To ecLength - 2
                result(i) = result(i + 1)
            Next
            result(ecLength - 1) = 0
            If factor <> 0 Then
                For i = 0 To ecLength - 1
                    result(i) = result(i) Xor GfMul(gen(ecLength - 1 - i), factor)
                Next
            End If
        Next
        Return result.Select(Function(v) CByte(v)).ToArray()
    End Function

    Public Class QrCode
        Public Property Version As Integer
        Public Property Size As Integer
        Public Property Modules As Boolean(,)
    End Class

    Public Function EncodeQr(text As String) As QrCode
        Dim payload = Encoding.UTF8.GetBytes(If(text, ""))
        Dim version = 0
        Dim dataCodewords As Byte() = Nothing
        For v = 1 To 10
            Dim capacity = QrTable(v - 1, 1) * QrTable(v - 1, 2) + QrTable(v - 1, 3) * QrTable(v - 1, 4)
            Dim lengthBits = If(v >= 10, 16, 8)
            If 4 + lengthBits + payload.Length * 8 <= capacity * 8 Then
                version = v
                dataCodewords = BuildDataCodewords(payload, v, capacity)
                Exit For
            End If
        Next
        If version = 0 Then Throw New InvalidOperationException("QRコードの容量を超えています(短いID・名前で登録してください)")
        Dim ecLen = QrTable(version - 1, 0)
        Dim blocks As New List(Of Byte())()
        Dim ecBlocks As New List(Of Byte())()
        Dim pos = 0
        For g = 0 To 1
            Dim count = QrTable(version - 1, 1 + g * 2)
            Dim perBlock = QrTable(version - 1, 2 + g * 2)
            For b = 0 To count - 1
                Dim block(perBlock - 1) As Byte
                Array.Copy(dataCodewords, pos, block, 0, perBlock)
                pos += perBlock
                blocks.Add(block)
                ecBlocks.Add(RsComputeEc(block, ecLen))
            Next
        Next
        Dim finalBits As New List(Of Boolean)()
        Dim maxData = blocks.Max(Function(b) b.Length)
        For i = 0 To maxData - 1
            For Each block In blocks
                If i < block.Length Then AppendBits(finalBits, block(i), 8)
            Next
        Next
        For i = 0 To ecLen - 1
            For Each ec In ecBlocks
                AppendBits(finalBits, ec(i), 8)
            Next
        Next
        For i = 1 To RemainderBits(version - 1)
            finalBits.Add(False)
        Next
        Dim size = version * 4 + 17
        Dim modules(size - 1, size - 1) As Boolean
        Dim isFunction(size - 1, size - 1) As Boolean
        DrawFunctionPatterns(modules, isFunction, version)
        PlaceData(modules, isFunction, finalBits)
        DrawFormatInfo(modules, isFunction, 0)
        Return New QrCode With {.Version = version, .Size = size, .Modules = modules}
    End Function

    Private Function BuildDataCodewords(payload As Byte(), version As Integer, capacity As Integer) As Byte()
        Dim bits As New List(Of Boolean)()
        AppendBits(bits, &H4, 4)
        AppendBits(bits, payload.Length, If(version >= 10, 16, 8))
        For Each b In payload
            AppendBits(bits, b, 8)
        Next
        Dim capacityBits = capacity * 8
        Dim terminator = Math.Min(4, capacityBits - bits.Count)
        For i = 1 To terminator
            bits.Add(False)
        Next
        While bits.Count Mod 8 <> 0
            bits.Add(False)
        End While
        Dim pads = {&HEC, &H11}
        Dim padIndex = 0
        While bits.Count < capacityBits
            AppendBits(bits, pads(padIndex Mod 2), 8)
            padIndex += 1
        End While
        Dim result(capacity - 1) As Byte
        For i = 0 To capacity - 1
            Dim v = 0
            For j = 0 To 7
                v = (v << 1) Or If(bits(i * 8 + j), 1, 0)
            Next
            result(i) = CByte(v)
        Next
        Return result
    End Function

    Private Sub AppendBits(bits As List(Of Boolean), value As Integer, count As Integer)
        For i = count - 1 To 0 Step -1
            bits.Add(((value >> i) And 1) = 1)
        Next
    End Sub

    Private Sub SetFunction(modules As Boolean(,), isFunction As Boolean(,),
                            x As Integer, y As Integer, dark As Boolean)
        If x < 0 OrElse y < 0 OrElse x >= modules.GetLength(0) OrElse y >= modules.GetLength(1) Then Return
        modules(x, y) = dark
        isFunction(x, y) = True
    End Sub

    Private Sub DrawFunctionPatterns(modules As Boolean(,), isFunction As Boolean(,), version As Integer)
        Dim size = modules.GetLength(0)
        For i = 0 To size - 1
            SetFunction(modules, isFunction, i, 6, i Mod 2 = 0)
            SetFunction(modules, isFunction, 6, i, i Mod 2 = 0)
        Next
        DrawFinder(modules, isFunction, 3, 3)
        DrawFinder(modules, isFunction, size - 4, 3)
        DrawFinder(modules, isFunction, 3, size - 4)
        Dim centers = AlignCenters(version - 1)
        For Each cy In centers
            For Each cx In centers
                Dim overlapsFinder =
                    (cx <= 8 AndAlso cy <= 8) OrElse (cx >= size - 9 AndAlso cy <= 8) OrElse
                    (cx <= 8 AndAlso cy >= size - 9)
                If Not overlapsFinder Then DrawAlignment(modules, isFunction, cx, cy)
            Next
        Next
        For i = 0 To 8
            If i <> 6 Then
                SetFunction(modules, isFunction, i, 8, False)
                SetFunction(modules, isFunction, 8, i, False)
            End If
        Next
        For i = 0 To 7
            SetFunction(modules, isFunction, size - 1 - i, 8, False)
            SetFunction(modules, isFunction, 8, size - 1 - i, False)
        Next
        SetFunction(modules, isFunction, 8, size - 8, True)
        If version >= 7 Then
            Dim bits = VersionInfoBits(version)
            For i = 0 To 17
                Dim dark = ((bits >> i) And 1) = 1
                SetFunction(modules, isFunction, size - 11 + i Mod 3, i \ 3, dark)
                SetFunction(modules, isFunction, i \ 3, size - 11 + i Mod 3, dark)
            Next
        End If
    End Sub

    Private Function VersionInfoBits(version As Integer) As Integer
        Dim remainder = version
        For i = 0 To 11
            remainder = (remainder << 1) Xor If((remainder >> 11) <> 0, &H1F25, 0)
        Next
        Return (version << 12) Or (remainder And &HFFF)
    End Function

    Private Sub DrawFinder(modules As Boolean(,), isFunction As Boolean(,), cx As Integer, cy As Integer)
        For dy = -4 To 4
            For dx = -4 To 4
                Dim dist = Math.Max(Math.Abs(dx), Math.Abs(dy))
                SetFunction(modules, isFunction, cx + dx, cy + dy, dist <> 2 AndAlso dist <> 4)
            Next
        Next
    End Sub

    Private Sub DrawAlignment(modules As Boolean(,), isFunction As Boolean(,), cx As Integer, cy As Integer)
        For dy = -2 To 2
            For dx = -2 To 2
                SetFunction(modules, isFunction, cx + dx, cy + dy,
                            Math.Max(Math.Abs(dx), Math.Abs(dy)) <> 1)
            Next
        Next
    End Sub

    Private Sub PlaceData(modules As Boolean(,), isFunction As Boolean(,), bits As List(Of Boolean))
        Dim size = modules.GetLength(0)
        Dim bitIndex = 0
        Dim upward = True
        Dim x = size - 1
        While x >= 1
            If x = 6 Then x = 5
            For vert = 0 To size - 1
                Dim y = If(upward, size - 1 - vert, vert)
                For dx = 0 To 1
                    Dim xx = x - dx
                    If Not isFunction(xx, y) Then
                        Dim dark = bitIndex < bits.Count AndAlso bits(bitIndex)
                        bitIndex += 1
                        If (xx + y) Mod 2 = 0 Then dark = Not dark
                        modules(xx, y) = dark
                    End If
                Next
            Next
            upward = Not upward
            x -= 2
        End While
    End Sub

    Private Sub DrawFormatInfo(modules As Boolean(,), isFunction As Boolean(,), mask As Integer)
        Dim size = modules.GetLength(0)
        Dim data = mask
        Dim remainder = data
        For i = 0 To 9
            remainder = (remainder << 1) Xor If((remainder >> 9) <> 0, &H537, 0)
        Next
        Dim bits = ((data << 10) Or (remainder And &H3FF)) Xor &H5412
        For i = 0 To 14
            Dim dark = ((bits >> i) And 1) = 1
            If i < 6 Then
                SetFunction(modules, isFunction, 8, i, dark)
            ElseIf i = 6 Then
                SetFunction(modules, isFunction, 8, 7, dark)
            ElseIf i = 7 Then
                SetFunction(modules, isFunction, 8, 8, dark)
            ElseIf i = 8 Then
                SetFunction(modules, isFunction, 7, 8, dark)
            Else
                SetFunction(modules, isFunction, 14 - i, 8, dark)
            End If
            If i < 8 Then
                SetFunction(modules, isFunction, size - 1 - i, 8, dark)
            Else
                SetFunction(modules, isFunction, 8, size - 15 + i, dark)
            End If
        Next
        SetFunction(modules, isFunction, 8, size - 8, True)
    End Sub

    Public Function QrPngBytes(text As String, scale As Integer) As Byte()
        Dim qr = EncodeQr(text)
        Dim quiet = 4
        Dim px = (qr.Size + quiet * 2) * scale
        Using bmp As New Bitmap(px, px)
            Using g = Graphics.FromImage(bmp)
                g.Clear(Color.White)
                For y = 0 To qr.Size - 1
                    For x = 0 To qr.Size - 1
                        If qr.Modules(x, y) Then
                            g.FillRectangle(Brushes.Black,
                                (x + quiet) * scale, (y + quiet) * scale, scale, scale)
                        End If
                    Next
                Next
            End Using
            Using ms As New MemoryStream()
                bmp.Save(ms, ImageFormat.Png)
                Return ms.ToArray()
            End Using
        End Using
    End Function

    Public Function RenderEvidenceSheet(item As LedgerItem) As Bitmap
        Dim bmp As New Bitmap(1240, 1754)
        Using g = Graphics.FromImage(bmp)
            g.Clear(Color.White)
            Using titleFont As New Font("Yu Gothic UI", 44, FontStyle.Bold)
                g.DrawString("引っ越し写真台帳 証拠シート", titleFont, Brushes.Black, 70, 60)
            End Using
            Using font As New Font("Yu Gothic UI", 30)
                Dim lines = {
                    "ID: " & item.Id, "名前: " & item.Name, "部屋: " & item.Room,
                    "カテゴリ: " & item.Category, "状態: " & item.Condition,
                    "記録日: " & item.RecordedOn, "メモ: " & item.Memo}
                Dim y = 170
                For Each line In lines
                    g.DrawString(line, font, Brushes.Black, 70, y)
                    y += 56
                Next
            End Using
            Dim photoRect As New Rectangle(70, 620, 760, 760)
            g.DrawRectangle(Pens.Gray, photoRect)
            Dim drewPhoto = False
            If Not String.IsNullOrWhiteSpace(item.PhotoPath) AndAlso File.Exists(item.PhotoPath) Then
                Try
                    Using photo = Image.FromFile(item.PhotoPath)
                        g.DrawImage(photo, photoRect)
                    End Using
                    drewPhoto = True
                Catch
                    drewPhoto = False
                End Try
            End If
            If Not drewPhoto Then
                Using font As New Font("Yu Gothic UI", 28)
                    g.DrawString("(写真未登録)", font, Brushes.Gray, 330, 960)
                End Using
            End If
            Using qrBmp As New Bitmap(New MemoryStream(QrPngBytes(item.QrPayload(), 8)))
                g.DrawImage(qrBmp, 880, 620, 300, 300)
            End Using
            Using font As New Font("Yu Gothic UI", 24)
                g.DrawString(item.Id, font, Brushes.Black, 950, 940)
                g.DrawString("このシートは台帳の記録です。", font, Brushes.Gray, 70, 1650)
            End Using
        End Using
        Return bmp
    End Function

    Public Function ImagesToPdf(pages As List(Of Bitmap)) As Byte()
        If pages Is Nothing OrElse pages.Count = 0 Then
            Throw New InvalidOperationException("PDFにするページがありません")
        End If
        Dim jpegPages As New List(Of Byte())()
        For Each page In pages
            Using ms As New MemoryStream()
                page.Save(ms, ImageFormat.Jpeg)
                jpegPages.Add(ms.ToArray())
            End Using
        Next
        Dim objects As New List(Of Byte())()
        Dim pageIds As New List(Of Integer)()
        For i = 0 To pages.Count - 1
            pageIds.Add(3 + i * 3)
        Next
        objects.Add(Ascii("<< /Type /Catalog /Pages 2 0 R >>"))
        objects.Add(Ascii("<< /Type /Pages /Kids [" &
            String.Join(" ", pageIds.Select(Function(id) id.ToString() & " 0 R")) &
            "] /Count " & pages.Count.ToString() & " >>"))
        For i = 0 To pages.Count - 1
            Dim pageId = pageIds(i)
            Dim contentId = pageId + 1
            Dim imageId = pageId + 2
            objects.Add(Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] " &
                "/Resources << /XObject << /Im0 " & imageId.ToString() & " 0 R >> >> " &
                "/Contents " & contentId.ToString() & " 0 R >>"))
            objects.Add(StreamObject(Ascii("q 595 0 0 842 0 0 cm /Im0 Do Q"), ""))
            objects.Add(StreamObject(jpegPages(i),
                "/Type /XObject /Subtype /Image /Width " & pages(i).Width.ToString() &
                " /Height " & pages(i).Height.ToString() &
                " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode"))
        Next
        Using ms As New MemoryStream()
            WriteAscii(ms, "%PDF-1.4" & vbLf)
            Dim offsets As New List(Of Long)()
            For i = 0 To objects.Count - 1
                offsets.Add(ms.Position)
                WriteAscii(ms, (i + 1).ToString() & " 0 obj" & vbLf)
                ms.Write(objects(i), 0, objects(i).Length)
                WriteAscii(ms, vbLf & "endobj" & vbLf)
            Next
            Dim xrefPos = ms.Position
            WriteAscii(ms, "xref" & vbLf & "0 " & (objects.Count + 1).ToString() & vbLf)
            WriteAscii(ms, "0000000000 65535 f " & vbLf)
            For Each offset In offsets
                WriteAscii(ms, offset.ToString("0000000000") & " 00000 n " & vbLf)
            Next
            WriteAscii(ms, "trailer" & vbLf & "<< /Size " & (objects.Count + 1).ToString() &
                " /Root 1 0 R >>" & vbLf & "startxref" & vbLf & xrefPos.ToString() & vbLf & "%%EOF")
            Return ms.ToArray()
        End Using
    End Function

    Private Function StreamObject(data As Byte(), extraDict As String) As Byte()
        Using ms As New MemoryStream()
            WriteAscii(ms, "<< /Length " & data.Length.ToString() & " " & extraDict & " >>" & vbLf & "stream" & vbLf)
            ms.Write(data, 0, data.Length)
            WriteAscii(ms, vbLf & "endstream")
            Return ms.ToArray()
        End Using
    End Function

    Private Function Ascii(text As String) As Byte()
        Return Encoding.ASCII.GetBytes(text)
    End Function

    Private Sub WriteAscii(ms As MemoryStream, text As String)
        Dim bytes = Encoding.ASCII.GetBytes(text)
        ms.Write(bytes, 0, bytes.Length)
    End Sub

    Public Function DemoItems() As List(Of LedgerItem)
        Return New List(Of LedgerItem) From {
            New LedgerItem With {.Id = "BOX-001", .Name = "衣類(冬物)", .Room = "寝室",
                .Category = "箱", .Condition = "良好", .RecordedOn = "2026-12-18", .Memo = "ダミーデータ"},
            New LedgerItem With {.Id = "BOX-002", .Name = "食器セット", .Room = "キッチン",
                .Category = "割れ物", .Condition = "良好", .RecordedOn = "2026-12-18", .Memo = "緩衝材あり(ダミー)"},
            New LedgerItem With {.Id = "BOX-003", .Name = "本棚", .Room = "書斎",
                .Category = "家具", .Condition = "小傷あり", .RecordedOn = "2026-12-18", .Memo = "右側面に小傷(ダミー)"},
            New LedgerItem With {.Id = "BOX-004", .Name = "テレビ", .Room = "リビング",
                .Category = "家電", .Condition = "未確認", .RecordedOn = "2026-12-18", .Memo = "動作確認は搬出前(ダミー)"}}
    End Function
End Module
