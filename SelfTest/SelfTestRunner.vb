Imports System.IO
Imports System.Text

Public Module SelfTestRunner
    Private _pass As Integer
    Private _fail As Integer
    Private ReadOnly _lines As New List(Of String)()

    Private Sub Check(name As String, condition As Boolean)
        If condition Then
            _pass += 1 : _lines.Add("PASS: " & name)
        Else
            _fail += 1 : _lines.Add("FAIL: " & name)
        End If
    End Sub

    Public Function Run(outputDir As String) As Integer
        _pass = 0 : _fail = 0 : _lines.Clear()
        Directory.CreateDirectory(outputDir)
        Dim items = Engine.DemoItems()
        Check("ダミー4件", items.Count = 4)
        Check("全件バリデーションOK", items.All(Function(it) Engine.ValidateItem(it).Count = 0))
        Check("空名前はエラー", Engine.ValidateItem(
            New LedgerItem With {.Id = "BOX-009", .Name = "", .Room = "寝室"}).Count > 0)
        Check("不正カテゴリはエラー", Engine.ValidateItem(
            New LedgerItem With {.Id = "BOX-009", .Name = "x", .Room = "寝室", .Category = "不明"}).Count > 0)
        Check("次ID採番", Engine.NextId(items) = "BOX-005")
        Check("検索キッチン1件", Engine.Search(items, "キッチン").Count = 1)
        Check("検索空は全件", Engine.Search(items, "").Count = 4)
        Dim csv = Engine.ToCsv(items)
        Check("CSVヘッダー", csv.StartsWith("ID,名前,部屋,カテゴリ,状態,記録日,メモ"))
        Check("CSV行数", csv.Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries).Length = 5)
        Check("CSV引用符エスケープ", Engine.Csv("a,""b""") = """a,""""b""""""")
        Dim qr = Engine.EncodeQr(items(0).QrPayload())
        Check("QRサイズ=バージョン*4+17", qr.Size = qr.Version * 4 + 17)
        Check("QRファインダー左上中心が黒", qr.Modules(3, 3))
        Check("QRファインダー分離部が白", Not qr.Modules(7, 0))
        Check("QRダークモジュールが黒", qr.Modules(8, qr.Size - 8))
        Check("QRペイロード往復", ExtractPayload(qr) = items(0).QrPayload())
        Dim qrLong = Engine.EncodeQr(New String("A"c, 100))
        Check("QR長文100文字がバージョン6以上", qrLong.Version >= 6)
        Check("QR長文往復", ExtractPayload(qrLong) = New String("A"c, 100))
        Check("QR日本語往復", ExtractPayload(Engine.EncodeQr("引っ越し台帳テスト")) = "引っ越し台帳テスト")
        Dim png = Engine.QrPngBytes(items(0).QrPayload(), 6)
        Check("QR PNGシグネチャ", png.Length > 100 AndAlso png(0) = &H89 AndAlso png(1) = &H50)
        Using sheet = Engine.RenderEvidenceSheet(items(2))
            Dim pdf = Engine.ImagesToPdf(New List(Of Drawing.Bitmap) From {sheet})
            Dim pdfText = Encoding.ASCII.GetString(pdf)
            Check("PDFヘッダー", pdfText.StartsWith("%PDF-1.4"))
            Check("PDF画像オブジェクト", pdfText.Contains("/Subtype /Image"))
            Check("PDF EOF", pdfText.TrimEnd().EndsWith("%%EOF"))
            Check("PDFサイズ", pdf.Length > 10000)
            File.WriteAllBytes(Path.Combine(outputDir, "dummy-evidence.pdf"), pdf)
        End Using
        Dim dataPath = Path.Combine(outputDir, "dummy-ledger.json")
        LedgerStore.Save(items, dataPath)
        LedgerStore.Save(items, dataPath)
        Check("保存で.bak退避", File.Exists(dataPath & ".bak"))
        Check("読み戻し4件", LedgerStore.Load(dataPath).Count = 4)
        Dim first = Engine.WriteNewText(Path.Combine(outputDir, "out.txt"), "1")
        Dim second = Engine.WriteNewText(Path.Combine(outputDir, "out.txt"), "2")
        Check("書き出しは上書きしない", first <> second AndAlso File.ReadAllText(first) = "1")
        Check("広告項目が有効", HouseAds.Validate(HouseAds.CommonItems()).Count = 0)
        _lines.Insert(0, $"selftest: {_pass}/{_pass + _fail} passed (free)")
        File.WriteAllLines(Path.Combine(outputDir, "selftest-report.txt"), _lines)
        Console.WriteLine(_lines(0))
        Return If(_fail = 0, 0, 1)
    End Function

    ''' <summary>QRモジュールからマスク0を解除し、ジグザグ読みでペイロードを取り出す検証用デコーダ。</summary>
    Private Function ExtractPayload(qr As Engine.QrCode) As String
        Dim size = qr.Size
        Dim isFunction(size - 1, size - 1) As Boolean
        MarkFunction(isFunction, qr.Version)
        Dim bits As New List(Of Boolean)()
        Dim upward = True
        Dim x = size - 1
        While x >= 1
            If x = 6 Then x = 5
            For vert = 0 To size - 1
                Dim y = If(upward, size - 1 - vert, vert)
                For dx = 0 To 1
                    Dim xx = x - dx
                    If Not isFunction(xx, y) Then
                        Dim dark = qr.Modules(xx, y)
                        If (xx + y) Mod 2 = 0 Then dark = Not dark
                        bits.Add(dark)
                    End If
                Next
            Next
            upward = Not upward
            x -= 2
        End While
        Dim codewords As New List(Of Byte)()
        For i = 0 To bits.Count \ 8 - 1
            Dim v = 0
            For j = 0 To 7
                v = (v << 1) Or If(bits(i * 8 + j), 1, 0)
            Next
            codewords.Add(CByte(v))
        Next
        Dim table = {{10, 1, 16, 0, 0}, {16, 1, 28, 0, 0}, {26, 1, 44, 0, 0}, {18, 2, 32, 0, 0},
                     {24, 2, 43, 0, 0}, {16, 4, 27, 0, 0}, {18, 4, 31, 0, 0}, {22, 2, 38, 2, 39},
                     {22, 3, 36, 2, 37}, {26, 4, 43, 1, 44}}
        Dim vIdx = qr.Version - 1
        Dim blockSizes As New List(Of Integer)()
        For g = 0 To 1
            For b = 1 To table(vIdx, 1 + g * 2)
                blockSizes.Add(table(vIdx, 2 + g * 2))
            Next
        Next
        Dim dataTotal = blockSizes.Sum()
        Dim blocks = blockSizes.Select(Function(s) New Byte(s - 1) {}).ToList()
        Dim pos = 0
        For i = 0 To blockSizes.Max() - 1
            For b = 0 To blocks.Count - 1
                If i < blockSizes(b) Then
                    blocks(b)(i) = codewords(pos)
                    pos += 1
                End If
            Next
        Next
        Dim ecLen = table(vIdx, 0)
        Dim ecPos = dataTotal
        Dim ecBlocks = blockSizes.Select(Function(s) New Byte(ecLen - 1) {}).ToList()
        For i = 0 To ecLen - 1
            For b = 0 To blocks.Count - 1
                ecBlocks(b)(i) = codewords(ecPos)
                ecPos += 1
            Next
        Next
        For b = 0 To blocks.Count - 1
            If Not Engine.RsComputeEc(blocks(b), ecLen).SequenceEqual(ecBlocks(b)) Then Return "(EC不一致)"
        Next
        Dim data As New List(Of Byte)()
        For Each block In blocks
            data.AddRange(block)
        Next
        Dim stream As New List(Of Boolean)()
        For Each b In data
            For j = 7 To 0 Step -1
                stream.Add(((b >> j) And 1) = 1)
            Next
        Next
        Dim ReadBits = Function(start As Integer, count As Integer) As Integer
                           Dim v = 0
                           For j = 0 To count - 1
                               v = (v << 1) Or If(stream(start + j), 1, 0)
                           Next
                           Return v
                       End Function
        If ReadBits(0, 4) <> &H4 Then Return "(モード不正)"
        Dim lengthBits = If(qr.Version >= 10, 16, 8)
        Dim length = ReadBits(4, lengthBits)
        Dim payloadBytes As New List(Of Byte)()
        For i = 0 To length - 1
            payloadBytes.Add(CByte(ReadBits(4 + lengthBits + i * 8, 8)))
        Next
        Return Encoding.UTF8.GetString(payloadBytes.ToArray())
    End Function

    Private Sub MarkFunction(isFunction As Boolean(,), version As Integer)
        Dim size = isFunction.GetLength(0)
        Dim Mark = Sub(x As Integer, y As Integer)
                       If x >= 0 AndAlso y >= 0 AndAlso x < size AndAlso y < size Then isFunction(x, y) = True
                   End Sub
        For i = 0 To size - 1
            Mark(i, 6) : Mark(6, i)
        Next
        For Each center In {(3, 3), (size - 4, 3), (3, size - 4)}
            For dy = -4 To 4
                For dx = -4 To 4
                    Mark(center.Item1 + dx, center.Item2 + dy)
                Next
            Next
        Next
        Dim centersTable = {New Integer() {}, New Integer() {6, 18}, New Integer() {6, 22},
            New Integer() {6, 26}, New Integer() {6, 30}, New Integer() {6, 34},
            New Integer() {6, 22, 38}, New Integer() {6, 24, 42}, New Integer() {6, 26, 46},
            New Integer() {6, 28, 50}}
        For Each cy In centersTable(version - 1)
            For Each cx In centersTable(version - 1)
                Dim overlaps = (cx <= 8 AndAlso cy <= 8) OrElse (cx >= size - 9 AndAlso cy <= 8) OrElse
                               (cx <= 8 AndAlso cy >= size - 9)
                If Not overlaps Then
                    For dy = -2 To 2
                        For dx = -2 To 2
                            Mark(cx + dx, cy + dy)
                        Next
                    Next
                End If
            Next
        Next
        For i = 0 To 8
            Mark(i, 8) : Mark(8, i)
        Next
        For i = 0 To 7
            Mark(size - 1 - i, 8) : Mark(8, size - 1 - i)
        Next
        Mark(8, size - 8)
        If version >= 7 Then
            For i = 0 To 17
                Mark(size - 11 + i Mod 3, i \ 3)
                Mark(i \ 3, size - 11 + i Mod 3)
            Next
        End If
    End Sub
End Module
