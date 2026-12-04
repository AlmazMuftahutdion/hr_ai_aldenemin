param([Parameter(Mandatory=$true)][string]$OutputPath)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$output = [IO.Path]::GetFullPath($OutputPath)
New-Item -ItemType Directory -Force -Path (Split-Path $output -Parent) | Out-Null
if (Test-Path -LiteralPath $output) { throw 'Output archive already exists; choose a new filename.' }
$dump = Join-Path $root 'transfer\hr_ai_commercial_transfer.sql'
& (Join-Path $PSScriptRoot 'Backup-Docker.ps1') -OutputPath $dump
if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw 'Backup failed.' }
Add-Type -AssemblyName System.IO.Compression
try { Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction Stop } catch { }
$zip = [IO.Compression.ZipFile]::Open($output,[IO.Compression.ZipArchiveMode]::Create)
try {
    $files = @(
        'compose.yaml','GUIDE.md',
        'API/.dockerignore','API/Dockerfile','API/HR.AI.csproj','API/appsettings.json',
        'ML/.dockerignore','ML/Dockerfile','ML/requirements-runtime.txt',
        'ML/service.py','ML/model.py','ML/report.py','ML/vacancy_lite.joblib','ML/vacancy_full.joblib',
        'Database/hr_ai.sql',
        'Docker/Initialize-Docker.ps1','Docker/Start-NewDevice.ps1',
        'Docker/Backup-Docker.ps1','Docker/Restore-Docker.ps1','Docker/Pack-Transfer.ps1'
    )
    $files += Get-ChildItem -LiteralPath (Join-Path $root 'API') -File -Filter '*.cs' | ForEach-Object FullName
    $files += Get-ChildItem -LiteralPath (Join-Path $root 'API/wwwroot') -File -Recurse | ForEach-Object FullName
    $files += Get-ChildItem -LiteralPath (Join-Path $root 'Extension') -File | ForEach-Object FullName
    foreach ($file in $files) {
        $source = if ([IO.Path]::IsPathRooted($file)) { $file } else { Join-Path $root $file }
        if (-not (Test-Path -LiteralPath $source)) { throw "Required package file is missing: $file" }
        $entry = $source.Substring($root.Length + 1).Replace('\','/')
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$source,$entry,[IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$dump,'data/hr_ai_commercial.sql',[IO.Compression.CompressionLevel]::Optimal) | Out-Null
} finally { $zip.Dispose() }
Write-Host "Transfer archive: $output"
Write-Host 'The archive includes account data. Transfer and store it privately.'
Remove-Item -LiteralPath $dump -Force
