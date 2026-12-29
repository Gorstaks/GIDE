$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$dist=Join-Path $PSScriptRoot dist
$cache=Join-Path $dist deps
New-Item -ItemType Directory -Force $cache | Out-Null
function Get-VerifiedArchive($name,$url,$hash) {
    $file=Join-Path $cache $name
    if (!(Test-Path $file)) { Invoke-WebRequest -UseBasicParsing $url -OutFile $file }
    if ($hash.Length -eq 64) { $actual=(Get-FileHash $file).Hash }
    else { $actual=[Convert]::ToBase64String([Security.Cryptography.SHA512]::Create().ComputeHash([IO.File]::ReadAllBytes($file))) }
    if ($actual -cne $hash) { throw "Integrity check failed for $file" }
    return $file
}
$web=Get-VerifiedArchive web.zip 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4402.50/microsoft.web.webview2.1.0.4402.50.nupkg' 'CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive=[IO.Compression.ZipFile]::OpenRead($web)
try {
    foreach ($path in 'lib/net462/Microsoft.Web.WebView2.Core.dll','lib/net462/Microsoft.Web.WebView2.WinForms.dll','build/native/x64/WebView2Loader.dll','LICENSE.txt') {
        $entry=$archive.GetEntry($path)
        $name=if ($path -eq 'LICENSE.txt') {'WebView2-LICENSE.txt'} else {$entry.Name}
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $dist $name),$true)
    }
} finally { $archive.Dispose() }
$tar="$env:windir\System32\tar.exe"
if (!(Test-Path $tar)) { $tar="$env:ProgramFiles\Git\usr\bin\tar.exe" }
function Install-TerminalAsset($name,$version,$hash) {
    $tgz=Get-VerifiedArchive "$name-$version.tgz" "https://registry.npmjs.org/@xterm/$name/-/$name-$version.tgz" $hash
    Push-Location $cache
    try {
        $infile=[IO.File]::OpenRead($tgz)
        $gzip=New-Object IO.Compression.GZipStream($infile,[IO.Compression.CompressionMode]::Decompress)
        $out=[IO.File]::Create("$cache/$name.tar")
        try { $gzip.CopyTo($out) } finally { $out.Dispose(); $gzip.Dispose(); $infile.Dispose() }
        & $tar -xf "$name.tar"
        if ($LASTEXITCODE) {throw "Cannot unpack $name"}
        Copy-Item "package/lib/$name.js" $dist
        Copy-Item package/LICENSE "$dist/$name-LICENSE.txt"
        if ($name -eq 'xterm') { Copy-Item package/css/xterm.css $dist }
    } finally { Pop-Location }
}
Install-TerminalAsset xterm 6.0.0 'TQwDdQGtwwDt+2cgKDLn0IRaSxYu1tSUjgKarSDkUM0ZNiSRXFpjxEsvc/Zgc5kq5omJ+V0a8/kIM2WD3sMOYg=='
Install-TerminalAsset addon-fit 0.11.0 'jYcgT6xtVYhnhgxh3QgYDnnNMYTcf8ElbxxFzX0IZo+vabQqSPAjC3c1wJrKB5E19VwQei89QCiZZP86DCPF7g=='
