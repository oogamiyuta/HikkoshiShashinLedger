Imports System.IO

Public Module Diagnostics
    Public Function SaveCrashLog(ex As Exception) As String
        Try
            Dim dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Edition.DataFolderName, "logs")
            Directory.CreateDirectory(dir)
            Dim logFile = Path.Combine(dir, "crash-" & DateTime.Now.ToString("yyyyMMdd-HHmmss") & ".log")
            File.WriteAllText(logFile, ex.ToString())
            Return logFile
        Catch
            Return ""
        End Try
    End Function
End Module
