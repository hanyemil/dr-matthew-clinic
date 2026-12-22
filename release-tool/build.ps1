# Builds release-tool\Clinic-Release.exe (WinForms, .NET Framework 4.x, no SDK needed).
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File release-tool\build.ps1
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc (.NET Framework 4.x required)" }
$out = Join-Path $here 'Clinic-Release.exe'
$src = Join-Path $here 'ReleasePublisher.cs'
$ico = Join-Path (Split-Path $here -Parent) 'launcher\app.ico'

$refs = @('System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll')
$argsList = @('/nologo', '/target:winexe', '/optimize+', "/out:$out")
if (Test-Path $ico) { $argsList += "/win32icon:$ico" }
foreach ($r in $refs) { $argsList += "/r:$r" }
$argsList += $src
& $csc @argsList
if ($LASTEXITCODE -ne 0) { throw 'csc failed' }
$f = Get-Item $out
Write-Host ("Done: {0} ({1:0.0} KB)" -f $f.FullName, ($f.Length / 1KB))
