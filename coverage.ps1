$ErrorActionPreference='Stop'
$env:DOTNET_COVERAGE_TELEMETRY_OPTOUT='1'
$env:GIDE_FULL='1'
$env:GIDE_PREVIEW='1'
Push-Location $PSScriptRoot
try {
    & .\test.cmd compile
    if ($LASTEXITCODE) {throw 'Test compilation failed'}
    & .\dist\tools\dotnet-coverage.exe collect -s tests\coverage.config -f cobertura -o dist\coverage.xml dist\Check.exe
    if ($LASTEXITCODE) {throw 'Coverage run failed'}
    [xml]$result=Get-Content dist\coverage.xml -Raw -Encoding UTF8
    $methods=foreach ($class in $result.coverage.packages.package.classes.class) {
        foreach ($method in $class.methods.method) {
            if (!$method.name) {continue}
            $lines=@($method.lines.line)
            $missed=@($lines | Where-Object hits -eq '0')
            [pscustomobject]@{
                File=[IO.Path]::GetFileName($class.filename)
                Class=$class.name
                Method=$method.name+$method.signature
                Covered=$lines.Count-$missed.Count
                Lines=$lines.Count
                Missing=($missed.number -join ' ')
            }
        }
    }
    $methods | Sort-Object File,Class,Method | Export-Csv dist\methods.csv -NoTypeInformation -Encoding UTF8
    $hit=@($methods | Where-Object Covered -gt 0).Count
    Write-Host "$hit of $($methods.Count) instrumented methods reached"
    Write-Host "$($result.coverage.'lines-covered') of $($result.coverage.'lines-valid') lines covered"
} finally { Pop-Location }
