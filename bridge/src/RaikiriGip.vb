Imports System.Runtime.InteropServices
Imports System.Threading
Imports Windows.Foundation
Imports Windows.Gaming.Input
Imports Windows.Gaming.Input.Custom
Imports Windows.System
Imports WinRT

Friend NotInheritable Class GipDevice
    Public Provider As GipGameControllerProvider
    Public Firmware As String
    Public ReadOnly SendLock As New Object()
    Private _connected As Integer = 1

    Public ReadOnly Property Connected As Boolean
        Get
            Return Volatile.Read(_connected) <> 0
        End Get
    End Property

    ''' <summary>Marks the device disconnected; returns True only for the first caller.</summary>
    Public Function MarkDisconnected() As Boolean
        Return Interlocked.Exchange(_connected, 0) <> 0
    End Function
End Class

Friend Module RaikiriGip

    Public Const VendorId As UShort = &HB05US
    Public Const ProductId As UShort = &H1ABBUS
    Public Const LedCount As Integer = 14

    ' GIP interface the factory is registered for. Every interface the Raikiri Pro
    ' advertises yields the same provider; devices are filtered by VID/PID.
    Private ReadOnly GipInterfaceId As New Guid("9776FF56-9BFD-4581-AD45-B645BBA526D6")

    ' Lighting is GIP message type 0x21. WinRT takes the type split into a class
    ' (upper 3 bits) and an id (lower 5 bits): 0x21 = LowLatency (1) / id 0x01.
    Private Const LightingId As Byte = &H1
    Private Const FrameSlots As Integer = 16
    Private Const RemovalPollMs As Integer = 2000

    Private ReadOnly RegistryLock As New Object()
    Private ReadOnly Devices As New List(Of GipDevice)()
    Private ReadOnly FrameLock As New Object()
    Private LastFrame As Byte()

    ' Kept alive for the lifetime of the process (factories cannot be unregistered)
    Private Factory As RaikiriControllerFactory
    Private RemovalTimer As Timer

    Public Function Start() As Boolean
        Try
            Factory = New RaikiriControllerFactory()
            GameControllerFactoryManager.RegisterCustomFactoryForGipInterface(Factory, GipInterfaceId)
        Catch ex As Exception
            BridgeLog.Write("Failed to register GIP controller factory: " & ex.Message)
            Return False
        End Try

        ' Windows never reports removal of custom GIP controllers, so check for
        ' unplugged controllers periodically (only while one is registered).
        RemovalTimer = New Timer(AddressOf CheckForRemovedDevices, Nothing, RemovalPollMs, RemovalPollMs)

        Return True
    End Function

    Public ReadOnly Property IsConnected As Boolean
        Get
            Return ActiveDevice() IsNot Nothing
        End Get
    End Property

    Public ReadOnly Property FirmwareVersion As String
        Get
            Dim dev = ActiveDevice()
            Return If(dev Is Nothing, "", dev.Firmware)
        End Get
    End Property

    ''' <summary>
    ''' rgb: LedCount x (R, G, B), LED 0 = left end of the controller (top of the bolt).
    ''' The frame is remembered and re-sent when a controller connects.
    ''' </summary>
    Public Sub SetLeds(rgb As Byte())
        ' Lighting frame payload (52 bytes):
        '   51 07 00 00   header, as sent by Armoury Crate
        '   R G B x 16    slot 0 is the controller's right end, slot 13 its left end;
        '                 slots 14-15 have no physical LED and are left at zero
        Dim frame(4 + FrameSlots * 3 - 1) As Byte
        frame(0) = &H51
        frame(1) = &H7

        For led = 0 To LedCount - 1
            Dim slot = LedCount - 1 - led
            frame(4 + slot * 3 + 0) = rgb(led * 3 + 0)
            frame(4 + slot * 3 + 1) = rgb(led * 3 + 1)
            frame(4 + slot * 3 + 2) = rgb(led * 3 + 2)
        Next

        SyncLock FrameLock
            LastFrame = frame
        End SyncLock

        SendFrame(ActiveDevice(), frame)
    End Sub

    Friend Sub OnDeviceArrived(provider As GipGameControllerProvider, dev As GipDevice)
        Dim fw = provider.FirmwareVersionInfo
        dev.Provider = provider
        dev.Firmware = $"{fw.Major}.{fw.Minor}.{fw.Build}.{fw.Revision}"

        SyncLock RegistryLock
            Devices.Add(dev)
        End SyncLock

        BridgeLog.Write($"Raikiri Pro connected, firmware {dev.Firmware}")

        ' Restore the last frame once the factory call has returned and Windows owns
        ' the controller object; sending earlier is not known to work.
        Dim frame As Byte()
        SyncLock FrameLock
            frame = LastFrame
        End SyncLock

        If frame IsNot Nothing Then
            ThreadPool.QueueUserWorkItem(Sub(state)
                                             Thread.Sleep(100)
                                             SendFrame(dev, frame)
                                         End Sub)
        End If
    End Sub

    Friend Sub RemoveDevice(dev As GipDevice)
        If Not dev.MarkDisconnected() Then
            Return
        End If

        ' Release the provider to break the reference cycle provider -> controller -> device
        SyncLock dev.SendLock
            dev.Provider = Nothing
        End SyncLock

        SyncLock RegistryLock
            Devices.Remove(dev)
        End SyncLock

        BridgeLog.Write("Raikiri Pro disconnected")
    End Sub

    Private Function ActiveDevice() As GipDevice
        SyncLock RegistryLock
            Return If(Devices.Count = 0, Nothing, Devices(0))
        End SyncLock
    End Function

    Private Sub SendFrame(dev As GipDevice, frame As Byte())
        If dev Is Nothing OrElse Not dev.Connected Then
            Return
        End If

        SyncLock dev.SendLock
            If dev.Provider Is Nothing Then
                Return
            End If

            Try
                dev.Provider.SendMessage(GipMessageClass.LowLatency, LightingId, frame)
            Catch ex As Exception
                BridgeLog.Write($"SendMessage failed: 0x{ex.HResult:X8}")
            End Try
        End SyncLock
    End Sub

    Private Sub CheckForRemovedDevices(state As Object)
        Dim snapshot As GipDevice()

        SyncLock RegistryLock
            snapshot = Devices.ToArray()
        End SyncLock

        If snapshot.Length = 0 Then
            Return
        End If

        Dim present = CountPresentDevices()

        For Each dev In snapshot
            Dim gone = (present = 0)

            If Not gone Then
                SyncLock dev.SendLock
                    Try
                        gone = dev.Provider Is Nothing OrElse Not dev.Provider.IsConnected
                    Catch ex As Exception
                        gone = True
                    End Try
                End SyncLock
            End If

            If gone Then
                RemoveDevice(dev)
            End If
        Next
    End Sub

    ''' <summary>Counts present USB\VID_0B05&amp;PID_1ABB devices.</summary>
    Private Function CountPresentDevices() As Integer
        Dim prefix = $"USB\VID_{VendorId:X4}&PID_{ProductId:X4}\"
        Dim count = 0
        Dim devs = NativeMethods.SetupDiGetClassDevs(IntPtr.Zero, "USB", IntPtr.Zero, NativeMethods.DIGCF_PRESENT Or NativeMethods.DIGCF_ALLCLASSES)

        If devs = NativeMethods.INVALID_HANDLE_VALUE Then
            ' Cannot tell; assume still present rather than dropping the device
            Return Integer.MaxValue
        End If

        Const BufferChars As Integer = 512
        Dim buffer = Marshal.AllocHGlobal(BufferChars * 2)

        Try
            Dim info As New NativeMethods.SP_DEVINFO_DATA With {.cbSize = CUInt(Marshal.SizeOf(Of NativeMethods.SP_DEVINFO_DATA)())}
            Dim index As UInteger = 0

            While NativeMethods.SetupDiEnumDeviceInfo(devs, index, info)
                Dim required As UInteger

                If NativeMethods.SetupDiGetDeviceInstanceId(devs, info, buffer, BufferChars, required) Then
                    Dim id = Marshal.PtrToStringUni(buffer)

                    If id IsNot Nothing AndAlso id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then
                        count += 1
                    End If
                End If

                index += 1UI
            End While
        Finally
            Marshal.FreeHGlobal(buffer)
            NativeMethods.SetupDiDestroyDeviceInfoList(devs)
        End Try

        Return count
    End Function

