#Requires -Version 7.0
# Prepare only the two unmodified MiSans faces used by the application.
param([string]$Source, [switch]$Download)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$out=Join-Path $root '.temp/fonts'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$hashes=@{
    ttf='B03E98374E971594B0B7A9706D0704241F76E1B88556CDDA79C5039EF8A638D1'
    woff2='44E28CA6C2F0CA79829F192831EF87B5EEC7C464F5CFB7A83467F57BB6E58114'
}
if ($Download) {
    $zipPath=Join-Path $root '.temp/MiSans-official.zip'
    if(-not (Test-Path -LiteralPath $zipPath)){
        $ProgressPreference='SilentlyContinue'
        Invoke-WebRequest -Uri 'https://hyperos.mi.com/font-download/MiSans.zip' -OutFile $zipPath -TimeoutSec 180 -MaximumRetryCount 2
    }
    $archive=[IO.Compression.ZipFile]::OpenRead($zipPath)
}
try{
    foreach($kind in $hashes.Keys){
        $file="MiSans-Medium.$kind"
        $target=Join-Path $out $file
        if($Download){
            $entry=$archive.GetEntry("MiSans/$kind/$file")
            if(-not $entry){throw "Missing $file in official MiSans package"}
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$target,$true)
        }elseif($Source){
            Copy-Item -LiteralPath (Join-Path $Source "$kind/$file") -Destination $target -Force
        }
        if((Get-FileHash -LiteralPath $target).Hash -ne $hashes[$kind]){throw "Unexpected font file: $file"}
    }
}finally{if($Download){$archive.Dispose()}}
Copy-Item -LiteralPath (Join-Path $out 'MiSans-Medium.ttf') -Destination (Join-Path $root 'extension/MiSans-Medium.ttf') -Force
Write-Output 'MiSans Medium TTF and WOFF2 verified.'
