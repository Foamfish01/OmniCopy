#Requires -Version 5.1
param([switch]$Test)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dist=Join-Path $root 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$source=Get-ChildItem -LiteralPath (Join-Path $root native) -Filter '*.cs' | Select-Object -ExpandProperty FullName
$common=@('/nologo','/codepage:65001','/optimize+','/platform:anycpu','/warn:4','/warnaserror+','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Core.dll','/r:System.dll')
$wpf=Join-Path (Split-Path -Parent $compiler) 'WPF'
foreach($reference in @('PresentationCore','PresentationFramework','WindowsBase')){
    $common+="/r:$wpf\$reference.dll"
}
$common+='/r:System.Xaml.dll'
$common+='/r:System.Data.dll'
$common+="/win32manifest:$root\native\app.manifest"
# Compile the visual tree once. Loading BAML avoids runtime XAML parsing on every launch.
$msbuild=Join-Path (Split-Path -Parent $compiler) 'MSBuild.exe'
& $msbuild (Join-Path $PSScriptRoot 'ui.proj') /nologo /verbosity:minimal
if($LASTEXITCODE -ne 0){throw "WPF compilation failed: $LASTEXITCODE"}
$common+="/resource:$root\docs\art\prism.jpg,OmniCopy.Prism"
$metadata=Join-Path $env:WINDIR 'System32\WinMetadata'
foreach($part in @('Foundation','Media','Globalization','Storage','Graphics')){
    $reference=Join-Path $metadata "Windows.$part.winmd"
    $common+="/r:$reference"
}
$common+='/r:System.Runtime.dll'
$common+='/r:System.Runtime.WindowsRuntime.dll'
$common+='/r:System.Runtime.InteropServices.WindowsRuntime.dll'
$font=Join-Path $root 'extension/MiSans-Medium.ttf'
if(-not (Test-Path -LiteralPath $font)){throw 'Prepare MiSans first. See CONTRIBUTING.md.'}
$fontResource=Join-Path $root '.temp/ui/OmniCopy.resources'
$writer=[System.Resources.ResourceWriter]::new($fontResource)
$inputFont=[IO.File]::OpenRead($font)
$markup=[IO.File]::OpenRead((Join-Path $root '.temp/ui/Shell.baml'))
try{
    $writer.AddResource('fonts/misans-medium.ttf',$inputFont)
    $writer.AddResource('shell.baml',$markup)
    $writer.Generate()
}finally{
    $writer.Dispose()
    $markup.Dispose()
    $inputFont.Dispose()
}
$addon=Join-Path $root 'extension'
$resources=@('manifest.json','help.html','help.js','capture.js','worker.js','engine.js','zip.js','icons/16.png','icons/32.png','icons/48.png','icons/128.png')
foreach($name in $resources){
    $file=Join-Path $addon $name
    $common+="/resource:$file,addon/$name"
}
$icon=Join-Path $root 'native\app.ico'
$exe=Join-Path $dist 'OmniCopy.exe'
$compileArgs=$common+@("/resource:$fontResource,OmniCopy.g.resources",'/target:winexe',"/out:$exe","/win32icon:$icon")+$source
& $compiler @compileArgs
if($LASTEXITCODE -ne 0){throw "Compilation failed: $LASTEXITCODE"}
Write-Output "Built $exe"
if($Test){
    $testExe=Join-Path $dist 'NativeTests.exe'
    $suite=Join-Path $root 'tests\NativeTests.cs'
    $testArgs=$common+@("/resource:$fontResource,NativeTests.g.resources",'/target:exe',"/out:$testExe",'/main:NativeTests',"/win32icon:$icon")+$source+@($suite)
    & $compiler @testArgs
    if($LASTEXITCODE -ne 0){throw "Test compilation failed: $LASTEXITCODE"}
    & $testExe
    if($LASTEXITCODE -ne 0){throw "Native tests failed: $LASTEXITCODE"}
}
