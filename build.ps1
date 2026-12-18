[CmdletBinding()]
param(
    [switch]$Test,
    [string]$SdkRoot = "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata"
)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    throw 'Install .NET Framework 4.8 on Windows x64.'
}

$sdk = Get-ChildItem -LiteralPath $SdkRoot -Directory -Filter '10.*' |
    Where-Object { [version]$_.Name -ge [version]'10.0.26100.0' -and
                   (Test-Path -LiteralPath (Join-Path $_.FullName 'Windows.winmd')) } |
    Sort-Object { [version]$_.Name } -Descending |
    Select-Object -First 1
if (!$sdk) { throw 'Install Windows SDK 10.0.26100.0 or later, or pass -SdkRoot with the UnionMetadata path.' }

$outDir = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$refs = @(
    "/r:$($sdk.FullName)\Windows.winmd",
    "/r:$framework\System.Runtime.WindowsRuntime.dll",
    "/r:$framework\System.Runtime.dll",
    '/r:System.Windows.Forms.dll',
    '/r:Microsoft.CSharp.dll',
    '/r:System.Drawing.dll'
)
$exe = Join-Path $outDir 'MsiGazeDimmer.exe'
Push-Location -LiteralPath $PSScriptRoot
try {
    & $compiler @refs /target:winexe /platform:x64 /optimize+ /nologo /codepage:65001 "/out:$exe" DisplayTarget.cs Panel.cs Dimmer.cs StartupShortcut.cs Tray.cs
    if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }
    Write-Host "Built $exe"
    if ($Test) {
        # No tray, hardware adapter, or actual profile directory in the test executable.
        $runner = Join-Path $outDir 'DimmerTests.exe'
        & $compiler @refs /target:exe /platform:x64 /nologo /codepage:65001 "/out:$runner" DisplayTarget.cs Dimmer.cs StartupShortcut.cs tests\DimmerTests.cs
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
        & $runner
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }
} finally {
    Pop-Location
}
