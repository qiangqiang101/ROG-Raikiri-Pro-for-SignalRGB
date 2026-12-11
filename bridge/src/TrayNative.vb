' TrayNative.vb - Win32 window, menu and notification-area imports for the tray icon
' SPDX-License-Identifier: GPL-2.0-or-later

Imports System.Runtime.InteropServices

Friend Module TrayNative

    ' Window messages
    Public Const WM_DESTROY As UInteger = &H2UI
    Public Const WM_CLOSE As UInteger = &H10UI
    Public Const WM_TIMER As UInteger = &H113UI
    Public Const WM_LBUTTONDBLCLK As UInteger = &H203UI
    Public Const WM_RBUTTONUP As UInteger = &H205UI
    Public Const WM_CONTEXTMENU As UInteger = &H7BUI
    Public Const WM_APP As UInteger = &H8000UI

    ' Shell_NotifyIcon
    Public Const NIM_ADD As UInteger = &H0UI
    Public Const NIM_MODIFY As UInteger = &H1UI
    Public Const NIM_DELETE As UInteger = &H2UI
    Public Const NIF_MESSAGE As UInteger = &H1UI
    Public Const NIF_ICON As UInteger = &H2UI
    Public Const NIF_TIP As UInteger = &H4UI
    Public Const NIF_INFO As UInteger = &H10UI
    Public Const NIIF_INFO As UInteger = &H1UI
    Public Const NIIF_WARNING As UInteger = &H2UI

    ' Menus
    Public Const MF_STRING As UInteger = &H0UI
    Public Const MF_GRAYED As UInteger = &H1UI
    Public Const MF_SEPARATOR As UInteger = &H800UI
    Public Const TPM_RIGHTBUTTON As UInteger = &H2UI
    Public Const TPM_RETURNCMD As UInteger = &H100UI
    Public Const TPM_NONOTIFY As UInteger = &H80UI

    ' Icons
    Public Const IMAGE_ICON As UInteger = 1UI
    Public Const LR_DEFAULTCOLOR As UInteger = &H0UI
    Public Const SM_CXSMICON As Integer = 49
    Public Const SM_CYSMICON As Integer = 50
    Public Const IDI_APPLICATION As Integer = 32512

    ' UIPI: let the (non-elevated) shell send messages to the elevated bridge's window
    Public Const MSGFLT_ALLOW As UInteger = 1UI

    <UnmanagedFunctionPointer(CallingConvention.Winapi)>
    Public Delegate Function WndProcDelegate(hWnd As IntPtr, msg As UInteger, wParam As IntPtr, lParam As IntPtr) As IntPtr

    <StructLayout(LayoutKind.Sequential)>
    Public Structure WNDCLASSEXW
        Public cbSize As UInteger
        Public style As UInteger
        Public lpfnWndProc As IntPtr
        Public cbClsExtra As Integer
        Public cbWndExtra As Integer
        Public hInstance As IntPtr
        Public hIcon As IntPtr
        Public hCursor As IntPtr
        Public hbrBackground As IntPtr
        Public lpszMenuName As IntPtr
        Public lpszClassName As IntPtr
        Public hIconSm As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Public Structure POINT
        Public X As Integer
        Public Y As Integer
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Public Structure MSG
        Public hwnd As IntPtr
        Public message As UInteger
        Public wParam As IntPtr
        Public lParam As IntPtr
        Public time As UInteger
        Public pt As POINT
        Public lPrivate As UInteger
    End Structure

    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Public Structure NOTIFYICONDATAW
        Public cbSize As UInteger
        Public hWnd As IntPtr
        Public uID As UInteger
        Public uFlags As UInteger
        Public uCallbackMessage As UInteger
        Public hIcon As IntPtr
        <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=128)> Public szTip As String
        Public dwState As UInteger
        Public dwStateMask As UInteger
        <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=256)> Public szInfo As String
        Public uVersion As UInteger
        <MarshalAs(UnmanagedType.ByValTStr, SizeConst:=64)> Public szInfoTitle As String
        Public dwInfoFlags As UInteger
        Public guidItem As Guid
        Public hBalloonIcon As IntPtr
    End Structure

    ' sizeof(NOTIFYICONDATAW) on x64 (full Vista+ layout)
    Public Const NOTIFYICONDATAW_SIZE As UInteger = 976UI

    <DllImport("kernel32.dll")>
    Public Function GetModuleHandleW(moduleName As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function RegisterClassExW(ByRef wndClass As WNDCLASSEXW) As UShort
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function CreateWindowExW(exStyle As UInteger, className As IntPtr, windowName As IntPtr, style As UInteger,
                                    x As Integer, y As Integer, width As Integer, height As Integer,
                                    parent As IntPtr, menu As IntPtr, instance As IntPtr, param As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Public Function DefWindowProcW(hWnd As IntPtr, msg As UInteger, wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Public Function DestroyWindow(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function GetMessageW(ByRef message As MSG, hWnd As IntPtr, filterMin As UInteger, filterMax As UInteger) As Integer
    End Function

    <DllImport("user32.dll")>
    Public Function TranslateMessage(ByRef message As MSG) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function DispatchMessageW(ByRef message As MSG) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Public Function PostMessageW(hWnd As IntPtr, msg As UInteger, wParam As IntPtr, lParam As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Public Sub PostQuitMessage(exitCode As Integer)
    End Sub

    <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
    Public Function RegisterWindowMessageW(name As String) As UInteger
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function ChangeWindowMessageFilterEx(hWnd As IntPtr, msg As UInteger, action As UInteger, changeInfo As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function SetTimer(hWnd As IntPtr, id As UIntPtr, elapseMs As UInteger, timerProc As IntPtr) As UIntPtr
    End Function

    <DllImport("user32.dll")>
    Public Function KillTimer(hWnd As IntPtr, id As UIntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function GetSystemMetrics(index As Integer) As Integer
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Public Function LoadImageW(instance As IntPtr, name As IntPtr, type As UInteger, cx As Integer, cy As Integer, load As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Public Function LoadIconW(instance As IntPtr, name As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Public Function CreatePopupMenu() As IntPtr
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
    Public Function AppendMenuW(menu As IntPtr, flags As UInteger, id As UIntPtr, text As String) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function TrackPopupMenu(menu As IntPtr, flags As UInteger, x As Integer, y As Integer, reserved As Integer, hWnd As IntPtr, rect As IntPtr) As Integer
    End Function

    <DllImport("user32.dll")>
    Public Function DestroyMenu(menu As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function GetCursorPos(ByRef pt As POINT) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Public Function SetForegroundWindow(hWnd As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode)>
    Public Function Shell_NotifyIconW(message As UInteger, ByRef data As NOTIFYICONDATAW) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

End Module
