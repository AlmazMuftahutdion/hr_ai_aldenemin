param([Parameter(Mandatory=$true)][string]$DumpPath, [string]$ProjectName)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$compose = @('compose','-f',(Join-Path $root 'compose.yaml'),'--project-directory',$root)
if ($ProjectName) { $compose += @('-p',$ProjectName) }
$source = [IO.Path]::GetFullPath($DumpPath)
if (-not (Test-Path -LiteralPath $source) -or (Get-Item -LiteralPath $source).Length -lt 1000) { throw 'SQL dump is missing or empty.' }
$userCount = 'SELECT COUNT(*) FROM users;' | & docker @compose exec -T db sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot -N -B "$MYSQL_DATABASE"'
if ($LASTEXITCODE -ne 0) { throw 'Destination MySQL is not ready.' }
if (($userCount | Out-String).Trim() -ne '0') { throw 'Destination already has users. Restore only into a new empty Docker database volume.' }
$remote = '/tmp/hr-ai-commercial-restore.sql'
try {
    & docker @compose cp $source "db:$remote"
    if ($LASTEXITCODE -ne 0) { throw 'SQL dump upload failed.' }
    & docker @compose exec -T db sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot "$MYSQL_DATABASE" < /tmp/hr-ai-commercial-restore.sql'
    if ($LASTEXITCODE -ne 0) { throw 'SQL restore failed. Inspect the database before retrying.' }
    'DELETE FROM sessions;' | & docker @compose exec -T db sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot "$MYSQL_DATABASE"'
    if ($LASTEXITCODE -ne 0) { throw 'Restore succeeded but session cleanup failed.' }
    $restored = 'SELECT COUNT(*) FROM users;' | & docker @compose exec -T db sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot -N -B "$MYSQL_DATABASE"'
    if ($LASTEXITCODE -ne 0) { throw 'Restored database verification failed.' }
    Write-Host "Database restored. Accounts: $(($restored | Out-String).Trim()). Sign in again on this device."
} finally {
    & docker @compose exec -T db rm -f $remote 2>$null | Out-Null
}
