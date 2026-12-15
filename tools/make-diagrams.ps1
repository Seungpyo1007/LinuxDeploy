# Draws the README diagrams as SVG files: architecture, flow and disk layout,
# one file per language and colour scheme.
#
#   powershell -ExecutionPolicy Bypass -File tools\make-diagrams.ps1
#
# Texts come from tools\diagram-strings.txt. SVG text does not wrap and its
# width cannot be measured here, so every box is sized for the longest text.

param(
    [string]$OutDir = (Join-Path $PSScriptRoot '..\docs\assets')
)

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$font = "'Segoe UI', system-ui, -apple-system, 'Noto Sans', 'Malgun Gothic', 'Yu Gothic UI', sans-serif"

# --- Texts ---------------------------------------------------------------

$strings = @{}
foreach ($line in [System.IO.File]::ReadAllLines((Join-Path $PSScriptRoot 'diagram-strings.txt'), [System.Text.Encoding]::UTF8)) {
    if ($line -match '^(\w+)\|(\w+) = (.*)$') { $strings["$($Matches[1])|$($Matches[2])"] = $Matches[3] }
}

$script:lang = 'en'
function T([string]$key) {
    $full = "$script:lang|$key"
    if (-not $strings.ContainsKey($full)) { throw "Missing text: $full" }
    return $strings[$full]
}

# --- Colours -------------------------------------------------------------

$themes = @{
    light = @{
        text = '#1B1B1B'; muted = '#5C5C5C'; line = '#52607A'; plannedFill = '#FFFFFF'
        app  = @{ band = '#EAF2FB'; stroke = '#0B5CAD'; card = '#0B5CAD'; title = '#083F78' }
        core = @{ band = '#F1EEFF'; stroke = '#5B4BC4'; card = '#5B4BC4'; title = '#3E3199' }
        os   = @{ band = '#FFF3E3'; stroke = '#C9741A'; card = '#C9741A'; title = '#8A4D0B' }
        hw   = @{ band = '#EEF0F3'; stroke = '#3A4350'; card = '#3A4350'; title = '#232A33' }
        safe = @{ fill = '#FFE9CC'; stroke = '#C9741A'; text = '#1B1B1B' }
    }
    dark = @{
        text = '#E6EDF3'; muted = '#9BA7B4'; line = '#9BA7B4'; plannedFill = 'none'
        app  = @{ band = '#0D2238'; stroke = '#58A6FF'; card = '#1F6FEB'; title = '#79B8FF' }
        core = @{ band = '#1D1838'; stroke = '#A99BFF'; card = '#6E5BE0'; title = '#C0B6FF' }
        os   = @{ band = '#2E1F0C'; stroke = '#F0A04B'; card = '#B8650F'; title = '#FFC078' }
        hw   = @{ band = '#1C2128'; stroke = '#8B98A8'; card = '#57606A'; title = '#C9D1D9' }
        safe = @{ fill = '#2E1F0C'; stroke = '#F0A04B'; text = '#FFE2BD' }
    }
}

# --- SVG helpers ---------------------------------------------------------

$script:svg = $null
$script:theme = $null

function Add([string]$markup) { [void]$script:svg.Append($markup).Append("`n") }

function Text([double]$x, [double]$y, [string]$text, [double]$size, [string]$fill, [string]$weight = '400', [string]$anchor = 'middle') {
    $escaped = [System.Security.SecurityElement]::Escape($text)
    Add "<text x=`"$x`" y=`"$y`" font-size=`"$size`" font-weight=`"$weight`" fill=`"$fill`" text-anchor=`"$anchor`">$escaped</text>"
}

