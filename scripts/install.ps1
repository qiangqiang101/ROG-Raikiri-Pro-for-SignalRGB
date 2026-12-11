# Installs RaikiriBridge as an elevated logon task and copies the SignalRGB plugin.
# Run from an elevated PowerShell:  powershell -ExecutionPolicy Bypass -File install.ps1
#Requires -RunAsAdministrator

$ErrorActionPreference = "Stop"

$TaskName   = "RaikiriBridge"
$InstallDir = Join-Path $env:ProgramFiles "RaikiriBridge"
$PluginDir  = Join-Path ([Environment]::GetFolderPath("MyDocuments")) "WhirlwindFX\Plugins"

# Find the bridge exe: next to this script (release zip) or in the dotnet publish output (repo).
$Candidates = @(
    (Join-Path $PSScriptRoot "RaikiriBridge.exe"),
    (Join-Path $PSScriptRoot "..\bridge\publish\RaikiriBridge.exe")
)
$BridgeExe = $Candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $BridgeExe) { throw "RaikiriBridge.exe not found. Build it first (see README)." }

$Candidates = @(
    (Join-Path $PSScriptRoot "ASUS_ROG_Raikiri_Pro.js"),
    (Join-Path $PSScriptRoot "..\plugin\ASUS_ROG_Raikiri_Pro.js")
)
$PluginJs = $Candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $PluginJs) { throw "ASUS_ROG_Raikiri_Pro.js not found." }

# Stop a running bridge so its exe can be replaced.
$Installed = Join-Path $InstallDir "RaikiriBridge.exe"
if (Test-Path $Installed) {
    & $Installed --stop
    Start-Sleep -Seconds 2
}

# The task runs elevated, so the exe must live where only administrators can write.
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -Force $BridgeExe $Installed
Write-Host "Installed bridge to $Installed"

$User      = "$env:USERDOMAIN\$env:USERNAME"
$Action    = New-ScheduledTaskAction -Execute $Installed
$Trigger   = New-ScheduledTaskTrigger -AtLogOn -User $User
$Principal = New-ScheduledTaskPrincipal -UserId $User -LogonType Interactive -RunLevel Highest
$Settings  = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
                 -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew

Register-ScheduledTask -TaskName $TaskName -Action $Action -Trigger $Trigger -Principal $Principal `
    -Settings $Settings -Description "Forwards SignalRGB lighting to the ASUS ROG Raikiri Pro" -Force | Out-Null
Start-ScheduledTask -TaskName $TaskName
Write-Host "Registered and started scheduled task '$TaskName' (runs elevated at logon)"

New-Item -ItemType Directory -Force -Path $PluginDir | Out-Null
Copy-Item -Force $PluginJs (Join-Path $PluginDir "ASUS_ROG_Raikiri_Pro.js")

# Network page panel, next to the plugin with the same base name
$PluginQml = [IO.Path]::ChangeExtension($PluginJs, ".qml")
if (Test-Path $PluginQml) {
    Copy-Item -Force $PluginQml (Join-Path $PluginDir "ASUS_ROG_Raikiri_Pro.qml")
}
Write-Host "Copied plugin to $PluginDir"
Write-Host "Restart SignalRGB to load the plugin."
