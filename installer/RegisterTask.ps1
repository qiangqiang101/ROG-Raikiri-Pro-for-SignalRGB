# Registers and starts the RaikiriBridge logon task. Run by RaikiriBridge-Setup.msi as SYSTEM,
# so the user the task belongs to is passed in rather than taken from the environment.
# Same task settings as scripts\install.ps1.
# SPDX-License-Identifier: GPL-2.0-or-later
param(
    [Parameter(Mandatory)][string]$User,
    [Parameter(Mandatory)][string]$Exe
)

$ErrorActionPreference = "Stop"
$TaskName = "RaikiriBridge"

# The MSI passes LogonUser ("bob"); the task wants "DOMAIN\bob".
$Sid     = ([Security.Principal.NTAccount]$User).Translate([Security.Principal.SecurityIdentifier])
$Account = $Sid.Translate([Security.Principal.NTAccount]).Value

$Action    = New-ScheduledTaskAction -Execute $Exe
$Trigger   = New-ScheduledTaskTrigger -AtLogOn -User $Account
$Principal = New-ScheduledTaskPrincipal -UserId $Account -LogonType Interactive -RunLevel Highest
$Settings  = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
                 -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew

Register-ScheduledTask -TaskName $TaskName -Action $Action -Trigger $Trigger -Principal $Principal `
    -Settings $Settings -Description "Forwards SignalRGB lighting to the ASUS ROG Raikiri Pro" -Force | Out-Null
Write-Host "Registered scheduled task '$TaskName' for $Account"

# Starts the bridge in the user's session now instead of at next logon.
try {
    Start-ScheduledTask -TaskName $TaskName
    Write-Host "Started scheduled task '$TaskName'"
} catch {
    Write-Host "Could not start '$TaskName' now; it will start at next logon. $_"
}
