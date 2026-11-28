# chay.ps1 - Nap database va chay EduHub API
# Cach dung: mo PowerShell trong thu muc book, go: .\chay.ps1

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$root = $PSScriptRoot
$psql = 'C:\Program Files\PostgreSQL\18\bin\psql.exe'

Write-Host '=== 1. Kiem tra PostgreSQL ===' -ForegroundColor Cyan
$svc = Get-Service -Name 'postgresql-x64-18' -ErrorAction SilentlyContinue
if (-not $svc) {
    throw 'Khong tim thay service postgresql-x64-18. Hay cai PostgreSQL 18 truoc.'
}
if ($svc.Status -ne 'Running') {
    Write-Host 'PostgreSQL dang Stopped, dang co start...' -ForegroundColor Yellow
    try {
        Start-Service -Name 'postgresql-x64-18' -ErrorAction Stop
    } catch {
        throw 'Khong start duoc PostgreSQL. Hay mo PowerShell bang Run as Administrator roi chay lai.'
    }
}
Write-Host 'PostgreSQL: Running' -ForegroundColor Green

Write-Host ''
Write-Host '=== 2. Nhap mat khau postgres ===' -ForegroundColor Cyan
$secure = Read-Host 'Mat khau user postgres' -AsSecureString
$password = [System.Net.NetworkCredential]::new('', $secure).Password
$env:PGPASSWORD = $password

Write-Host ''
Write-Host '=== 3. Tao database eduhub neu chua co ===' -ForegroundColor Cyan
$exists = & $psql -h 127.0.0.1 -p 5432 -U postgres -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname='eduhub';"
if ($exists -ne '1') {
    & $psql -h 127.0.0.1 -p 5432 -U postgres -d postgres -c 'CREATE DATABASE eduhub;'
    Write-Host 'Da tao database eduhub.' -ForegroundColor Green
} else {
    Write-Host 'Database eduhub da ton tai.' -ForegroundColor Green
}

Write-Host ''
Write-Host '=== 4. Nap schema + seed + chay query ===' -ForegroundColor Cyan
& $psql -h 127.0.0.1 -p 5432 -U postgres -d eduhub -v ON_ERROR_STOP=1 -f (Join-Path $root 'sql\01-schema.sql')
& $psql -h 127.0.0.1 -p 5432 -U postgres -d eduhub -v ON_ERROR_STOP=1 -f (Join-Path $root 'sql\02-seed.sql')
& $psql -h 127.0.0.1 -p 5432 -U postgres -d eduhub -f (Join-Path $root 'sql\03-queries.sql')
Write-Host 'Da nap xong du lieu.' -ForegroundColor Green

Write-Host ''
Write-Host '=== 5. Cau hinh connection string cho API ===' -ForegroundColor Cyan
$env:EDUHUB_CONNECTION_STRING = "Host=127.0.0.1;Port=5432;Database=eduhub;Username=postgres;Password=$password"
Write-Host 'Da set EDUHUB_CONNECTION_STRING (chi ton tai trong cua so PowerShell nay).' -ForegroundColor Green

Write-Host ''
Write-Host '=== 6. Kiem tra port 5000 ===' -ForegroundColor Cyan
$listen = Get-NetTCPConnection -LocalPort 5000 -State Listen -ErrorAction SilentlyContinue
if ($listen) {
    $oldProc = Get-Process -Id $listen.OwningProcess -ErrorAction SilentlyContinue
    if ($oldProc -and $oldProc.ProcessName -in @('dotnet', 'EduHubApi')) {
        Write-Host "Dang dung API cu (PID $($oldProc.Id)) de chay lai..." -ForegroundColor Yellow
        Stop-Process -Id $oldProc.Id -Force
        Start-Sleep -Seconds 1
    } else {
        throw "Port 5000 dang duoc dung boi $($oldProc.ProcessName). Hay dong no hoi doi port."
    }
}

Write-Host ''
Write-Host '=== 7. Chay API tai http://localhost:5000 ===' -ForegroundColor Cyan
Write-Host 'Sau khi thay dong "Now listening on", mo mot cua so PowerShell KHAC va chay: .\\goi-thu.ps1' -ForegroundColor Yellow
Write-Host 'Nhan Ctrl+C de dung API.' -ForegroundColor DarkGray
Write-Host ''

dotnet run --project (Join-Path $root 'src\EduHubApi.csproj') --urls http://localhost:5000
