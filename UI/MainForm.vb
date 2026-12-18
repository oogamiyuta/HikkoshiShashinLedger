Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

Public Class MainForm
    Inherits Form

    Private _items As New List(Of LedgerItem)()
    Private ReadOnly _grid As DataGridView = UiHelpers.MakeGrid(16, 16, 880, 300)
    Private ReadOnly _nameBox As TextBox = UiHelpers.MakeText(110, 340, 240)
    Private ReadOnly _roomBox As TextBox = UiHelpers.MakeText(110, 420, 140)
    Private ReadOnly _categoryBox As TextBox = UiHelpers.MakeText(330, 420, 110)
    Private ReadOnly _conditionBox As TextBox = UiHelpers.MakeText(520, 420, 110)
    Private ReadOnly _memoBox As TextBox = UiHelpers.MakeText(110, 380, 240)
    Private ReadOnly _searchBox As TextBox = UiHelpers.MakeText(470, 340, 200)
    Private ReadOnly _result As TextBox = UiHelpers.MakeText(16, 496, 880, True, 80)

    Public Sub New()
        Text = Edition.AppName & " " & Edition.VersionText
        ClientSize = New Size(920, 640)
        Font = New Font("Yu Gothic UI", 10)
        Controls.Add(_grid)
        Controls.Add(UiHelpers.MakeLabel("名前", 16, 340, 80))
        Controls.Add(_nameBox)
        _roomBox.Text = "寝室" : Controls.Add(UiHelpers.MakeLabel("部屋", 16, 420, 80)) : Controls.Add(_roomBox)
        _categoryBox.Text = "箱" : Controls.Add(UiHelpers.MakeLabel("カテゴリ", 264, 420, 64)) : Controls.Add(_categoryBox)
        _conditionBox.Text = "未確認" : Controls.Add(UiHelpers.MakeLabel("状態", 454, 420, 64)) : Controls.Add(_conditionBox)
        Controls.Add(UiHelpers.MakeLabel("メモ", 16, 380, 80))
        Controls.Add(_memoBox)
        Controls.Add(UiHelpers.MakeLabel("検索", 420, 340, 50))
        Controls.Add(_searchBox)
        Dim addButton = UiHelpers.MakeButton("登録する", 660, 416, 140)
        AddHandler addButton.Click, AddressOf OnAdd
        Controls.Add(addButton)
        Dim searchButton = UiHelpers.MakeButton("検索", 690, 336, 110)
        AddHandler searchButton.Click, Sub(s, e) RefreshGrid(Engine.Search(_items, _searchBox.Text))
        Controls.Add(searchButton)
        Dim qrButton = UiHelpers.MakeButton("選択行のQRラベルPNG", 16, 456, 200)
        AddHandler qrButton.Click, AddressOf OnQr
        Controls.Add(qrButton)
        Dim pdfButton = UiHelpers.MakeButton("選択行の証拠PDF", 230, 456, 180)
        AddHandler pdfButton.Click, AddressOf OnPdf
        Controls.Add(pdfButton)
        Dim csvButton = UiHelpers.MakeButton("CSV出力", 424, 456, 130)
        AddHandler csvButton.Click, AddressOf OnCsv
        Controls.Add(csvButton)
        _result.ReadOnly = True
        Controls.Add(_result)
        Controls.Add(New HouseAdBanner(
            New List(Of HouseAdItem) From {
                New HouseAdItem("広告: 引っ越し写真台帳 Pro(980円) 一括登録・ラベルシート・集計レポートはBOOTHで",
                                "https://yuta-vtuber.booth.pm/")
            }.Concat(HouseAds.CommonItems()).ToList()))
        Try
            _items = LedgerStore.Load(LedgerStore.DefaultDataPath())
        Catch
            _items = New List(Of LedgerItem)()
        End Try
        RefreshGrid(_items)
        ShowResult("箱・家具を登録すると、QRラベルと証拠PDFを作れます。写真はパス参照のみで、実ファイルは移動・削除しません。")
    End Sub

    Public Sub LoadDemoData()
        _items = Engine.DemoItems()
        RefreshGrid(_items)
        ShowResult("ダミーデータ表示中です(実データではありません)。")
    End Sub

    Private Sub RefreshGrid(items As List(Of LedgerItem))
        UiHelpers.SetGrid(_grid, {"ID", "名前", "部屋", "カテゴリ", "状態", "記録日", "メモ"},
            items.Select(Function(it) New String() {it.Id, it.Name, it.Room, it.Category,
                it.Condition, it.RecordedOn, it.Memo}).ToList())
    End Sub

    Private Function SelectedItem() As LedgerItem
        If _grid.CurrentRow Is Nothing Then Return Nothing
        Dim id = Convert.ToString(_grid.CurrentRow.Cells(0).Value)
        Return _items.FirstOrDefault(Function(it) it.Id = id)
    End Function

    Private Sub OnAdd(sender As Object, e As EventArgs)
        Dim item As New LedgerItem With {
            .Id = Engine.NextId(_items), .Name = _nameBox.Text.Trim(),
            .Room = _roomBox.Text.Trim(),
            .Category = _categoryBox.Text.Trim(),
            .Condition = _conditionBox.Text.Trim(),
            .Memo = _memoBox.Text.Trim(),
            .RecordedOn = DateTime.Today.ToString("yyyy-MM-dd")}
        Dim errors = Engine.ValidateItem(item)
        If errors.Count > 0 Then
            ShowResult("登録できません: " & String.Join(" / ", errors))
            Return
        End If
        _items.Add(item)
        LedgerStore.Save(_items, LedgerStore.DefaultDataPath())
        RefreshGrid(_items)
        ShowResult("登録しました: " & item.Id & " " & item.Name)
    End Sub

    Private Function OutputDir() As String
        Dim dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "HikkoshiShashinLedger")
        Directory.CreateDirectory(dir)
        Return dir
    End Function

    Private Sub OnQr(sender As Object, e As EventArgs)
        Dim item = SelectedItem()
        If item Is Nothing Then ShowResult("行を選択してください") : Return
        Dim outPath = Engine.WriteNewBytes(
            Path.Combine(OutputDir(), item.Id & "-qr.png"), Engine.QrPngBytes(item.QrPayload(), 10))
        ShowResult("QRラベルを書き出しました(上書きなし): " & outPath)
    End Sub

    Private Sub OnPdf(sender As Object, e As EventArgs)
        Dim item = SelectedItem()
        If item Is Nothing Then ShowResult("行を選択してください") : Return
        Using sheet = Engine.RenderEvidenceSheet(item)
            Dim outPath = Engine.WriteNewBytes(
                Path.Combine(OutputDir(), item.Id & "-evidence.pdf"),
                Engine.ImagesToPdf(New List(Of Bitmap) From {sheet}))
            ShowResult("証拠PDFを書き出しました(上書きなし): " & outPath)
        End Using
    End Sub

    Private Sub OnCsv(sender As Object, e As EventArgs)
        Dim outPath = Engine.WriteNewText(Path.Combine(OutputDir(), "ledger.csv"), Engine.ToCsv(_items))
        ShowResult("CSVを書き出しました(上書きなし): " & outPath)
    End Sub

    Private Sub ShowResult(text As String)
        _result.Text = text
    End Sub
End Class