End Module

' ---------------------------------------------------------------------------------------
' WinRT objects handed to Windows. Under NativeAOT, CsWinRT normally generates their COM
' wrappers with a C#-only source generator; for VB the exposed interfaces are listed by
' hand through WinRTExposedType. The IIDs are fixed WinRT interface IDs (VB cannot read
' the projection's ref-returning IID properties).
' ---------------------------------------------------------------------------------------

<WinRTExposedType(GetType(RaikiriControllerFactoryDetails))>
Friend NotInheritable Class RaikiriControllerFactory
    Implements ICustomGameControllerFactory

    Public Function CreateGameController(provider As IGameControllerProvider) As Object Implements ICustomGameControllerFactory.CreateGameController
        Dim device As GipDevice = Nothing

        If provider.HardwareVendorId = RaikiriGip.VendorId AndAlso provider.HardwareProductId = RaikiriGip.ProductId Then
            Dim gip As GipGameControllerProvider = Nothing

            Try
                gip = CastExtensions.As(Of GipGameControllerProvider)(provider)
            Catch ex As Exception
                BridgeLog.Write("Raikiri Pro provider is not a GIP provider: " & ex.Message)
            End Try

            If gip IsNot Nothing Then
                device = New GipDevice()
                RaikiriGip.OnDeviceArrived(gip, device)
            End If
        End If

        Return New RaikiriGameController(device)
    End Function

    Public Sub OnGameControllerAdded(value As IGameController) Implements ICustomGameControllerFactory.OnGameControllerAdded
    End Sub

    Public Sub OnGameControllerRemoved(value As IGameController) Implements ICustomGameControllerFactory.OnGameControllerRemoved
        ' Windows does not call this for custom GIP controllers in practice; unplug is
        ' detected by polling. Handle it anyway.
        Dim controller = TryCast(value, RaikiriGameController)

        If controller IsNot Nothing AndAlso controller.Device IsNot Nothing Then
            RaikiriGip.RemoveDevice(controller.Device)
        End If
    End Sub
