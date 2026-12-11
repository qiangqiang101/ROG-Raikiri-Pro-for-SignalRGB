# ROG Raikiri Pro for SignalRGB

SignalRGB support for the ASUS ROG Raikiri Pro controller (USB `0B05:1ABB`).

The Raikiri Pro is an Xbox (GIP) controller. On Windows it's driven by the Xbox driver and has no HID interface, so a SignalRGB plugin can't talk to it directly. This project has two parts:

| Part | What it does | License |
|---|---|---|
| `plugin/` (`ASUS_ROG_Raikiri_Pro.js`, `.qml`) | SignalRGB network plugin and its Network page panel. Sends the 14 LED colours over UDP to `127.0.0.1:29170`. | GPL-2.0-or-later |
| `bridge/` (`RaikiriBridge.exe`) | Small background program written in VB.NET (.NET 10, compiled to a single native exe with NativeAOT). Receives the colours and sends them to the controller through the Windows controller API (`Windows.Gaming.Input.Custom`). | GPL-2.0-or-later |

The gamepad keeps working normally, and no driver changes are needed.

## Requirements

- Windows 10 or 11
- The controller connected by **USB cable**. The 2.4 GHz dongle and Bluetooth don't support lighting control (the same as in Armoury Crate).
- SignalRGB
- Administrator rights to install. The bridge must run elevated: Windows only accepts lighting updates from a non-elevated program while its window has focus, and the bridge has no window.

## Install

**Installer:** download `RaikiriBridge-Setup-<version>-x64.msi` from the latest release and run it. It installs the bridge and registers and starts the logon task, like `install.ps1` below, but does not include the SignalRGB plugin: add it with the **Plugin** button below. Uninstall it from *Settings → Apps*.

**Script:**

1. Build the bridge (see below), or download a release zip.
2. Open PowerShell **as administrator** and run:
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\install.ps1
   ```
   This copies `RaikiriBridge.exe` to `C:\Program Files\RaikiriBridge`, registers a scheduled task that starts it elevated when you log on (and starts it now), and copies the plugin into `Documents\WhirlwindFX\Plugins`.
3. Restart SignalRGB. **ASUS ROG Raikiri Pro** appears as a device once the bridge reports the controller as connected.

To remove everything, run `scripts\uninstall.ps1` the same way.

**Plugin:**

[![Click here to add this repo to SignalRGB](https://raw.githubusercontent.com/SRGBmods/QMK-Images/main/images/add-to-signalrgb.png)](https://go.signalrgb.com/app/addon/install?url=https://github.com/qiangqiang101/ROG-Raikiri-Pro-for-SignalRGB)

Use this with the installer. If you used `install.ps1`, the plugin is already in `Documents\WhirlwindFX\Plugins`; adding it here as well would load it twice.

## Notes

- **Layout:** 14 LEDs in a 9 × 10 lightning-bolt shape. LED 1 is the top-left end of the bolt.
- **Hotplug:** unplug the controller and the device disappears from SignalRGB within about 5 seconds. Plug it back in and it returns with the last colours restored.
- **Armoury Crate:** if Armoury Crate's lighting service is running an effect on the controller, it overwrites SignalRGB's colours. Turn its lighting off, or close it.
- **Tray icon:** the bridge shows a lightning-bolt icon in the notification area. Its tooltip says whether the controller is connected. Right-click it for the status (controller, firmware, administrator rights), **Open log** and **Exit**; double-click it to open the log. If the bridge isn't elevated, it shows a warning notification at startup.
- **Logs:** the bridge writes a log to `%LOCALAPPDATA%\RaikiriBridge\bridge.log`.
- **Stopping the bridge:** use **Exit** in the tray menu, or run `RaikiriBridge.exe --stop` from an elevated prompt.
- **Port:** both the UDP frames and the bridge's status endpoint (`http://127.0.0.1:29170/info`) use port 29170, on loopback only.

## Building the bridge

Requires the .NET 10 SDK or newer (the project targets .NET 10; `global.json` accepts any stable SDK from 10.0.100 up) and Visual Studio 2026 with **Desktop development with C++**. NativeAOT uses the MSVC linker and the Windows SDK. Visual Studio 2022 can't build .NET 10 projects.

Open `ROG-Raikiri-Pro-for-SignalRGB.slnx` in Visual Studio to edit and debug. A normal build runs as regular .NET; only publishing produces the native exe:

```bat
cd bridge
dotnet publish -c Release
```

The output is `bridge\publish\RaikiriBridge.exe`, a single native exe that needs no .NET runtime on the target PC. Run `RaikiriBridge.exe --console` to see its log in a console window.

To build the installer after publishing (uses the [WiX Toolset](https://wixtoolset.org/) v5 SDK, restored from NuGet):

```bat
dotnet build installer\RaikiriBridge.Installer.wixproj -c Release -p:Version=1.0.0
```

The output is `installer\bin\Release\RaikiriBridge-Setup.msi`. The *Build bridge and installer* workflow builds both the exe and the MSI. On a published GitHub release it attaches the zip and MSI to the release; run by hand, it saves them as downloads on the workflow run.

### Why the WinRT objects are declared by hand

Windows calls back into two objects that the bridge implements: the controller factory and the controller. Under NativeAOT, CsWinRT normally generates the COM wrappers for such objects with a C#-only source generator, which doesn't run for VB.NET. `RaikiriGip.vb` therefore lists the exposed interfaces itself with `[WinRTExposedType]`. Without that, registration fails at runtime with "Failed to create a CCW".

## Protocol

The plugin sends a 45-byte UDP datagram: `'R' 'K' 0x01` followed by 14 × (R, G, B) in LED order.

The bridge sends GIP message `0x21` with the payload `51 07 00 00` + 16 × RGB. Slot 0 is the right end of the controller and slot 13 the left end; slots 14–15 are unused. This is the same direct frame Armoury Crate sends, and the protocol is shared with the [OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB) Raikiri Pro driver.
