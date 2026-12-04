$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$api = Join-Path $root 'API'
$ml = Join-Path $root 'ML'
$logs = Join-Path $root 'logs'
$children = @()
$code = 0
function Wait-Health($url, $process, $seconds) {
    $until = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $until) {
        $process.Refresh()
        if ($process.HasExited) { throw "Process stopped. Check logs in $logs" }
        try {
            $h = Invoke-RestMethod -Uri $url -TimeoutSec 2
            if ($h.status -eq 'ok') { return $h }
        } catch { }
        Start-Sleep -Milliseconds 500
    }
    throw "Service did not start: $url. Check logs in $logs"
}
try {
    New-Item -ItemType Directory -Force -Path $logs | Out-Null
    foreach ($port in @(5080,5090)) {
        if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) {
            throw "Port $port is already in use. Close the previous HR AI process before starting."
        }
    }
    $dotnet = (Get-Command dotnet.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    if (-not (& $dotnet --list-sdks | Where-Object { $_ -match '^8\.' })) { throw 'Install .NET 8 SDK first.' }
    $python = (Get-Command python.exe -CommandType Application -ErrorAction SilentlyContinue |
        Where-Object { $_.Source -notlike '*\WindowsApps\*' } |
        Select-Object -First 1).Source
    if (-not $python) { throw 'Python installation not found. Install Python 3.11-3.14 and add it to PATH.' }
    Write-Host "Python: $python"
    & $python -c 'import sys; sys.exit(0 if sys.version_info >= (3,11) and sys.version_info < (3,15) else 1)'
    if ($LASTEXITCODE -ne 0) { throw 'Python 3.11-3.14 is required.' }
    $venv = Join-Path $ml '.venv\Scripts\python.exe'
    # Reuse an existing compatible Python installation; otherwise isolate dependencies.
    & $python (Join-Path $ml 'check_runtime.py')
    if ($LASTEXITCODE -ne 0) {
        if (-not (Test-Path $venv)) { & $python -m venv (Join-Path $ml '.venv'); if ($LASTEXITCODE -ne 0) { throw 'venv failed' } }
        $python = $venv
        & $python (Join-Path $ml 'check_runtime.py')
        if ($LASTEXITCODE -ne 0) {
            Write-Host 'First setup: installing ML dependencies (internet required once)...'
            & $python -m pip install -r (Join-Path $ml 'requirements-runtime.txt')
            if ($LASTEXITCODE -ne 0) { throw 'pip install failed' }
            & $python (Join-Path $ml 'check_runtime.py')
            if ($LASTEXITCODE -ne 0) { throw 'ML dependencies are not working' }
        }
    }
    if (-not (Test-Path (Join-Path $ml 'vacancy_lite.joblib')) -or -not (Test-Path (Join-Path $ml 'vacancy_full.joblib'))) {
        Write-Host 'Training local model...'
        Push-Location $ml
        try {
            & $python train.py
            if ($LASTEXITCODE -ne 0) { throw 'Model training failed' }
        } finally { Pop-Location }
    }
    if (-not $env:ConnectionStrings__DefaultConnection -and -not $env:HR_MYSQL_PASSWORD) {
        $credentialFile = Join-Path $root 'Database\hr_app_password.dpapi'
        if (Test-Path -LiteralPath $credentialFile) {
            try {
                Add-Type -AssemblyName System.Security
                $encrypted = [Convert]::FromBase64String([IO.File]::ReadAllText($credentialFile))
                $plain = [Security.Cryptography.ProtectedData]::Unprotect($encrypted, $null, [Security.Cryptography.DataProtectionScope]::CurrentUser)
                $env:HR_MYSQL_PASSWORD = [Text.Encoding]::UTF8.GetString($plain)
            } catch {
                Write-Host "Saved MySQL credential is unavailable: $($_.Exception.Message)"
            }
        }
        if (-not $env:HR_MYSQL_PASSWORD) {
            $secret = Read-Host 'MySQL password for hr_app' -AsSecureString
            $env:HR_MYSQL_PASSWORD = [System.Net.NetworkCredential]::new('', $secret).Password
            if (-not $env:HR_MYSQL_PASSWORD) { throw 'MySQL password is required.' }
        }
    }
    Write-Host 'Building C# API...'
    & $dotnet build (Join-Path $api 'HR.AI.csproj') --nologo -c Release
    if ($LASTEXITCODE -ne 0) { throw 'C# build failed' }
    $modelProcess = Start-Process -FilePath $python -ArgumentList '-u','service.py' -WorkingDirectory $ml -PassThru -NoNewWindow -RedirectStandardOutput (Join-Path $logs 'ml.out.log') -RedirectStandardError (Join-Path $logs 'ml.err.log')
    $children += $modelProcess
    $null = Wait-Health 'http://127.0.0.1:5090/health' $modelProcess 30
    $apiProcess = Start-Process -FilePath $dotnet -ArgumentList 'bin/Release/net8.0/HR.AI.dll','--urls','http://localhost:5080' -WorkingDirectory $api -PassThru -NoNewWindow -RedirectStandardOutput (Join-Path $logs 'api.out.log') -RedirectStandardError (Join-Path $logs 'api.err.log')
    $children += $apiProcess
    $health = Wait-Health 'http://localhost:5080/api/health' $apiProcess 30
    if (-not $health.dbReady) { throw 'MySQL is unavailable. Check logs.' }
    if (-not $health.mlReady) { throw 'API started but ML is unavailable. Check logs.' }
    Start-Process 'http://localhost:5080/'
    Write-Host 'HR AI is running. Press Enter to stop both services.' -ForegroundColor Green
    while ($true) {
        if ([Console]::KeyAvailable) {
            if ([Console]::ReadKey($true).Key -eq [ConsoleKey]::Enter) { break }
        }
        foreach ($child in $children) { $child.Refresh(); if ($child.HasExited) { throw "Service stopped. Check logs in $logs" } }
        Start-Sleep -Milliseconds 400
    }
} catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    if (Test-Path (Join-Path $logs 'api.err.log')) { Get-Content (Join-Path $logs 'api.err.log') -Tail 15 }
    $code = 1
} finally {
    foreach ($child in $children) {
        $child.Refresh()
        if (-not $child.HasExited) { Stop-Process -Id $child.Id -ErrorAction SilentlyContinue }
    }
}
exit $code
