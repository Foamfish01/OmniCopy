#Requires -Version 5.1
param([switch]$Test)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dist=Join-Path $root 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$source=Get-ChildItem -LiteralPath (Join-Path $root native) -Filter '*.cs' | Select-Object -ExpandProperty FullName
$common=@('/nologo','/codepage:65001','/optimize+','/platform:anycpu','/warn:4','/warnaserror+','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Core.dll','/r:System.dll')
$icon=Join-Path $root 'native\app.ico'
$exe=Join-Path $dist 'OmniCopy.exe'
$compileArgs=$common+@('/target:winexe',"/out:$exe","/win32icon:$icon")+$source
& $compiler @compileArgs
if($LASTEXITCODE -ne 0){throw "Compilation failed: $LASTEXITCODE"}
Write-Output "Built $exe"
if($Test){
    $testExe=Join-Path $dist 'NativeTests.exe'
    $suite=Join-Path $root 'tests\NativeTests.cs'
    $testArgs=$common+@('/target:exe',"/out:$testExe",'/main:NativeTests')+$source+@($suite)
    & $compiler @testArgs
    if($LASTEXITCODE -ne 0){throw "Test compilation failed: $LASTEXITCODE"}
    & $testExe
    if($LASTEXITCODE -ne 0){throw "Native tests failed: $LASTEXITCODE"}
}
