param([Parameter(Mandatory=$true)][string]$OutputPath, [string]$ProjectName)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$compose = @('compose','-f',(Join-Path $root 'compose.yaml'),'--project-directory',$root)
if ($ProjectName) { $compose += @('-p',$ProjectName) }
$destination = [IO.Path]::GetFullPath($OutputPath)
New-Item -ItemType Directory -Force -Path (Split-Path $destination -Parent) | Out-Null
$remote = '/tmp/hr-ai-commercial-transfer.sql'
try {
    & docker @compose exec -T db sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysqldump --single-transaction --skip-lock-tables --no-tablespaces --set-gtid-purged=OFF --default-character-set=utf8mb4 -uroot "$MYSQL_DATABASE" > /tmp/hr-ai-commercial-transfer.sql'
    if ($LASTEXITCODE -ne 0) { throw 'MySQL dump failed.' }
    & docker @compose cp "db:$remote" $destination
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $destination) -or (Get-Item -LiteralPath $destination).Length -lt 1000) { throw 'SQL dump copy failed.' }
    Write-Host "Backup saved: $destination"
} finally {
    & docker @compose exec -T db rm -f $remote 2>$null | Out-Null
}
