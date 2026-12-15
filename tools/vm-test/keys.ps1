# Types into the VM through QMP: -Text is typed on a US keyboard and ended
# with Enter; -Combo presses keys together, for example -Combo shift,f10.
param([int]$Port = 4444, [string]$Text = '', [string[]]$Combo = @(), [switch]$NoEnter)
$ErrorActionPreference = 'Stop'

$client = New-Object Net.Sockets.TcpClient('127.0.0.1', $Port)
$stream = $client.GetStream(); $stream.ReadTimeout = 8000
$reader = New-Object IO.StreamReader($stream); $writer = New-Object IO.StreamWriter($stream); $writer.AutoFlush = $true
[void]$reader.ReadLine()
$writer.WriteLine('{"execute":"qmp_capabilities"}'); [void]$reader.ReadLine()

function Send-Chord([string[]]$codes) {
    $keys = ($codes | ForEach-Object { '{"type":"qcode","data":"' + $_ + '"}' }) -join ','
    $writer.WriteLine('{"execute":"send-key","arguments":{"keys":[' + $keys + ']}}')
    [void]$reader.ReadLine()
    Start-Sleep -Milliseconds 110
}

$plain = @{ ' ' = 'spc'; '\' = 'backslash'; '.' = 'dot'; '-' = 'minus'; '/' = 'slash'; '=' = 'equal'; ',' = 'comma'
    ';' = 'semicolon'; "'" = 'apostrophe'; '[' = 'bracket_left'; ']' = 'bracket_right'; '`' = 'grave_accent' }
$shifted = @{ ':' = 'semicolon'; '&' = '7'; '*' = '8'; '|' = 'backslash'; '_' = 'minus'; '%' = '5'; '@' = '2'; '"' = 'apostrophe'
    '(' = '9'; ')' = '0'; '>' = 'dot'; '<' = 'comma'; '?' = 'slash'; '+' = 'equal'; '!' = '1'; '$' = '4'; '#' = '3'
    '{' = 'bracket_left'; '}' = 'bracket_right'; '^' = '6'; '~' = 'grave_accent' }

if ($Combo.Count -gt 0) { Send-Chord $Combo }
if ($Text.Length -gt 0) {
    foreach ($c in $Text.ToCharArray()) {
        $s = [string]$c
        if ($plain.ContainsKey($s)) { Send-Chord @($plain[$s]) }
        elseif ($shifted.ContainsKey($s)) { Send-Chord @('shift', $shifted[$s]) }
        elseif ($s -cmatch '[A-Z]') { Send-Chord @('shift', $s.ToLowerInvariant()) }
        else { Send-Chord @($s) }
    }
    if (-not $NoEnter) { Send-Chord @('ret') }
}
$client.Close()
