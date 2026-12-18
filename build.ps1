# Build with the desktop .NET Framework compiler that ships with Windows.
[CmdletBinding()]
param(
    [string] $OutputDir,
    [switch] $SystemTests
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = $PSScriptRoot
if (-not $OutputDir) {
    $OutputDir = Join-Path $root ('out\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDir)
if (Test-Path -LiteralPath $out) { throw "Choose a new output directory: $out" }
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $fx 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows x64 with .NET Framework 4.8 is required.' }
$references = @(
    "$fx\WPF\WindowsBase.dll", "$fx\WPF\PresentationCore.dll",
    "$fx\WPF\PresentationFramework.dll", "$fx\System.Runtime.WindowsRuntime.dll",
    "$fx\System.Xaml.dll", "$fx\System.Drawing.dll", "$fx\System.Windows.Forms.dll"
)
$common = @('/nologo', '/target:winexe', '/platform:anycpu', '/utf8output', '/codepage:65001',
    '/optimize+', '/warn:4', '/warnaserror+', "/win32icon:$root\assets\MistSnap.ico")
foreach ($lib in $references) {
    if (-not (Test-Path -LiteralPath $lib)) { throw "Missing framework library: $lib" }
    $common += "/reference:$lib"
}

function Build-Assembly([string]$Target, [string[]]$Files, [string[]]$Options = @()) {
    & $compiler @common "/out:$Target" @Options @Files
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $Target)) {
        throw "Failed to build $Target"
    }
}

function Invoke-IsolatedTest([string]$Executable, [bool]$Native) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $Executable
    $psi.WorkingDirectory = Split-Path -Parent $Executable
    $psi.Arguments = '--test'
    $psi.CreateNoWindow = $true
    $psi.UseShellExecute = $false
    $psi.RedirectStandardError = $true
    $psi.RedirectStandardOutput = $true
    $psi.EnvironmentVariables['MISTSNAP_SYSTEM_TESTS'] = if ($Native) { '1' } else { '0' }
    $process = [Diagnostics.Process]::Start($psi)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(90000)) { throw 'Test timed out.' }
        Write-Output $stdout.Result
        if ($process.ExitCode -ne 0) {
            $report = Join-Path $psi.WorkingDirectory 'ui-test.txt'
            if (Test-Path -LiteralPath $report) { Write-Output ([IO.File]::ReadAllText($report, [Text.Encoding]::UTF8)) }
            throw ("Test failed: " + $Executable + " " + $stderr.Result)
        }
    } finally { $process.Dispose() }
}

$dir = Join-Path $out 'checks'
$bin = Join-Path $out 'release'
[void][IO.Directory]::CreateDirectory($dir)
[void][IO.Directory]::CreateDirectory($bin)
$src = @((Get-ChildItem -LiteralPath "$root\src" -Filter '*.cs' -File | Sort-Object Name).FullName)
$tests = @((Get-ChildItem -LiteralPath "$root\tests" -Filter '*.cs' -File | Sort-Object Name).FullName)
$setup = Join-Path $root 'setup\Setup.cs'
$app = Join-Path $bin 'MistSnap.exe'
$installer = Join-Path $bin 'MistSnap-Setup.exe'
$uninstaller = Join-Path $dir 'MistSnap.Uninstall.exe'
$runner = Join-Path $dir 'MistSnap.Tests.exe'

Build-Assembly $app $src
Build-Assembly $runner ($src + $tests) @('/define:TESTS')
Invoke-IsolatedTest $runner $SystemTests.IsPresent
$report = [IO.File]::ReadAllText("$dir\ui-test.txt", [Text.Encoding]::UTF8)
if (-not $report.StartsWith('PASS')) { throw $report }
Write-Output $report

Build-Assembly $uninstaller @($setup)
Build-Assembly $installer @($setup) @("/resource:$app,MistSnap.exe", "/resource:$uninstaller,MistSnap.Uninstall.exe")
Invoke-IsolatedTest $installer $false
$lines = foreach ($file in @($app, $installer)) {
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($file)
    if ($info.CompanyName -ne 'MistSnap' -or $info.FileVersion -ne '1.0.0.0') { throw 'Unexpected version metadata' }
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $hash = $sha.ComputeHash([IO.File]::ReadAllBytes($file))
        [BitConverter]::ToString($hash).Replace('-', '').ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($file)
    } finally { $sha.Dispose() }
}
[IO.File]::WriteAllLines("$bin\SHA256SUMS.txt", [string[]]$lines, [Text.Encoding]::ASCII)
Write-Output "Ready: $bin"
