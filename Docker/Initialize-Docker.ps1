param([int]$HttpPort = 5080, [int]$MySqlPort = 3307)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$envFile = Join-Path $root '.env'
if (Test-Path -LiteralPath $envFile) {
    Write-Host 'Existing .env retained; database passwords were not changed.'
    exit 0
}
if ($HttpPort -lt 1 -or $HttpPort -gt 65535 -or $MySqlPort -lt 1 -or $MySqlPort -gt 65535) { throw 'Invalid port.' }
$generator = [Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $rootBytes = New-Object byte[] 24
    $appBytes = New-Object byte[] 24
    $generator.GetBytes($rootBytes)
    $generator.GetBytes($appBytes)
    $rootPassword = [BitConverter]::ToString($rootBytes).Replace('-','')
    $appPassword = [BitConverter]::ToString($appBytes).Replace('-','')
} finally { $generator.Dispose() }
$lines = @(
    "MYSQL_ROOT_PASSWORD=$rootPassword"
    "MYSQL_APP_PASSWORD=$appPassword"
    "HR_HTTP_PORT=$HttpPort"
    "HR_MYSQL_PORT=$MySqlPort"
    "HR_PUBLIC_ORIGIN=http://localhost:$HttpPort"
)
[IO.File]::WriteAllLines($envFile, $lines, [Text.UTF8Encoding]::new($false))
Write-Host "Created $envFile. Keep it private and do not transfer it."
