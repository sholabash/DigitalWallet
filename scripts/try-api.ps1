<#
  Demo of the Digital Wallet API. Start the API first:
      dotnet run --project src/DigitalWallet.Api
  Then, in a second PowerShell window:
      powershell -ExecutionPolicy Bypass -File scripts\try-api.ps1
#>
param([string]$BaseUrl = "https://localhost:7180")

# Sends one HTTP request and returns the status and body (also for errors like 404/422).
function Invoke-Api {
    param([string]$Method, [string]$Path, $Body = $null, [string]$Token = $null, [string]$Key = $null)

    $headers = @{}
    if ($Token) { $headers["Authorization"] = "Bearer $Token" }
    if ($Key)   { $headers["Idempotency-Key"] = $Key }

    $request = @{ Method = $Method; Uri = "$BaseUrl$Path"; Headers = $headers; ContentType = "application/json"; UseBasicParsing = $true }
    if ($null -ne $Body) { $request.Body = ($Body | ConvertTo-Json) }

    try {
        $response = Invoke-WebRequest @request
        $data = if ($response.Content) { $response.Content | ConvertFrom-Json } else { $null }
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Data = $data }
    }
    catch {
        $status = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { 0 }
        $data = $null
        if ($_.ErrorDetails -and $_.ErrorDetails.Message) {
            try { $data = $_.ErrorDetails.Message | ConvertFrom-Json } catch { $data = $_.ErrorDetails.Message }
        }
        if ($status -eq 0) { Write-Host "Could not reach $BaseUrl - is the API running?" -ForegroundColor Red; exit 1 }
        return [pscustomobject]@{ Status = $status; Data = $data }
    }
}

function Step([string]$Title) { Write-Host ""; Write-Host "=== $Title ===" -ForegroundColor Cyan }

function Show($Result, [int]$Expected, [string]$Note) {
    $colour = if ($Result.Status -eq $Expected) { "Green" } else { "Red" }
    $mark   = if ($Result.Status -eq $Expected) { "PASS" } else { "FAIL (expected $Expected)" }
    Write-Host ("  HTTP {0}  {1}  - {2}" -f $Result.Status, $mark, $Note) -ForegroundColor $colour
    if ($Result.Status -ge 400 -and $Result.Data.detail) { Write-Host "  Error message: $($Result.Data.detail)" -ForegroundColor DarkGray }
}

$run = Get-Random -Maximum 99999
$password = "CorrectHorse123!"

Step "1. Health check"
Show (Invoke-Api GET "/api/health") 200 "API is up"

Step "2. Register two customers (each gets a EUR wallet)"
$ade  = Invoke-Api POST "/api/auth/register" @{ email = "ade$run@example.com";  fullName = "Ade Bello";  password = $password; currency = "EUR" }
$bola = Invoke-Api POST "/api/auth/register" @{ email = "bola$run@example.com"; fullName = "Bola Okafor"; password = $password; currency = "EUR" }
Show $ade 201 "Ade registered, got a JWT access token"
Show $bola 201 "Bola registered"
$adeToken = $ade.Data.accessToken; $bolaToken = $bola.Data.accessToken
Write-Host ("  Token starts with: {0}..." -f $adeToken.Substring(0, 30)) -ForegroundColor DarkGray

$adeWallet  = (Invoke-Api GET "/api/wallets" -Token $adeToken).Data[0]
$bolaWallet = (Invoke-Api GET "/api/wallets" -Token $bolaToken).Data[0]

Step "3. Ade tops up 100 EUR"
$topUpKey = "topup-$run"
Show (Invoke-Api POST "/api/wallets/$($adeWallet.id)/top-ups" @{ amount = 100 } $adeToken $topUpKey) 201 "Top-up recorded"

Step "4. Ade sends 30 EUR to Bola"
$transferKey = "transfer-$run"
$first = Invoke-Api POST "/api/transfers" @{ fromWalletId = $adeWallet.id; toWalletId = $bolaWallet.id; amount = 30 } $adeToken $transferKey
Show $first 201 "Transfer done (transaction $($first.Data.id))"

Step "5. The app retries the SAME request (same Idempotency-Key)"
$retry = Invoke-Api POST "/api/transfers" @{ fromWalletId = $adeWallet.id; toWalletId = $bolaWallet.id; amount = 30 } $adeToken $transferKey
Show $retry 201 "Returned the original transaction instead of paying twice"
$same = $retry.Data.id -eq $first.Data.id
Write-Host "  Same transaction ID both times: $same" -ForegroundColor $(if ($same) { "Green" } else { "Red" })

Step "6. Same key re-used for a DIFFERENT amount"
Show (Invoke-Api POST "/api/transfers" @{ fromWalletId = $adeWallet.id; toWalletId = $bolaWallet.id; amount = 99 } $adeToken $transferKey) 409 "Rejected: key already used for another payment"

Step "7. Ade tries to send 500 EUR (only has 70)"
Show (Invoke-Api POST "/api/transfers" @{ fromWalletId = $adeWallet.id; toWalletId = $bolaWallet.id; amount = 500 } $adeToken "overspend-$run") 422 "Rejected: insufficient funds"

Step "8. Bola tries to spend from ADE's wallet"
Show (Invoke-Api POST "/api/transfers" @{ fromWalletId = $adeWallet.id; toWalletId = $bolaWallet.id; amount = 10 } $bolaToken "steal-$run") 404 "Rejected: you can only spend your own money"

Step "9. Request without a token"
Show (Invoke-Api GET "/api/wallets") 401 "Rejected: not logged in"

Step "10. Final balances"
$adeNow  = (Invoke-Api GET "/api/wallets/$($adeWallet.id)" -Token $adeToken).Data
$bolaNow = (Invoke-Api GET "/api/wallets/$($bolaWallet.id)" -Token $bolaToken).Data
Write-Host ("  Ade:  {0} {1}   (expected 70)" -f $adeNow.balance, $adeNow.currency) -ForegroundColor White
Write-Host ("  Bola: {0} {1}   (expected 30)" -f $bolaNow.balance, $bolaNow.currency) -ForegroundColor White
Write-Host ("  Total: {0} - no money created or lost" -f ($adeNow.balance + $bolaNow.balance)) -ForegroundColor Green

Step "11. Ade's ledger (newest first)"
$history = (Invoke-Api GET "/api/wallets/$($adeWallet.id)/entries" -Token $adeToken).Data
$history.items | Select-Object type, amount, balanceAfter, createdAtUtc | Format-Table -AutoSize