End Class

''' <summary>Minimal custom controller object; it only exists so Windows binds the provider to us.</summary>
<WinRTExposedType(GetType(RaikiriGameControllerDetails))>
Friend NotInheritable Class RaikiriGameController
    Implements IGameController, IGipGameControllerInputSink

    Public ReadOnly Device As GipDevice

    Public Sub New(device As GipDevice)
        Me.Device = device
    End Sub

    Public Custom Event HeadsetConnected As TypedEventHandler(Of IGameController, Headset) Implements IGameController.HeadsetConnected
        AddHandler(value As TypedEventHandler(Of IGameController, Headset))
        End AddHandler
        RemoveHandler(value As TypedEventHandler(Of IGameController, Headset))
        End RemoveHandler
        RaiseEvent(sender As IGameController, args As Headset)
        End RaiseEvent
    End Event

    Public Custom Event HeadsetDisconnected As TypedEventHandler(Of IGameController, Headset) Implements IGameController.HeadsetDisconnected
        AddHandler(value As TypedEventHandler(Of IGameController, Headset))
        End AddHandler
        RemoveHandler(value As TypedEventHandler(Of IGameController, Headset))
        End RemoveHandler
        RaiseEvent(sender As IGameController, args As Headset)
        End RaiseEvent
    End Event

    Public Custom Event UserChanged As TypedEventHandler(Of IGameController, UserChangedEventArgs) Implements IGameController.UserChanged
        AddHandler(value As TypedEventHandler(Of IGameController, UserChangedEventArgs))
        End AddHandler
        RemoveHandler(value As TypedEventHandler(Of IGameController, UserChangedEventArgs))
        End RemoveHandler
        RaiseEvent(sender As IGameController, args As UserChangedEventArgs)
        End RaiseEvent
    End Event

    Public ReadOnly Property Headset As Headset Implements IGameController.Headset
        Get
            Return Nothing
        End Get
    End Property

    Public ReadOnly Property IsWireless As Boolean Implements IGameController.IsWireless
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property User As User Implements IGameController.User
        Get
            Return Nothing
        End Get
    End Property

    Public Sub OnInputResumed(timestamp As ULong) Implements IGameControllerInputSink.OnInputResumed
    End Sub

    Public Sub OnInputSuspended(timestamp As ULong) Implements IGameControllerInputSink.OnInputSuspended
    End Sub

    Public Sub OnKeyReceived(timestamp As ULong, keyCode As Byte, isPressed As Boolean) Implements IGipGameControllerInputSink.OnKeyReceived
    End Sub

    Public Sub OnMessageReceived(timestamp As ULong, messageClass As GipMessageClass, messageId As Byte, sequenceId As Byte, messageBuffer As Byte()) Implements IGipGameControllerInputSink.OnMessageReceived
    End Sub
End Class

Friend NotInheritable Class RaikiriControllerFactoryDetails
    Implements IWinRTExposedTypeDetails

    Public Function GetExposedInterfaces() As ComWrappers.ComInterfaceEntry() Implements IWinRTExposedTypeDetails.GetExposedInterfaces
        Return {
            New ComWrappers.ComInterfaceEntry With {
                .IID = New Guid("69A0AE5E-758E-4CBE-ACE6-62155FE9126F"),   ' ICustomGameControllerFactory
                .Vtable = ABI.Windows.Gaming.Input.Custom.ICustomGameControllerFactoryMethods.AbiToProjectionVftablePtr}
        }
    End Function
End Class

Friend NotInheritable Class RaikiriGameControllerDetails
    Implements IWinRTExposedTypeDetails

    Public Function GetExposedInterfaces() As ComWrappers.ComInterfaceEntry() Implements IWinRTExposedTypeDetails.GetExposedInterfaces
        Return {
            New ComWrappers.ComInterfaceEntry With {
                .IID = New Guid("1BAF6522-5F64-42C5-8267-B9FE2215BFBD"),   ' IGameController
                .Vtable = ABI.Windows.Gaming.Input.IGameControllerMethods.AbiToProjectionVftablePtr},
            New ComWrappers.ComInterfaceEntry With {
                .IID = New Guid("1FF6F922-C640-4C78-A820-9A715C558BCB"),   ' IGameControllerInputSink
                .Vtable = ABI.Windows.Gaming.Input.Custom.IGameControllerInputSinkMethods.AbiToProjectionVftablePtr},
            New ComWrappers.ComInterfaceEntry With {
                .IID = New Guid("A2108ABF-09F1-43BC-A140-80F899EC36FB"),   ' IGipGameControllerInputSink
                .Vtable = ABI.Windows.Gaming.Input.Custom.IGipGameControllerInputSinkMethods.AbiToProjectionVftablePtr}
        }
    End Function
End Class