# A box with a bold title and one or two smaller lines under it.
function Card([double]$x, [double]$y, [double]$w, [double]$h, [string]$title, [string]$sub, $colors, [bool]$planned = $false) {
    if ($planned) {
        $fill = $script:theme.plannedFill; $ink = $colors.title; $subInk = $colors.title
        $extra = " stroke=`"$($colors.stroke)`" stroke-width=`"2`" stroke-dasharray=`"7 5`""
    } else {
        $fill = $colors.card; $ink = '#FFFFFF'; $subInk = '#FFFFFF'; $extra = ''
    }
    Add "<rect x=`"$x`" y=`"$y`" width=`"$w`" height=`"$h`" rx=`"10`" fill=`"$fill`"$extra/>"
    $lines = @($sub.Split('|'))
    $cx = $x + $w / 2
    if ($lines.Count -gt 1) {
        Text $cx ($y + 26) $title 16 $ink '700'
        Text $cx ($y + 46) $lines[0] 13 $subInk
        Text $cx ($y + 63) $lines[1] 13 $subInk
    } else {
        Text $cx ($y + 31) $title 16 $ink '700'
        Text $cx ($y + 52) $lines[0] 13 $subInk
    }
}

function Band([double]$y, [double]$h, [string]$title, [string]$sub, $colors) {
    Add "<rect x=`"20`" y=`"$y`" width=`"920`" height=`"$h`" rx=`"14`" fill=`"$($colors.band)`" stroke=`"$($colors.stroke)`" stroke-width=`"2`"/>"
    Text 42 ($y + $h / 2 - 2) $title 19 $colors.title '700' 'start'
    Text 42 ($y + $h / 2 + 20) $sub 13 $script:theme.muted '400' 'start'
}

function Arrow([double]$x, [double]$y1, [double]$y2, [string]$label) {
    $tip = $y2 - 2
    Add "<line x1=`"$x`" y1=`"$($y1 + 2)`" x2=`"$x`" y2=`"$($tip - 9)`" stroke=`"$($script:theme.line)`" stroke-width=`"3`"/>"
    Add "<polygon points=`"$($x - 8),$($tip - 11) $($x + 8),$($tip - 11) $x,$tip`" fill=`"$($script:theme.line)`"/>"
    if ($label) { Text ($x + 16) (($y1 + $y2) / 2 + 5) $label 14 $script:theme.muted '600' 'start' }
}

function Legend([double]$x, [double]$y) {
    $c = $script:theme.app
    Add "<rect x=`"$x`" y=`"$($y - 13)`" width=`"26`" height=`"16`" rx=`"4`" fill=`"$($c.card)`"/>"
    Text ($x + 34) $y (T 'legend_done') 13 $script:theme.muted '400' 'start'
    Add "<rect x=`"$($x + 170)`" y=`"$($y - 13)`" width=`"26`" height=`"16`" rx=`"4`" fill=`"$($script:theme.plannedFill)`" stroke=`"$($c.stroke)`" stroke-width=`"2`" stroke-dasharray=`"5 4`"/>"
    Text ($x + 204) $y (T 'legend_planned') 13 $script:theme.muted '400' 'start'
}

function Start-Svg([int]$width, [int]$height, [string]$label) {
    $script:svg = New-Object System.Text.StringBuilder
    $escaped = [System.Security.SecurityElement]::Escape($label)
    Add "<svg xmlns=`"http://www.w3.org/2000/svg`" viewBox=`"0 0 $width $height`" width=`"$width`" height=`"$height`" role=`"img`" aria-label=`"$escaped`" font-family=`"$font`">"
    Add "<title>$escaped</title>"
}

function Save-Svg([string]$name, [string]$themeName) {
    Add '</svg>'
    $path = Join-Path $OutDir "$name.$script:lang.$themeName.svg"
    [System.IO.File]::WriteAllText($path, $script:svg.ToString(), $utf8)
}

# Lays cards out in a row inside the content area of a band (x 262..924).
function Row([double]$y, [object[]]$cards, $colors) {
    $left = 262; $width = 662; $gap = 12
    $w = ($width - $gap * ($cards.Count - 1)) / $cards.Count
    for ($i = 0; $i -lt $cards.Count; $i++) {
        $x = [math]::Round($left + $i * ($w + $gap), 1)
        Card $x $y ([math]::Round($w, 1)) 72 $cards[$i][0] $cards[$i][1] $colors ([bool]$cards[$i][2])
    }
}

