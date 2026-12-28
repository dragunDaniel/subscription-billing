# Starts the local versions of the Azure services and the functions. Ctrl+C stops the functions.
# payment-orchestrator has to be running, from a folder next to this one.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$orchestratorEnvFile = Join-Path (Split-Path $root) 'payment-orchestrator/.env'

if (-not (Test-Path $orchestratorEnvFile)) {
    throw "Could not find $orchestratorEnvFile. Clone payment-orchestrator next to this folder and run its scripts/start.ps1 first."
}
if (-not (Get-Command func -ErrorAction SilentlyContinue)) {
    throw 'Azure Functions Core Tools is not installed, or it is not in the PATH. The README says where to get it.'
}
$orchestrator = Get-Content $orchestratorEnvFile -Raw | ConvertFrom-StringData

# The functions and the Service Bus emulator use the SQL Server of payment-orchestrator, in databases of their own.
$env:MSSQL_SA_PASSWORD = $orchestrator.MSSQL_SA_PASSWORD
$env:ConnectionStrings__Billing = "Server=127.0.0.1,14333;Database=Billing;User Id=sa;Password=$($orchestrator.MSSQL_SA_PASSWORD);TrustServerCertificate=True"
$env:PaymentsUrl = 'http://localhost:5100'
$env:PaymentsApiKey = $orchestrator.API_KEY
$env:ServiceBus = 'Endpoint=sb://localhost;SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;'
$env:AzureWebJobsStorage = 'UseDevelopmentStorage=true'
$env:FUNCTIONS_WORKER_RUNTIME = 'dotnet-isolated'
try {
    docker compose --project-directory $root up --detach
    if ($LASTEXITCODE -ne 0) { throw 'Starting the Azure services failed. Is payment-orchestrator running?' }

    Write-Host 'Waiting for the Service Bus emulator...'
    $deadline = (Get-Date).AddMinutes(2)
    while ($true) {
        try { $null = Invoke-RestMethod http://localhost:5300/health -TimeoutSec 5; break }
        catch { if ((Get-Date) -gt $deadline) { throw 'The Service Bus emulator did not start. See: docker compose logs servicebus' } }
        Start-Sleep 1
    }

    Write-Host 'When the functions are listed, run scripts/demo.ps1 in another terminal.'
    # This project only runs from its own folder.
    Push-Location (Join-Path $root 'src/SubscriptionBilling')
    try { dotnet run } finally { Pop-Location }
}
finally {
    Remove-Item Env:MSSQL_SA_PASSWORD, Env:ConnectionStrings__Billing, Env:PaymentsUrl, Env:PaymentsApiKey,
        Env:ServiceBus, Env:AzureWebJobsStorage, Env:FUNCTIONS_WORKER_RUNTIME
}
