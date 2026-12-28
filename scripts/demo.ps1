# Adds one subscription per case, runs the daily function twice on each day, and counts the charges that the
# processors really made.
$ErrorActionPreference = 'Stop'
try { $null = Invoke-RestMethod http://localhost:7071/admin/functions }
catch { throw 'The functions are not running. Start them with scripts/start.ps1 and wait until they are listed.' }

$orchestrator = Get-Content (Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'payment-orchestrator/.env') -Raw |
    ConvertFrom-StringData
$connection = New-Object System.Data.SqlClient.SqlConnection(
    "Server=127.0.0.1,14333;Database=Billing;User Id=sa;Password=$($orchestrator.MSSQL_SA_PASSWORD);TrustServerCertificate=True")
$connection.Open()

function Invoke-Sql($sql) {
    $command = $connection.CreateCommand()
    $command.CommandText = $sql
    $table = New-Object System.Data.DataTable
    $table.Load($command.ExecuteReader())
    $table.Rows
}

$today = "CAST(SYSUTCDATETIME() AT TIME ZONE 'UTC' AT TIME ZONE 'Argentina Standard Time' AS date)"
$cards = [ordered]@{
    'The card works'                   = 'tok_approved'
    'The bank declines it'             = 'tok_declined'
    'No processor answers'             = 'tok_all_down'
    'Charged, but the answer is lost'  = 'tok_alpha_timeout_charged'
    'The result is not known at first' = 'tok_alpha_lost'
}
$ids = @{}
foreach ($case in $cards.Keys) {
    $ids[$case] = [guid]::NewGuid()
    $null = Invoke-Sql "INSERT Subscriptions (Id, Customer, AmountMinor, Currency, CardToken, StartsOn, Status, Period, Attempt, NextAttemptOn)
        VALUES ('$($ids[$case])', '$case', 150000, 'ARS', '$($cards[$case])', $today, 'Active', 1, 1, $today)"
}
$ours = "('$($ids.Values -join "','")')"

# The clock of the functions cannot be moved, so the dates of these subscriptions move back instead.
function Move-Days($days) {
    $null = Invoke-Sql "UPDATE Charges SET Date = DATEADD(day, -$days, Date) WHERE SubscriptionId IN $ours;
        UPDATE Subscriptions SET StartsOn = DATEADD(day, -$days, StartsOn), NextAttemptOn = DATEADD(day, -$days, NextAttemptOn)
        WHERE Id IN $ours"
}

function Invoke-Day {
    foreach ($run in 1..2) {
        $null = Invoke-RestMethod http://localhost:7071/admin/functions/EnqueueDueCharges -Method Post `
            -Body '{}' -ContentType 'application/json'
    }
    $deadline = (Get-Date).AddMinutes(1)
    while ((Invoke-Sql "SELECT COUNT(*) AS Due FROM Subscriptions
        WHERE Id IN $ours AND Status = 'Active' AND NextAttemptOn <= $today").Due -gt 0) {
        if ((Get-Date) -gt $deadline) { throw 'The charges are taking too long. Look at the terminal of the functions.' }
        Start-Sleep -Milliseconds 500
    }
}

$results = foreach ($case in $cards.Keys) { [pscustomobject]@{ Case = $case } }
foreach ($day in 'Day 1', 'Day 2', 'Day 3', 'Day 4', 'Next month') {
    if ($day -ne 'Day 1') { Move-Days $(if ($day -eq 'Next month') { 31 } else { 1 }) }
    Write-Host "$day..."
    Invoke-Day
    foreach ($row in $results) {
        $charge = Invoke-Sql "SELECT Result FROM Charges WHERE SubscriptionId = '$($ids[$row.Case])' AND Date = $today"
        $row | Add-Member $day $(if ($charge) { $charge.Result } else { '-' })
    }
}

foreach ($row in $results) {
    $id = $ids[$row.Case]
    $charges = Invoke-Sql "SELECT PaymentId FROM Charges WHERE SubscriptionId = '$id'" | ForEach-Object {
        Invoke-RestMethod "http://localhost:5101/charges?referencePrefix=$($_.PaymentId.ToString('N'))" | ForEach-Object { $_ }
    }
    $row | Add-Member Status (Invoke-Sql "SELECT Status FROM Subscriptions WHERE Id = '$id'").Status
    $row | Add-Member Charges @($charges).Count
}
$connection.Close()
$results | Format-Table -AutoSize | Out-String -Width 150
