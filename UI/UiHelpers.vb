Imports System.Drawing
Imports System.Windows.Forms

' 画面部品の共通生成(UI層のみ)。
Public Module UiHelpers
    Public Function MakeLabel(text As String, x As Integer, y As Integer, w As Integer) As Label
        Return New Label With {.Text = text, .Location = New Point(x, y),
            .Size = New Size(w, 22), .TextAlign = ContentAlignment.MiddleLeft}
    End Function

    Public Function MakeText(x As Integer, y As Integer, w As Integer,
                             Optional multiline As Boolean = False,
                             Optional h As Integer = 24) As TextBox
        Dim t As New TextBox With {.Location = New Point(x, y), .Size = New Size(w, h)}
        If multiline Then
            t.Multiline = True
            t.ScrollBars = ScrollBars.Vertical
            t.AcceptsReturn = True
        End If
        Return t
    End Function

    Public Function MakeButton(text As String, x As Integer, y As Integer, w As Integer) As Button
        Return New Button With {.Text = text, .Location = New Point(x, y), .Size = New Size(w, 30)}
    End Function

    Public Function MakeGrid(x As Integer, y As Integer, w As Integer, h As Integer) As DataGridView
        Return New DataGridView With {
            .Location = New Point(x, y), .Size = New Size(w, h),
            .ReadOnly = True, .AllowUserToAddRows = False, .AllowUserToDeleteRows = False,
            .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            .RowHeadersVisible = False, .BackgroundColor = Color.White}
    End Function

    Public Sub SetGrid(g As DataGridView, headers As String(), rows As List(Of String()))
        g.Columns.Clear()
        g.Rows.Clear()
        For Each h In headers
            g.Columns.Add(h, h)
        Next
        For Each r In rows
            g.Rows.Add(r)
        Next
    End Sub
End Module
