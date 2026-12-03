param([int]$HttpPort = 5080, [int]$MySqlPort = 3307, [string]$ProjectName)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
& (Join-Path $PSScriptRoot 'Initialize-Docker.ps1') -HttpPort $HttpPort -MySqlPort $MySqlPort
if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw 'Docker initialization failed.' }
$extension = Join-Path $root 'Extension'
foreach ($name in @('server.js','manifest.json','popup.html')) {
    $file = Join-Path $extension $name
    if (Test-Path -LiteralPath $file) {
        $content = [IO.File]::ReadAllText($file)
        $content = [Text.RegularExpressions.Regex]::Replace($content,'http://localhost:\d+',"http://localhost:$HttpPort")
        [IO.File]::WriteAllText($file,$content,[Text.UTF8Encoding]::new($false))
    }
}
Push-Location $root
try {
    $compose = @('compose')
    if ($ProjectName) { $compose += @('-p',$ProjectName) }
    & docker @compose up -d --build --wait
    if ($LASTEXITCODE -ne 0) { throw 'Docker Compose startup failed.' }
    $dump = Join-Path $root 'data\hr_ai_commercial.sql'
    if (Test-Path -LiteralPath $dump) { & (Join-Path $PSScriptRoot 'Restore-Docker.ps1') -DumpPath $dump -ProjectName $ProjectName }
    if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw 'Database restore failed.' }
    Write-Host "HR AI: http://localhost:$HttpPort"
} finally { Pop-Location }
