Imports System.IO
Imports System.Net
Imports System.Net.Sockets
Imports System.Security.Principal
Imports System.Text
Imports System.Threading

Module Program

    Private Const BridgeVersion As String = "1.0.0"
    Private Const BridgePort As Integer = 29170          ' UDP frames and HTTP status, 127.0.0.1 only
    Private Const MinSendIntervalMs As Integer = 16      ' cap at ~60 frames per second

    ' UDP frame from the plugin (45 bytes): 'R' 'K' 0x01, then 14 x (R, G, B),
    ' LED 0 = left end (top of the bolt)
    Private Const FrameMagic0 As Byte = &H52
    Private Const FrameMagic1 As Byte = &H4B
    Private Const FrameCmdSetLeds As Byte = &H1
    Private ReadOnly FrameSize As Integer = 3 + RaikiriGip.LedCount * 3

    Private Const InstanceMutexName As String = "Local\RaikiriBridge.Instance"
    Private Const StopEventName As String = "Local\RaikiriBridge.Stop"

    Private Running As Boolean = True
    Private Elevated As Boolean

    Private ReadOnly PendingLock As New Object()
    Private ReadOnly PendingSignal As New AutoResetEvent(False)
    Private ReadOnly PendingRgb(RaikiriGip.LedCount * 3 - 1) As Byte
    Private Pending As Boolean

    Function Main(args As String()) As Integer
        If args.Contains("--stop") Then
            Dim stopHandle As EventWaitHandle = Nothing

            If EventWaitHandle.TryOpenExisting(StopEventName, stopHandle) Then
                stopHandle.Set()
                stopHandle.Dispose()
            End If

            Return 0
        End If

        Dim useConsole = args.Contains("--console")

        If useConsole Then
            NativeMethods.AllocConsole()
        End If

        ' A non-elevated copy is denied access to an elevated bridge's mutex rather than
        ' told it exists; treat both as "already running".
        Dim instance As Mutex = Nothing
        Dim createdNew As Boolean

        Try
            instance = New Mutex(True, InstanceMutexName, createdNew)
        Catch ex As UnauthorizedAccessException
            createdNew = False
        End Try

        If Not createdNew Then
            If useConsole Then
                Console.WriteLine("RaikiriBridge is already running.")
            End If

            Return 1
        End If

        BridgeLog.Open(LogPath(), useConsole)

        Elevated = New WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)

        BridgeLog.Write($"RaikiriBridge {BridgeVersion} starting, listening on 127.0.0.1:{BridgePort}")

        ' Windows.Gaming.Input drops messages from non-elevated processes without window
        ' focus. The bridge never has a focused window, so it must run elevated.
        If Not Elevated Then
            BridgeLog.Write("WARNING: not running as administrator. Windows will drop lighting updates because the bridge has no focused window. Run it elevated (see scripts\install.ps1).")
        End If

        Dim udp As UdpClient
        Dim http As TcpListener

        Try
            udp = New UdpClient(New IPEndPoint(IPAddress.Loopback, BridgePort))
            http = New TcpListener(IPAddress.Loopback, BridgePort)
            http.Start()
        Catch ex As SocketException
            BridgeLog.Write($"Another program is using port {BridgePort} ({ex.SocketErrorCode}); exiting")
            Return 1
        End Try

        If Not RaikiriGip.Start() Then
            Return 1
        End If

        Using stopEvent As New EventWaitHandle(False, EventResetMode.ManualReset, StopEventName)
            Dim sender As New Thread(AddressOf SenderLoop) With {.IsBackground = True, .Name = "Sender"}
            Dim receiver As New Thread(Sub() UdpLoop(udp)) With {.IsBackground = True, .Name = "UDP"}
            Dim status As New Thread(Sub() HttpLoop(http)) With {.IsBackground = True, .Name = "HTTP"}

            sender.Start()
            receiver.Start()
            status.Start()

            If useConsole Then
                Console.WriteLine("Running. Use Exit in the tray icon menu, close this window, or run ""RaikiriBridge.exe --stop"".")
            End If

            ' The tray icon's message loop runs on this thread until the stop event is set,
            ' either by its Exit menu item or by "RaikiriBridge.exe --stop".
            Dim tray As New TrayIcon(AddressOf TrayTooltip,
                                     AddressOf TrayMenuLines,
                                     If(Elevated, Nothing, "Not running as administrator: Windows will drop lighting updates. Run scripts\install.ps1 to start the bridge elevated."),
                                     LogPath(),
                                     Sub() stopEvent.Set())

            Dim stopWatcher As New Thread(Sub()
                                              stopEvent.WaitOne()
                                              tray.Close()
                                          End Sub) With {.IsBackground = True, .Name = "StopWatcher"}
            stopWatcher.Start()

            If Not tray.Run() Then
                stopEvent.WaitOne()
            End If

            BridgeLog.Write("Stopping")

            Volatile.Write(Running, False)
            PendingSignal.Set()
            udp.Dispose()
            http.Stop()

            sender.Join(1000)
            receiver.Join(1000)
            status.Join(1000)
        End Using

        instance.ReleaseMutex()
        instance.Dispose()

        Return 0
    End Function

    Private Function TrayTooltip() As String
        Dim state = If(RaikiriGip.IsConnected, "Raikiri Pro connected", "waiting for Raikiri Pro (USB)")

        Return $"RaikiriBridge - {state}" & If(Elevated, "", " - NOT elevated")
    End Function

    Private Function TrayMenuLines() As String()
        Return {
            $"RaikiriBridge {BridgeVersion}",
            If(RaikiriGip.IsConnected,
               $"Raikiri Pro connected, firmware {RaikiriGip.FirmwareVersion}",
               "Raikiri Pro not connected (USB cable required)"),
            If(Elevated,
               "Running as administrator",
               "NOT running as administrator: lighting is dropped"),
            $"Listening on 127.0.0.1:{BridgePort}"
        }
    End Function

    Private Function LogPath() As String
        Dim dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RaikiriBridge")
        Directory.CreateDirectory(dir)

        Return Path.Combine(dir, "bridge.log")
    End Function

    ''' <summary>
    ''' Forwards the newest frame, at most one every MinSendIntervalMs, so a fast plugin
    ''' cannot flood the controller. Frames in between are coalesced.
    ''' </summary>
    Private Sub SenderLoop()
        Dim rgb(RaikiriGip.LedCount * 3 - 1) As Byte

        While Volatile.Read(Running)
            PendingSignal.WaitOne()

            Dim haveFrame As Boolean

            SyncLock PendingLock
                haveFrame = Pending

                If haveFrame Then
                    Buffer.BlockCopy(PendingRgb, 0, rgb, 0, rgb.Length)
                    Pending = False
                End If
            End SyncLock

            If Not haveFrame OrElse Not Volatile.Read(Running) Then
                Continue While
            End If

            RaikiriGip.SetLeds(rgb)

            Thread.Sleep(MinSendIntervalMs)
        End While
    End Sub

    Private Sub UdpLoop(udp As UdpClient)
        Dim remote As New IPEndPoint(IPAddress.Any, 0)

        While Volatile.Read(Running)
            Dim data As Byte()

            Try
                data = udp.Receive(remote)
            Catch ex As ObjectDisposedException
                Exit While
            Catch ex As SocketException
                If Volatile.Read(Running) Then
                    BridgeLog.Write($"UDP receive error {ex.SocketErrorCode}")
                    Thread.Sleep(100)
                End If

                Continue While
            End Try

            If data.Length <> FrameSize OrElse data(0) <> FrameMagic0 OrElse data(1) <> FrameMagic1 OrElse data(2) <> FrameCmdSetLeds Then
                Continue While
            End If

            SyncLock PendingLock
                Buffer.BlockCopy(data, 3, PendingRgb, 0, PendingRgb.Length)
                Pending = True
            End SyncLock

            PendingSignal.Set()
        End While
    End Sub

    ''' <summary>HTTP status endpoint used by the plugin's discovery: GET /info returns JSON.</summary>
    Private Function InfoJson() As String
        Return "{""bridge"":""RaikiriBridge"",""version"":""" & BridgeVersion & """," &
               """elevated"":" & If(Elevated, "true", "false") & "," &
               """connected"":" & If(RaikiriGip.IsConnected, "true", "false") & "," &
               """firmware"":""" & RaikiriGip.FirmwareVersion & """," &
               """leds"":" & RaikiriGip.LedCount & "," &
               """udpPort"":" & BridgePort & "}"
    End Function

    Private Sub HttpLoop(listener As TcpListener)
        While Volatile.Read(Running)
            Dim client As TcpClient

            Try
                client = listener.AcceptTcpClient()
            Catch ex As SocketException
                Exit While
            Catch ex As ObjectDisposedException
                Exit While
            Catch ex As InvalidOperationException
                Exit While
            End Try

            Using client
                Try
                    client.ReceiveTimeout = 2000
                    client.SendTimeout = 2000

                    Dim stream = client.GetStream()
                    Dim request(2047) As Byte
                    Dim received = stream.Read(request, 0, request.Length)
                    Dim requestLine = Encoding.ASCII.GetString(request, 0, received)

                    Dim status As String
                    Dim body As String

                    If requestLine.StartsWith("GET /info", StringComparison.Ordinal) Then
                        status = "200 OK"
                        body = InfoJson()
                    Else
                        status = "404 Not Found"
                        body = "{}"
                    End If

                    Dim bodyBytes = Encoding.ASCII.GetBytes(body)
                    Dim header = $"HTTP/1.1 {status}" & vbCrLf &
                                 "Content-Type: application/json" & vbCrLf &
                                 "Access-Control-Allow-Origin: *" & vbCrLf &
                                 "Cache-Control: no-store" & vbCrLf &
                                 "Connection: close" & vbCrLf &
                                 $"Content-Length: {bodyBytes.Length}" & vbCrLf & vbCrLf

                    Dim headerBytes = Encoding.ASCII.GetBytes(header)
                    stream.Write(headerBytes, 0, headerBytes.Length)
                    stream.Write(bodyBytes, 0, bodyBytes.Length)
                Catch ex As IOException
                Catch ex As SocketException
                End Try
            End Using
        End While
    End Sub

End Module
