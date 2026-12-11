# Removes the RaikiriBridge logon task, the installed bridge and the SignalRGB plugin.
# Run from an elevated PowerShell:  powershell -ExecutionPolicy Bypass -File uninstall.ps1
#Requires -RunAsAdministrator

$TaskName   = "RaikiriBridge"
$InstallDir = Join-Path $env:ProgramFiles "RaikiriBridge"
$PluginDir  = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "WhirlwindFX\Plugins"
$Installed  = Join-Path $InstallDir "RaikiriBridge.exe"

if (Test-Path $Installed) {
    & $Installed --stop
    Start-Sleep -Seconds 2
}

if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) {
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
    Write-Host "Removed scheduled task '$TaskName'"
}

if (Test-Path $InstallDir) {
    Remove-Item -Recurse -Force $InstallDir
    Write-Host "Removed $InstallDir"
}

# SignalRGB also generates an .mjs copy of the plugin
foreach ($Name in "ASUS_ROG_Raikiri_Pro.js", "ASUS_ROG_Raikiri_Pro.mjs", "ASUS_ROG_Raikiri_Pro.qml") {
    $Plugin = Join-Path $PluginDir $Name
    if (Test-Path $Plugin) {
        Remove-Item -Force $Plugin
        Write-Host "Removed $Plugin"
    }
}

Write-Host "Restart SignalRGB to unload the plugin."
