Imports System.IO
Imports System.Text.Json

''' <summary>引っ越し写真台帳の1件(箱・家具)。写真はパス参照のみで、実ファイルは移動・削除しない。</summary>
Public Class LedgerItem
    Public Property Id As String = ""
    Public Property Name As String = ""
    Public Property Room As String = ""
    Public Property Category As String = "箱"
    Public Property Condition As String = "未確認"
    Public Property PhotoPath As String = ""
    Public Property Memo As String = ""
    Public Property RecordedOn As String = ""

    Public Function QrPayload() As String
        Return "HIKKOSHI-LEDGER|" & Id & "|" & Name & "|" & Room & "|" & Category
    End Function
End Class

Public Module LedgerStore
    Private ReadOnly JsonOptions As New JsonSerializerOptions With {.WriteIndented = True}

    Public Function DefaultDataPath() As String
        Dim dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Edition.DataFolderName)
        Directory.CreateDirectory(dir)
        Return Path.Combine(dir, "ledger.json")
    End Function

    ''' <summary>保存する。既存ファイルは .bak に退避してから書き、上書きで失わない。</summary>
    Public Sub Save(items As List(Of LedgerItem), path As String)
        Directory.CreateDirectory(IO.Path.GetDirectoryName(IO.Path.GetFullPath(path)))
        If File.Exists(path) Then
            File.Copy(path, path & ".bak", True)
        End If
        File.WriteAllText(path, JsonSerializer.Serialize(items, JsonOptions))
    End Sub

    Public Function Load(path As String) As List(Of LedgerItem)
        If Not File.Exists(path) Then Return New List(Of LedgerItem)()
        Dim items = JsonSerializer.Deserialize(Of List(Of LedgerItem))(File.ReadAllText(path))
        Return If(items, New List(Of LedgerItem)())
    End Function

    ''' <summary>既存ファイルと衝突しない新規パスを返す(上書きしない)。</summary>
    Public Function UniquePath(path As String) As String
        If Not File.Exists(path) Then Return path
        Dim dir = IO.Path.GetDirectoryName(path)
        Dim stem = IO.Path.GetFileNameWithoutExtension(path)
        Dim ext = IO.Path.GetExtension(path)
        Dim n = 2
        While True
            Dim candidate = IO.Path.Combine(dir, stem & "-" & n.ToString() & ext)
            If Not File.Exists(candidate) Then Return candidate
            n += 1
        End While
        Return path
    End Function
End Module
