# goi-thu.ps1 - Goi thu cac endpoint cua EduHub API
# Cach dung: chay file chay.ps1 truoc, sau do mo PowerShell KHAC va go: .\goi-thu.ps1

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$base = 'http://127.0.0.1:5000/api/v1/courses/2/registrations'
$createBody = '{\"memberId\": 3}'
$patchBody = '{\"status\": \"confirmed\"}'

function Invoke-CurlTest {
    param(
        [string] $Title,
        [string[]] $CurlArgs
    )
    Write-Host ''
    Write-Host "===== $Title =====" -ForegroundColor Cyan
    & curl.exe -sS -i @CurlArgs
}

Invoke-CurlTest -Title '1. GET danh sach dang ky cua khoa 2 - expected 200 OK' -CurlArgs @($base)

Invoke-CurlTest -Title '2. POST tao dang ky - expected 201 Created' -CurlArgs @(
    '-X', 'POST', $base,
    '-H', 'Content-Type: application/json',
    '-d', $createBody
)

Invoke-CurlTest -Title '3. POST lai lan 2 - expected 409 Conflict' -CurlArgs @(
    '-X', 'POST', $base,
    '-H', 'Content-Type: application/json',
    '-d', $createBody
)

Invoke-CurlTest -Title '4. PATCH xac nhan phieu 7 - expected 200 OK' -CurlArgs @(
    '-X', 'PATCH', "$base/7",
    '-H', 'Content-Type: application/json',
    '-d', $patchBody
)

Write-Host ''
Write-Host 'Hoan tat. Anh ket qua: docs\images\03-api-test-results.png' -ForegroundColor Green
