# Clicks in the VM through QMP at a point given in pixels of its screen, as
# a picture from screen.ps1 shows it. Needs the VM's tablet device.
param([int]$Port = 4444, [Parameter(Mandatory)][int]$X, [Parameter(Mandatory)][int]$Y,
    [int]$Width = 1280, [int]$Height = 800, [switch]$Double)
$ErrorActionPreference = 'Stop'
$screen = Join-Path $PSScriptRoot 'screen.ps1'
function Send($events) {
    & $screen -Port $Port -Command ('{"execute":"input-send-event","arguments":{"events":[' + ($events -join ',') + ']}}') | Out-Null
}

$ax = [int]($X * 32767 / $Width); $ay = [int]($Y * 32767 / $Height)
Send @("{`"type`":`"abs`",`"data`":{`"axis`":`"x`",`"value`":$ax}}", "{`"type`":`"abs`",`"data`":{`"axis`":`"y`",`"value`":$ay}}")
Start-Sleep -Milliseconds 200
$count = 1; if ($Double) { $count = 2 }
foreach ($n in 1..$count) {
    Send @('{"type":"btn","data":{"down":true,"button":"left"}}')
    Start-Sleep -Milliseconds 60
    Send @('{"type":"btn","data":{"down":false,"button":"left"}}')
    Start-Sleep -Milliseconds 120
}