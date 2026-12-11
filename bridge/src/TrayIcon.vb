' TrayIcon.vb - notification-area (system tray) icon for RaikiriBridge, using plain Win32
' (Windows Forms is not available under NativeAOT).
' SPDX-License-Identifier: GPL-2.0-or-later

Imports System.Runtime.InteropServices
Imports System.Threading
Imports RaikiriBridge.TrayNative

Friend NotInheritable Class TrayIcon

    Private Const WM_TRAYICON As UInteger = WM_APP + 1UI
    Private Const IconId As UInteger = 1UI
    Private Const RefreshTimerId As Integer = 1
    Private Const RefreshMs As UInteger = 2000UI
    Private Const CmdOpenLog As Integer = 1
    Private Const CmdExit As Integer = 2

    ' Win32 icon resource ID the VB compiler gives <ApplicationIcon>
    Private Const AppIconResourceId As Integer = 32512

    Private ReadOnly _wndProc As WndProcDelegate        ' kept alive: Windows holds a pointer to it
    Private ReadOnly _tooltip As Func(Of String)
    Private ReadOnly _menuLines As Func(Of String())
    Private ReadOnly _startupWarning As String
    Private ReadOnly _logPath As String
    Private ReadOnly _onExit As Action

    Private _hwnd As IntPtr
    Private _icon As IntPtr
    Private _taskbarCreated As UInteger
    Private _lastTip As String = ""
    Private _closeRequested As Integer

    ''' <param name="tooltip">Tooltip text, refreshed every 2 seconds (max 127 characters).</param>
    ''' <param name="menuLines">Status lines shown (greyed out) at the top of the right-click menu.</param>
    ''' <param name="startupWarning">If not Nothing, shown once as a notification when the icon appears.</param>
    ''' <param name="onExit">Called when the user picks Exit.</param>
    Public Sub New(tooltip As Func(Of String), menuLines As Func(Of String()), startupWarning As String, logPath As String, onExit As Action)
        _wndProc = AddressOf WndProc
        _tooltip = tooltip
        _menuLines = menuLines
        _startupWarning = startupWarning
        _logPath = logPath
        _onExit = onExit
    End Sub

    ''' <summary>
    ''' Creates the icon and runs the message loop on the calling thread until Close() is called.
    ''' Returns False without blocking if the tray icon could not be created.
    ''' </summary>
    Public Function Run() As Boolean
        Dim instance = GetModuleHandleW(IntPtr.Zero)
        Dim className = Marshal.StringToHGlobalUni("RaikiriBridgeTray")

        Try
            Dim wc As New WNDCLASSEXW With {
                .cbSize = CUInt(Marshal.SizeOf(Of WNDCLASSEXW)()),
                .lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                .hInstance = instance,
                .lpszClassName = className
            }

            If RegisterClassExW(wc) = 0 Then
                BridgeLog.Write($"Tray: RegisterClassEx failed ({Marshal.GetLastWin32Error()})")
                Return False
            End If

            ' A hidden top-level window rather than a message-only one: only top-level
            ' windows receive the TaskbarCreated broadcast after Explorer restarts.
            _hwnd = CreateWindowExW(0UI, className, IntPtr.Zero, 0UI, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero)

            If _hwnd = IntPtr.Zero Then
                BridgeLog.Write($"Tray: CreateWindowEx failed ({Marshal.GetLastWin32Error()})")
                Return False
            End If

            ' The bridge runs elevated; UIPI blocks messages from the (non-elevated) shell
            ' unless they are explicitly allowed.
            _taskbarCreated = RegisterWindowMessageW("TaskbarCreated")
            ChangeWindowMessageFilterEx(_hwnd, WM_TRAYICON, MSGFLT_ALLOW, IntPtr.Zero)
            ChangeWindowMessageFilterEx(_hwnd, _taskbarCreated, MSGFLT_ALLOW, IntPtr.Zero)

            _icon = LoadImageW(instance, New IntPtr(AppIconResourceId), IMAGE_ICON,
                               GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), LR_DEFAULTCOLOR)

            If _icon = IntPtr.Zero Then
                BridgeLog.Write("Tray: embedded icon not found, using the default application icon")
                _icon = LoadIconW(IntPtr.Zero, New IntPtr(IDI_APPLICATION))
            End If

            If Not AddIcon() Then
                BridgeLog.Write("Tray: Shell_NotifyIcon failed; running without a tray icon")
                DestroyWindow(_hwnd)
                _hwnd = IntPtr.Zero
                Return False
            End If

            If _startupWarning IsNot Nothing Then
                ShowNotification("RaikiriBridge", _startupWarning, NIIF_WARNING)
            End If

            SetTimer(_hwnd, New UIntPtr(CUInt(RefreshTimerId)), RefreshMs, IntPtr.Zero)

            ' Close() may have been called before the window existed
            If Volatile.Read(_closeRequested) <> 0 Then
                PostMessageW(_hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero)
            End If

            Dim message As MSG

            While GetMessageW(message, IntPtr.Zero, 0UI, 0UI) > 0
                TranslateMessage(message)
                DispatchMessageW(message)
            End While

            Return True
        Finally
            Marshal.FreeHGlobal(className)
        End Try
    End Function

    ''' <summary>Removes the icon and ends Run(). Safe to call from any thread.</summary>
    Public Sub Close()
        Volatile.Write(_closeRequested, 1)

        Dim hwnd = _hwnd

        If hwnd <> IntPtr.Zero Then
            PostMessageW(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero)
        End If
    End Sub

    Private Function WndProc(hWnd As IntPtr, msg As UInteger, wParam As IntPtr, lParam As IntPtr) As IntPtr
        ' Never let an exception unwind into Windows
        Try
            Select Case msg
                Case WM_TRAYICON
                    Dim mouseEvent = CUInt(lParam.ToInt64() And &HFFFFL)

                    If mouseEvent = WM_RBUTTONUP OrElse mouseEvent = WM_CONTEXTMENU Then
                        ShowMenu()
                    ElseIf mouseEvent = WM_LBUTTONDBLCLK Then
                        OpenLog()
                    End If

                    Return IntPtr.Zero

                Case WM_TIMER
                    RefreshTooltip()
                    Return IntPtr.Zero

                Case WM_CLOSE
                    KillTimer(hWnd, New UIntPtr(CUInt(RefreshTimerId)))
                    RemoveIcon()
                    DestroyWindow(hWnd)
                    Return IntPtr.Zero

                Case WM_DESTROY
                    _hwnd = IntPtr.Zero
                    PostQuitMessage(0)
                    Return IntPtr.Zero
            End Select

            If _taskbarCreated <> 0UI AndAlso msg = _taskbarCreated Then
                ' Explorer restarted: the icon is gone, add it again
                _lastTip = ""
                AddIcon()
                Return IntPtr.Zero
            End If
        Catch ex As Exception
            BridgeLog.Write("Tray: " & ex.Message)
        End Try

        Return DefWindowProcW(hWnd, msg, wParam, lParam)
    End Function

    Private Function NewData(flags As UInteger) As NOTIFYICONDATAW
        Return New NOTIFYICONDATAW With {
            .cbSize = NOTIFYICONDATAW_SIZE,
            .hWnd = _hwnd,
            .uID = IconId,
            .uFlags = flags,
            .uCallbackMessage = WM_TRAYICON,
            .hIcon = _icon,
            .szTip = "",
            .szInfo = "",
            .szInfoTitle = ""
        }
    End Function

    Private Function AddIcon() As Boolean
        Dim data = NewData(NIF_MESSAGE Or NIF_ICON Or NIF_TIP)
        _lastTip = Truncate(_tooltip(), 127)
        data.szTip = _lastTip

        Return Shell_NotifyIconW(NIM_ADD, data)
    End Function

    Private Sub RemoveIcon()
        Dim data = NewData(0UI)
        Shell_NotifyIconW(NIM_DELETE, data)
    End Sub

    Private Sub RefreshTooltip()
        Dim tip = Truncate(_tooltip(), 127)

        If tip <> _lastTip Then
            Dim data = NewData(NIF_TIP)
            data.szTip = tip

            If Shell_NotifyIconW(NIM_MODIFY, data) Then
                _lastTip = tip
            End If
        End If
    End Sub

    Private Sub ShowNotification(title As String, text As String, iconFlag As UInteger)
        Dim data = NewData(NIF_INFO)
        data.szInfoTitle = Truncate(title, 63)
        data.szInfo = Truncate(text, 255)
        data.dwInfoFlags = iconFlag
        Shell_NotifyIconW(NIM_MODIFY, data)
    End Sub

    Private Sub ShowMenu()
        Dim menu = CreatePopupMenu()

        Try
            For Each line In _menuLines()
                AppendMenuW(menu, MF_STRING Or MF_GRAYED, UIntPtr.Zero, line)
            Next

            AppendMenuW(menu, MF_SEPARATOR, UIntPtr.Zero, Nothing)
            AppendMenuW(menu, MF_STRING, New UIntPtr(CUInt(CmdOpenLog)), "Open log")
            AppendMenuW(menu, MF_STRING, New UIntPtr(CUInt(CmdExit)), "Exit")

            Dim pt As POINT
            GetCursorPos(pt)

            ' Required so the menu closes when the user clicks elsewhere
            SetForegroundWindow(_hwnd)

            Dim command = TrackPopupMenu(menu, TPM_RIGHTBUTTON Or TPM_RETURNCMD Or TPM_NONOTIFY, pt.X, pt.Y, 0, _hwnd, IntPtr.Zero)
            PostMessageW(_hwnd, 0UI, IntPtr.Zero, IntPtr.Zero)

            Select Case command
                Case CmdOpenLog
                    OpenLog()
                Case CmdExit
                    _onExit()
            End Select
        Finally
            DestroyMenu(menu)
        End Try
    End Sub

    Private Sub OpenLog()
        Try
            Process.Start(New ProcessStartInfo(_logPath) With {.UseShellExecute = True})
        Catch ex As Exception
            BridgeLog.Write("Tray: cannot open log: " & ex.Message)
        End Try
    End Sub

    Private Shared Function Truncate(text As String, maxLength As Integer) As String
        If text Is Nothing Then
            Return ""
        End If

        Return If(text.Length <= maxLength, text, text.Substring(0, maxLength))
    End Function

End Class
