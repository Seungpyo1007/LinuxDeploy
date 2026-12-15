# Builds all of LinuxDeploy into bin\<configuration>: the native library, the
# boot menu, the engine and the tests with MSBuild, then the window with
# Cargo, and puts the parts of WinUI the window needs next to it.
#
#   tools\build.ps1                          everything, as it is shipped
#   tools\build.ps1 -Test                    and runs the tests of both halves
#   tools\build.ps1 -Package out\LinuxDeploy copies what is shipped to a folder
param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Release', [switch]$Test, [string]$Package = '')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$bin = Join-Path $root "bin\$Configuration"
$ui = Join-Path $root 'src\LinuxDeploy.Ui'
$target = Join-Path $root 'obj\LinuxDeploy.Ui'

function Invoke-Tool([string]$What, [scriptblock]$Command) {
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$What failed with exit code $LASTEXITCODE." }
}

# The window speaks these languages; WinUI brings its texts in eighty.
$languages = 'en-us', 'ko-KR', 'ja-JP'

$msbuild = (Get-Command msbuild -ErrorAction SilentlyContinue).Source
if (-not $msbuild) {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
}
Invoke-Tool 'MSBuild' { & $msbuild (Join-Path $root 'LinuxDeploy.sln') "/p:Configuration=$Configuration" /p:Platform=x64 /m /nologo /v:minimal }

$cargo = (Get-Command cargo -ErrorAction SilentlyContinue).Source
if (-not $cargo) { $cargo = "$env:USERPROFILE\.cargo\bin\cargo.exe" }
$options = @('--locked', '--target-dir', $target)
if ($Configuration -eq 'Release') { $options += '--release' }
Push-Location $ui
try {
    # Cargo reports on the error stream, which Windows PowerShell would
    # take for failures.
    $ErrorActionPreference = 'Continue'
    Invoke-Tool 'Cargo' { & $cargo build @options }
    if ($Test) { Invoke-Tool 'The window''s tests' { & $cargo test @options } }
}
finally { Pop-Location; $ErrorActionPreference = 'Stop' }

$built = Join-Path $target $Configuration.ToLowerInvariant()
$runtime = @(Get-ChildItem $built -File | Where-Object { $_.Extension -in '.dll', '.pri', '.winmd' }) +
    @(Get-ChildItem $built -Directory | Where-Object { $_.Name -in $languages -or $_.Name -eq 'Microsoft.UI.Xaml' })
Copy-Item (Join-Path $built 'LinuxDeploy.exe') $bin -Force
$runtime | ForEach-Object { Copy-Item $_.FullName $bin -Recurse -Force }

if ($Test) { Invoke-Tool 'The engine''s tests' { & (Join-Path $bin 'LinuxDeploy.Tests.exe') } }

if ($Package) {
    New-Item -ItemType Directory -Force $Package | Out-Null
    foreach ($name in @('LinuxDeploy.exe', 'LinuxDeploy.Engine.exe', 'LinuxDeploy.Core.dll') + $runtime.Name) {
        Copy-Item (Join-Path $bin $name) $Package -Recurse -Force
    }
}
