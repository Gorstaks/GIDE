$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$tools=if (Test-Path "$PSScriptRoot\build.cmd") {Join-Path $PSScriptRoot 'dist\tools'} else {Join-Path $env:LOCALAPPDATA 'GIDE\tools'}
New-Item -ItemType Directory -Force $tools | Out-Null
function Install-LanguagePackage($name,$version,$hash) {
    $folder=Join-Path $tools "node_modules\$name"
    if (Test-Path "$folder\.gide-$version") {return}
    $tar="$env:windir\System32\tar.exe"
    if (!(Test-Path $tar)) { $tar="$env:ProgramFiles\Git\usr\bin\tar.exe" }
    New-Item -ItemType Directory -Force $folder | Out-Null
    $file=Join-Path $tools "$name.tgz"
    Invoke-WebRequest -UseBasicParsing "https://registry.npmjs.org/$name/-/$name-$version.tgz" -OutFile $file
    $actual=[Convert]::ToBase64String([Security.Cryptography.SHA512]::Create().ComputeHash([IO.File]::ReadAllBytes($file)))
    if ($actual -cne $hash) { throw "Invalid package hash for $name" }
    $inputFile=[IO.File]::OpenRead($file)
    $gzip=New-Object IO.Compression.GZipStream($inputFile,[IO.Compression.CompressionMode]::Decompress)
    $outputFile=[IO.File]::Create("$folder\package.tar")
    try { $gzip.CopyTo($outputFile) } finally { $outputFile.Dispose(); $gzip.Dispose(); $inputFile.Dispose() }
    Push-Location $folder
    try {
        & $tar -xf package.tar --strip-components=1
        if ($LASTEXITCODE) {throw "Cannot unpack $name"}
        Set-Content ".gide-$version" $hash
    } finally { Pop-Location }
}
Install-LanguagePackage node-win-x64 22.22.0 'kTV5L713/HxGrZiygonv0xZPjwQiTp3ato4Xgg0JOHlaXH7lP8+Xb12vwGWoB8BRdm0ThdyA1pCga1HzxAVP/A=='
Install-LanguagePackage pyright 1.1.414 'FPZZb51jepDX4eP7TEYDeNFtmE3WgwkkEcJpvH3/QmUSsj0EAy3LXu+xB4T/FWDejtsXlCfFr/rbWFjwuwuXww=='
Install-LanguagePackage typescript 5.9.3 'jl1vZzPDinLr9eUt3J/t7V6FgNEw9QjvBPdysz9KfQDD41fQrC2Y4vKQdiaUpFT4bXlb1RHhLpp8wtm6M5TgSw=='
Install-LanguagePackage typescript-language-server 6.1.0 '/O/dr2CbvDS1W9jKJcBQxk4WagUQ97oBb8k/eq9cOslsbtAuC2BDPpkcULxE2SEZiPIJvVNLeNjLZe9hQl1zCQ=='
foreach ($package in @(@('csharp-ls','0.30.0'),@('dotnet-coverage','18.12.0'))) {
    if (!(Test-Path "$tools\$($package[0]).exe")) {
        dotnet tool install $package[0] --version $package[1] --tool-path $tools --allow-roll-forward
        if ($LASTEXITCODE) {throw "Unable to install $($package[0])"}
    }
}
if (!(Test-Path "$tools\netcoredbg\netcoredbg.exe")) {
    $zip=Join-Path $tools debug.zip
    Invoke-WebRequest -UseBasicParsing 'https://github.com/Samsung/netcoredbg/releases/download/3.2.0-1092/netcoredbg-win64.zip' -OutFile $zip
    if ((Get-FileHash $zip).Hash -ne '3c410a45fa502415203a94fcb88654af65bf8e3dac158a5527a722e7a6b9274a') {
        throw 'NetCoreDbg download failed integrity validation'
    }
    Expand-Archive $zip $tools
}
