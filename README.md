# Subscription billing

Charges monthly subscriptions **without charging a month twice**, and tries again for a fixed number of days if the card fails.
Built with C#, Azure Functions, Azure Service Bus, Entity Framework Core and SQL Server on .NET 11.

It charges the cards through [payment-orchestrator](https://github.com/dragunDaniel/payment-orchestrator). The processors are simulated and the cards are test tokens. No real money or card number is involved.

## How it works

1. `EnqueueDueCharges` runs once a day. It finds the subscriptions that are due and puts a message for each one in a Service Bus queue.
2. `ChargeSubscription` takes each message, charges the card through the payments API and saves the result.

| What happens | What the functions do |
|---|---|
| The payment is approved | Charge again on the same day of the next month |
| The bank declines it, or no processor can take it | Try again the next day. After four tries the subscription is `Unpaid` and is not charged any more |
| The API does not answer, or does not know the result yet | Repeat **the same payment**: up to 10 times in a row, and again the next day. It does not count as a try |
| The daily function runs twice, or a message arrives twice | Nothing. That try is already done |

## Demo

```text
Case                             Day 1    Day 2    Day 3    Day 4    Next month Status Charges
----                             -----    -----    -----    -----    ---------- ------ -------
The card works                   Approved -        -        -        Approved   Active       2
The bank declines it             Declined Declined Declined Declined -          Unpaid       0
No processor answers             Failed   Failed   Failed   Failed   -          Unpaid       0
Charged, but the answer is lost  Approved -        -        -        Approved   Active       2
The result is not known at first Approved -        -        -        Approved   Active       2
```

Each day of the demo runs the daily function twice at the same time. `Charges` is counted at the processors, not here.

## Run it

You do not need an Azure account: Service Bus and Storage run in Docker, with the official emulators.

You need Docker, the [.NET 11 SDK](https://dotnet.microsoft.com/download), [Azure Functions Core Tools](https://github.com/Azure/azure-functions-core-tools/releases) 4.17 or later in your PATH, and [payment-orchestrator](https://github.com/dragunDaniel/payment-orchestrator) cloned next to this folder and running. Commands are for PowerShell.

```powershell
./scripts/start.ps1
```

The first run downloads the emulators, accepting the [license](https://github.com/Azure/azure-service-bus-emulator-installer/blob/main/EMULATOR_EULA.txt) of the Service Bus one, which is free for development and testing. When it lists the two functions, open another terminal:

```powershell
./scripts/demo.ps1
```

If Windows blocks the scripts, run them with `powershell -ExecutionPolicy Bypass -File scripts/start.ps1`.

`Ctrl+C` stops the functions. `docker compose down` stops the emulators.

## Tests

```powershell
dotnet test
```

They need Docker running. They use a temporary SQL Server, a clock that moves between days and a small stand-in for the payments API, which has its own tests in its repository.

## Design decisions

- **The key of a payment names the month and the try, not the day.** The payments API makes one payment per key. If a try gets no clear answer, repeating it tomorrow uses the same key, so it cannot charge twice.
- **Each message says which month and which try it is.** If that try already has a result, the message is old and the function ignores it.
- **The database has the last word.** Service Bus can deliver a message twice. The primary key of a result is the subscription, the month and the try, so two copies processed at the same time cannot both be saved.
- **Due dates are counted from the first day.** A subscription that starts on 31 January is charged on 28 February and then on 31 March, not on 28 March.
- **What is late is still due.** If the functions do not run for a day, the next run charges what was left.

## Publishing it to Azure

It has not been published. It would need an Azure account with:

- A Function App for .NET 11 in the isolated worker model.
- A Service Bus namespace with a queue called `charges`. The Basic tier is enough.
- A storage account, which the timer uses.
- An Azure SQL database.
- payment-orchestrator, published where the functions can reach it.

The settings are the ones that [`scripts/start.ps1`](scripts/start.ps1) defines.

## Limits

- There is no screen or API to add, cancel or reactivate subscriptions. The demo adds them to the database.
- Nobody is told when a card fails.
- Service Bus repeats a failed message at once. If the payments API is down for longer than those 10 deliveries take, the charge waits for the next day.
