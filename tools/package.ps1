#Requires -Version 7.0
# Produce only the named release assets. Never zip a workspace or the entire dist folder.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
& (Join-Path $PSScriptRoot 'build.ps1') -Test
$exe = Join-Path $dist 'OmniCopy.exe'
$extension = Join-Path $root 'extension'
$manifest = Get-Content -LiteralPath (Join-Path $extension 'manifest.json') -Raw | ConvertFrom-Json
$assembly = [System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes($exe))
if ($assembly.GetName().Version.ToString(3) -ne $manifest.version) { throw 'App version mismatch' }
if ($manifest.host_permissions) { throw 'Persistent site permissions are not part of the release' }
$win = [ordered]@{'OmniCopy.exe'=$exe; 'LICENSE'=Join-Path $root 'LICENSE'}
$web = [ordered]@{'LICENSE'=Join-Path $root 'LICENSE'}
$files = $assembly.GetManifestResourceNames() | Where-Object { $_.StartsWith('addon/') } | ForEach-Object { $_.Substring(6) }
foreach ($name in $files) {
    $path = Join-Path $extension $name
    $stream = $assembly.GetManifestResourceStream("addon/$name")
    if (-not $stream) { throw "Not embedded: $name" }
    try {
        $embedded = Get-FileHash -InputStream $stream -Algorithm SHA256
        if ($embedded.Hash -ne (Get-FileHash -LiteralPath $path).Hash) { throw "Embedded payload differs: $name" }
    } finally { $stream.Dispose() }
    $web["extension/$name"] = $path
}

$fontSource=Join-Path $extension 'MiSans-Medium.ttf'
$reader=[System.Resources.ResourceManager]::new('OmniCopy.g',$assembly)
$stream=$reader.GetStream('fonts/misans-medium.ttf')
try{
    if((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $fontSource).Hash){throw 'Embedded typeface mismatch'}
}finally{$stream.Dispose()}
$web['extension/MiSans-Medium.ttf']=$fontSource

function Write-OmniBundle([string]$Name, $Entries, [string]$Guide) {
    $file = Join-Path $dist $Name
    $out = [System.IO.File]::Create($file)
    try {
        $zip = [System.IO.Compression.ZipArchive]::new($out, 'Create')
        try {
            foreach ($entry in $Entries.GetEnumerator()) {
                [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $entry.Value, $entry.Key)
            }
            $readme = $zip.CreateEntry('START-HERE.txt')
            $writer = [System.IO.StreamWriter]::new($readme.Open(), [System.Text.UTF8Encoding]::new($true))
            try {
                $guideText = Get-Content -LiteralPath (Join-Path $PSScriptRoot $Guide) -Raw
                $writer.Write(($guideText -replace '\r?\n', [Environment]::NewLine))
            } finally { $writer.Dispose() }
        } finally { $zip.Dispose() }
    } finally { $out.Dispose() }

    $check = [System.IO.Compression.ZipFile]::OpenRead($file)
    try {
        if ($check.Entries.Count -ne $Entries.Count + 1) { throw "Unexpected entries in $Name" }
        foreach ($entry in $Entries.GetEnumerator()) {
            $inputStream = $check.GetEntry($entry.Key).Open()
            try {
                if ((Get-FileHash -InputStream $inputStream).Hash -ne (Get-FileHash -LiteralPath $entry.Value).Hash) {
                    throw "Corrupt package entry: $($entry.Key)"
                }
            } finally { $inputStream.Dispose() }
        }
    } finally { $check.Dispose() }
}

Write-OmniBundle 'OmniCopy-Windows.zip' $win 'windows.txt'
Write-OmniBundle 'OmniCopy-Extension.zip' $web 'extension.txt'
$checksums = foreach ($name in @('OmniCopy.exe','OmniCopy-Windows.zip','OmniCopy-Extension.zip')) {
    $hash = (Get-FileHash -LiteralPath (Join-Path $dist $name) -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name"
}
$checksums | Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ascii
$checksums
