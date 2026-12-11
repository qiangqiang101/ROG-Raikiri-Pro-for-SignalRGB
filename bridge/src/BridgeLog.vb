Imports System.IO

Friend Module BridgeLog

    Private ReadOnly LogLock As New Object()
    Private Writer As StreamWriter
    Private ToConsole As Boolean

    Public Sub Open(path As String, console As Boolean)
        SyncLock LogLock
            Writer?.Dispose()
            Writer = New StreamWriter(path, append:=False) With {.AutoFlush = True}
            ToConsole = console
        End SyncLock
    End Sub

    Public Sub Write(message As String)
        Dim line = $"{DateTime.Now:HH:mm:ss.fff} {message}"

        SyncLock LogLock
            Try
                Writer?.WriteLine(line)
            Catch ex As IOException
            End Try

            If ToConsole Then
                System.Console.WriteLine(line)
            End If
        End SyncLock
    End Sub

End Module