# --- Diagrams ------------------------------------------------------------

function Draw-Architecture {
    $t = $script:theme
    Start-Svg 960 844 (T 'alt_arch')

    Band 16 104 'LinuxDeploy.exe' (T 'ui_sub') $t.app
    Row 32 @(
        @((T 'pages'), (T 'pages_sub'), $false),
        @('WinUI 3', (T 'winui_sub'), $false)) $t.app

    Arrow 593 120 160 'JSON'

    Band 160 188 'LinuxDeploy.Engine' (T 'app_sub') $t.app
    Row 176 @(
        @((T 'wizard'), (T 'wizard_sub'), $false),
        @('Preflight', (T 'preflight_sub'), $false),
        @('Localization', (T 'l10n_sub'), $false),
        @('Interop', (T 'interop_sub'), $false)) $t.app
    Row 260 @(
        @((T 'providers'), (T 'providers_sub'), $false),
        @((T 'payload'), (T 'payload_sub'), $false),
        @((T 'unattended'), (T 'unattended_sub'), $true),
        @((T 'storage'), (T 'storage_sub'), $true),
        @((T 'journal'), (T 'journal_sub'), $true)) $t.app

    Arrow 593 348 388 'P/Invoke'

    Band 388 104 'LinuxDeploy.Core.dll' (T 'core_sub') $t.core
    Row 404 @(
        @('core', (T 'core_core_sub'), $false),
        @('preflight', (T 'core_preflight_sub'), $false),
        @('firmware', (T 'bootentry_sub'), $true)) $t.core

    Arrow 593 492 532 'Win32'

    Band 532 104 'Windows' (T 'win_sub') $t.os
    Row 548 @(
        @((T 'w_firmware'), (T 'w_firmware_sub'), $false),
        @((T 'w_registry'), (T 'w_registry_sub'), $false),
        @((T 'w_shell'), (T 'w_shell_sub'), $false),
        @((T 'w_disk'), (T 'w_disk_sub'), $false),
        @((T 'w_power'), (T 'w_power_sub'), $false)) $t.os

    Arrow 593 636 676 ''

    Band 676 104 (T 'pc') (T 'pc_sub') $t.hw
    Card 262 692 220 72 (T 'pc_firmware') (T 'pc_firmware_sub') $t.hw
    Card 494 692 430 72 (T 'pc_disk') (T 'pc_disk_sub') $t.hw

    Legend 22 820
}

