# Saves a picture of the VM's screen through QMP, or sends it a command.
param([int]$Port = 4444, [string]$Name = 'screen.png', [string]$Command = '',
    [string]$WorkDir = (Join-Path $env:TEMP 'LinuxDeploy.vm'))
$vm = (Resolve-Path $WorkDir).Path
$file = (Join-Path $vm $Name) -replace '\\', '/'
$client = New-Object Net.Sockets.TcpClient('127.0.0.1', $Port)
$stream = $client.GetStream(); $stream.ReadTimeout = 8000
$reader = New-Object IO.StreamReader($stream); $writer = New-Object IO.StreamWriter($stream); $writer.AutoFlush = $true
[void]$reader.ReadLine()
$writer.WriteLine('{"execute":"qmp_capabilities"}'); [void]$reader.ReadLine()
if ($Command) { $writer.WriteLine($Command) }
else { $writer.WriteLine('{"execute":"screendump","arguments":{"filename":"' + $file + '","format":"png"}}') }
$answer = $reader.ReadLine()
$client.Close()
$answer
