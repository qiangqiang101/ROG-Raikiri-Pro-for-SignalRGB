
imports System.Runtime.InteropServices

Friend Module NativeMethods

    Public Const DIGCF_PRESENT As UInteger = &H2UI
    Public Const DIGCF_ALLCLASSES As UInteger = &H4UI
    Public ReadOnly INVALID_HANDLE_VALUE As New IntPtr(-1)

    <StructLayout(LayoutKind.Sequential)>
    Public Structure SP_DEVINFO_DATA
        Public cbSize As UInteger
        Public ClassGuid As Guid
        Public DevInst As UInteger
        Public Reserved As IntPtr
    End Structure

    <DllImport("kernel32.dll", SetLastError:=True)>
    Public Function AllocConsole() As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("setupapi.dll", SetLastError:=True, CharSet:=CharSet.Unicode, EntryPoint:="SetupDiGetClassDevsW")>
    Public Function SetupDiGetClassDevs(classGuid As IntPtr, enumerator As String, hwndParent As IntPtr, flags As UInteger) As IntPtr
    End Function

    <DllImport("setupapi.dll", SetLastError:=True)>
    Public Function SetupDiEnumDeviceInfo(deviceInfoSet As IntPtr, memberIndex As UInteger, ByRef deviceInfoData As SP_DEVINFO_DATA) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("setupapi.dll", SetLastError:=True, EntryPoint:="SetupDiGetDeviceInstanceIdW")>
    Public Function SetupDiGetDeviceInstanceId(deviceInfoSet As IntPtr, ByRef deviceInfoData As SP_DEVINFO_DATA, buffer As IntPtr, bufferSize As UInteger, ByRef requiredSize As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("setupapi.dll", SetLastError:=True)>
    Public Function SetupDiDestroyDeviceInfoList(deviceInfoSet As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

End Module