function Draw-Flow {
    $t = $script:theme
    Start-Svg 960 300 (T 'alt_flow')
    $c = $t.app
    $cy = 52

    # Connectors first, so the circles sit on top of them.
    for ($i = 0; $i -lt 5; $i++) {
        $x1 = 80 + 160 * $i + 30; $x2 = 80 + 160 * ($i + 1) - 30
        $dash = ''
        if ($i -ge 2) { $dash = " stroke-dasharray=`"8 6`"" }
        Add "<line x1=`"$x1`" y1=`"$cy`" x2=`"$($x2 - 9)`" y2=`"$cy`" stroke=`"$($t.line)`" stroke-width=`"3`"$dash/>"
        Add "<polygon points=`"$($x2 - 11),$($cy - 8) $($x2 - 11),$($cy + 8) $x2,$cy`" fill=`"$($t.line)`"/>"
    }

    for ($i = 0; $i -lt 6; $i++) {
        $cx = 80 + 160 * $i
        $n = $i + 1
        if ($i -lt 3) {
            Add "<circle cx=`"$cx`" cy=`"$cy`" r=`"28`" fill=`"$($c.card)`"/>"
            Text $cx ($cy + 9) "$n" 26 '#FFFFFF' '700'
        } else {
            Add "<circle cx=`"$cx`" cy=`"$cy`" r=`"27`" fill=`"$($t.plannedFill)`" stroke=`"$($c.stroke)`" stroke-width=`"2.5`" stroke-dasharray=`"7 5`"/>"
            Text $cx ($cy + 9) "$n" 26 $c.title '700'
        }
        Text $cx 114 (T "s$n") 17 $t.text '700'
        $lines = @((T "s${n}_sub").Split('|'))
        Text $cx 138 $lines[0] 13.5 $t.muted
        if ($lines.Count -gt 1) { Text $cx 156 $lines[1] 13.5 $t.muted }
    }

    # What happens when a changing step fails: steps 4 and 5 lead here.
    Add "<path d=`"M560 168 V186 M720 168 V186`" stroke=`"$($t.safe.stroke)`" stroke-width=`"2.5`" stroke-dasharray=`"5 4`" fill=`"none`"/>"
    Add "<rect x=`"170`" y=`"188`" width=`"620`" height=`"46`" rx=`"23`" fill=`"$($t.safe.fill)`" stroke=`"$($t.safe.stroke)`" stroke-width=`"2`"/>"
    Text 480 217 (T 'fail') 15 $t.safe.text '600'

    Legend 22 276
}

function Draw-Disk {
    $t = $script:theme
    Start-Svg 960 250 (T 'alt_disk')

    # Widths in pixels of a 920 pixel disk; not to scale for the small ones,
    # which would be invisible.
    $rows = @(
        @{ y = 34; label = (T 'before'); parts = @(
            @(64, (T 'd_startup'), 'hw', $false), @(770, (T 'd_windows'), 'app', $false), @(86, (T 'd_other'), 'hw', $false)) },
        @{ y = 144; label = (T 'after'); parts = @(
            @(64, (T 'd_startup'), 'hw', $false), @(430, (T 'd_windows_small'), 'app', $false),
            @(110, (T 'd_linux_boot'), 'os', $false), @(230, (T 'd_linux'), 'os', $false), @(86, (T 'd_other'), 'hw', $false)) })

    foreach ($row in $rows) {
        Text 20 ($row.y - 10) $row.label 16 $t.text '700' 'start'
        $x = 20
        foreach ($part in $row.parts) {
            $w = $part[0]; $colors = $t[$part[2]]
            if ($part[3]) {
                Add "<rect x=`"$($x + 2)`" y=`"$($row.y + 1)`" width=`"$($w - 4)`" height=`"50`" rx=`"8`" fill=`"$($t.plannedFill)`" stroke=`"$($colors.stroke)`" stroke-width=`"2.5`" stroke-dasharray=`"7 5`"/>"
                $ink = $colors.title
            } else {
                Add "<rect x=`"$($x + 2)`" y=`"$($row.y)`" width=`"$($w - 4)`" height=`"52`" rx=`"8`" fill=`"$($colors.card)`"/>"
                $ink = '#FFFFFF'
            }
            if ($w -ge 200) {
                Text ($x + $w / 2) ($row.y + 32) $part[1] 16 $ink '700'
            } else {
                Text ($x + $w / 2) ($row.y + 72) $part[1] 13 $t.muted
            }
            $x += $w
        }
    }

    Add "<polygon points=`"472,102 488,102 480,116`" fill=`"$($t.line)`"/>"
}

# --- Main ----------------------------------------------------------------

New-Item -ItemType Directory -Force $OutDir | Out-Null
$count = 0
foreach ($language in 'en', 'ko', 'ja') {
    $script:lang = $language
    foreach ($themeName in 'light', 'dark') {
        $script:theme = $themes[$themeName]
        Draw-Architecture; Save-Svg 'architecture' $themeName
        Draw-Flow; Save-Svg 'flow' $themeName
        Draw-Disk; Save-Svg 'disk' $themeName
        $count += 3
    }
}
Write-Output "Wrote $count diagrams to $OutDir"
