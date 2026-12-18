Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Drawing
Imports System.Windows.Forms

' 自社広告バナー(無料版のみ)。
' 外部広告ネットワークはWindowsデスクトップ向けに実用的な選択肢がないため、
' 有料版と自社商品への導線を画面下部に表示する。通信は行わず、個人情報も送らない。
' クリックしたときだけ既定ブラウザでリンク先を開く。有料版にはこの部品を載せない。
Public Class HouseAdItem
    Public Property Text As String
    Public Property Url As String

    Public Sub New(text As String, url As String)
        Me.Text = text
        Me.Url = url
    End Sub
End Class

Public Module HouseAds
    ' 広告項目の検証。selftestから呼ぶ。
    Public Function Validate(items As List(Of HouseAdItem)) As List(Of String)
        Dim errors As New List(Of String)()
        If items Is Nothing OrElse items.Count = 0 Then
            errors.Add("広告項目が空です")
            Return errors
        End If
        For Each item In items
            If String.IsNullOrWhiteSpace(item.Text) Then errors.Add("広告文が空です")
            Dim uri As Uri = Nothing
            If Not Uri.TryCreate(item.Url, UriKind.Absolute, uri) OrElse uri.Scheme <> "https" Then
                errors.Add("広告URLがhttpsではありません: " & item.Url)
            End If
        Next
        Return errors
    End Function

    ' 全製品共通の自社広告(有料版の案内は各製品側で先頭に入れる)。
    Public Function CommonItems() As List(Of HouseAdItem)
        Return New List(Of HouseAdItem) From {
            New HouseAdItem("配信素材パック vol.1 背景・待機画面・透過フレーム全43点(980円) BOOTHで見る",
                            "https://yuta-vtuber.booth.pm/items/9425254"),
            New HouseAdItem("自宅サーバー構築パック Step3 外出先アクセス編(1,480円) BOOTHで見る",
                            "https://yuta-vtuber.booth.pm/items/9424712"),
            New HouseAdItem("大狼ユタの自宅ラボ 自宅サーバーとソフト制作のブログを読む",
                            "https://blog.s11410.com/"),
            New HouseAdItem("他の無料版・有料版ソフト一覧 BOOTHショップで見る",
                            "https://yuta-vtuber.booth.pm/")
        }
    End Function
End Module

Public Class HouseAdBanner
    Inherits Panel

    Private ReadOnly _items As List(Of HouseAdItem)
    Private ReadOnly _link As New LinkLabel()
    Private ReadOnly _timer As New Timer()
    Private _index As Integer = 0

    Public Sub New(items As List(Of HouseAdItem))
        _items = If(items, New List(Of HouseAdItem)())
        Dock = DockStyle.Bottom
        Height = 52
        BackColor = Color.FromArgb(245, 247, 250)
        BorderStyle = BorderStyle.FixedSingle
        AccessibleName = "広告"

        Dim badge As New Label With {
            .Text = "広告",
            .Dock = DockStyle.Left,
            .Width = 48,
            .TextAlign = ContentAlignment.MiddleCenter,
            .BorderStyle = BorderStyle.FixedSingle,
            .ForeColor = Color.FromArgb(90, 90, 90)}

        _link.Dock = DockStyle.Fill
        _link.Padding = New Padding(8, 4, 4, 4)
        _link.TextAlign = ContentAlignment.MiddleLeft
        _link.LinkBehavior = LinkBehavior.HoverUnderline
        AddHandler _link.LinkClicked, AddressOf OnLinkClicked

        Dim nextButton As New Button With {
            .Text = "次へ",
            .Dock = DockStyle.Right,
            .Width = 64}
        AddHandler nextButton.Click, Sub(s2, e) ShowNext()

        Controls.Add(_link)
        Controls.Add(badge)
        Controls.Add(nextButton)

        ShowCurrent()
        ' 操作の邪魔をしないよう、切り替えは30秒間隔にする。
        _timer.Interval = 30000
        AddHandler _timer.Tick, Sub(s, e) ShowNext()
        _timer.Start()
    End Sub

    Private Sub ShowCurrent()
        If _items.Count = 0 Then
            _link.Text = ""
            Return
        End If
        _link.Text = _items(_index Mod _items.Count).Text
    End Sub

    Private Sub ShowNext()
        If _items.Count = 0 Then Return
        _index = (_index + 1) Mod _items.Count
        ShowCurrent()
    End Sub

    Private Sub OnLinkClicked(sender As Object, e As LinkLabelLinkClickedEventArgs)
        If _items.Count = 0 Then Return
        Dim url = _items(_index Mod _items.Count).Url
        Try
            Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
        Catch
            ' ブラウザが開けなくても本体の動作には影響させない。
        End Try
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _timer.Dispose()
        MyBase.Dispose(disposing)
    End Sub
End Class
