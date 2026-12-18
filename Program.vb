Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Windows.Forms

Public Module Program
    ''' <summary>
    ''' 通常起動: GUI表示。--selftest [出力フォルダ]: 自動検証(全合格で終了コード0)。
    ''' --screenshot &lt;png&gt;: ダミーデータ表示の画面画像を保存して終了(商品画像用)。
    ''' </summary>
    <STAThread>
    Public Function Main(args As String()) As Integer
        Dim selfTestDir As String = Nothing
        Dim shotPath As String = Nothing
        Dim i As Integer = 0
        While i < args.Length
            If args(i) = "--selftest" Then
                selfTestDir = If(i + 1 < args.Length AndAlso Not args(i + 1).StartsWith("--"),
                                 args(i + 1), "selftest-output")
                i += 1
            ElseIf args(i) = "--screenshot" AndAlso i + 1 < args.Length Then
                shotPath = args(i + 1)
                i += 1
            End If
            i += 1
        End While
        If selfTestDir IsNot Nothing Then Return SelfTestRunner.Run(selfTestDir)
        Application.SetHighDpiMode(HighDpiMode.SystemAware)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        AddHandler Application.ThreadException, Sub(sender, e) HandleCrash(e.Exception)
        AddHandler AppDomain.CurrentDomain.UnhandledException,
            Sub(sender, e) HandleCrash(TryCast(e.ExceptionObject, Exception))
        Dim form As New MainForm()
        If shotPath IsNot Nothing Then
            form.LoadDemoData()
            form.Show()
            Application.DoEvents()
            Threading.Thread.Sleep(700)
            Application.DoEvents()
            Using bmp As New Bitmap(form.Width, form.Height)
                form.DrawToBitmap(bmp, New Rectangle(0, 0, form.Width, form.Height))
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(shotPath)))
                bmp.Save(shotPath, ImageFormat.Png)
            End Using
            form.Close()
            Return 0
        End If
        Application.Run(form)
        Return 0
    End Function

    Private Sub HandleCrash(ex As Exception)
        If ex Is Nothing Then Return
        Dim logPath = Diagnostics.SaveCrashLog(ex)
        MessageBox.Show($"予期しないエラーが発生しました。{vbLf}{ex.Message}{vbLf}{vbLf}" &
            $"クラッシュログ: {If(String.IsNullOrEmpty(logPath), "(保存できませんでした)", logPath)}",
            "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error)
    End Sub
End Module
