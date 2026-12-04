# End-to-end check against a running `docker compose up` stack, through the gateway.
# Same flow as smoke-test.sh: Personnel creates and submits a 7,000 TRY expense -> HR approves -> Admin approves,
# then the Notification service log is searched for the correlation ids of the submit and the final approval.
# Works with Windows PowerShell 5.1 and PowerShell 7.
[CmdletBinding()]
param(
    [string]$Gateway = $(if ($env:GATEWAY) { $env:GATEWAY } else { "http://localhost:$(if ($env:GATEWAY_PORT) { $env:GATEWAY_PORT } else { '8080' })" }),
    [string]$Tenant = 'acme',
    [string]$Password = 'Demo123!'
)

$ErrorActionPreference = 'Stop'
$runId = "smoke-$([DateTimeOffset]::UtcNow.ToUnixTimeSeconds())"

function Fail([string]$message) {
    Write-Host "FAIL: $message" -ForegroundColor Red
    exit 1
}

function Get-AccessToken([string]$email) {
    $body = @{ tenantCode = $Tenant; email = $email; password = $Password } | ConvertTo-Json
    try {
        $response = Invoke-RestMethod -Method Post -Uri "$Gateway/identity/api/v1/auth/login" -ContentType 'application/json' -Body $body
    }
    catch {
        Fail "login failed for ${email}: $($_.Exception.Message)"
    }
    return $response.accessToken
}

function Invoke-Expense([string]$method, [string]$path, [string]$token, [string]$correlationId, $body = $null) {
    $request = @{
        Method      = $method
        Uri         = "$Gateway/expense$path"
        Headers     = @{ Authorization = "Bearer $token"; 'X-Correlation-ID' = $correlationId }
        ContentType = 'application/json'
    }
    if ($null -ne $body) {
        $request.Body = [Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json))
    }
    try {
        return Invoke-RestMethod @request
    }
    catch {
        Fail "$method $path failed: $($_.Exception.Message)"
    }
}

Write-Host "Gateway: $Gateway  tenant: $Tenant  run: $runId"

$personnel = Get-AccessToken 'ayse@demo.com'
$hr = Get-AccessToken 'hr@demo.com'
$admin = Get-AccessToken 'admin@demo.com'
if (-not $personnel -or -not $hr -or -not $admin) { Fail 'missing access token' }
Write-Host 'OK   logged in as Personnel, HR and Admin'

$created = Invoke-Expense Post '/api/v1/expenses' $personnel "$runId-create" @{
    category    = 'Travel'
    amount      = 7000
    currency    = 'TRY'
    description = 'Smoke test: two day customer visit in Ankara'
}
$id = $created.id
if (-not $id) { Fail 'expense was not created' }
Write-Host "OK   created expense $id (Draft)"

$submitted = Invoke-Expense Post "/api/v1/expenses/$id/submit" $personnel "$runId-submit"
if ($submitted.status -ne 'Pending') { Fail "submit did not move to Pending (status: $($submitted.status))" }
Write-Host 'OK   submitted, waiting for HR'

$hrResult = Invoke-Expense Post "/api/v1/expenses/$id/approve" $hr "$runId-hr"
if ($hrResult.stage -ne 'AwaitingAdmin') { Fail "amount above 5,000 TRY should need Admin (stage: $($hrResult.stage))" }
Write-Host 'OK   HR approved, waiting for Admin (above 5,000 TRY)'

$adminResult = Invoke-Expense Post "/api/v1/expenses/$id/approve" $admin "$runId-admin"
if ($adminResult.status -ne 'Approved') { Fail "Admin approval failed (status: $($adminResult.status))" }
Write-Host 'OK   Admin approved'

try {
    Invoke-WebRequest -UseBasicParsing -Uri "$Gateway/expense/internal/v1/expenses/$id" -Headers @{ Authorization = "Bearer $admin" } | Out-Null
    Fail 'internal endpoint must not be reachable through the gateway'
}
catch {
    $code = [int]$_.Exception.Response.StatusCode
    if ($code -ne 404) { Fail "internal endpoint must not be reachable through the gateway (got $code)" }
}
Write-Host 'OK   internal endpoint is not exposed by the gateway'

if (Get-Command docker -ErrorAction SilentlyContinue) {
    for ($i = 0; $i -lt 30; $i++) {
        $logs = (docker compose logs notification --since 5m 2>$null) -join "`n"
        if ($logs -match [regex]::Escape("$runId-submit") -and $logs -match [regex]::Escape("$runId-admin")) {
            Write-Host "OK   notification service handled both events with the caller's correlation ids"
            Write-Host 'PASS' -ForegroundColor Green
            exit 0
        }
        Start-Sleep -Seconds 1
    }
    Fail "no notification log line carries $runId-submit and $runId-admin"
}

Write-Host 'PASS (notification log not checked: docker CLI not available)' -ForegroundColor Green
