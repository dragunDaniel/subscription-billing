<p>
  <img src="docs/cover.png" width="100%" alt="Subscription billing. Charges each month once. If the card fails, it tries for up to four days. A calendar of February: the first three days are crossed out, the fourth is circled as paid, and the next charge is on the first of March.">
</p>

Charges monthly subscriptions **without charging a month twice**. If the card fails, it tries once a day for up to four days.

![.NET 11](https://img.shields.io/badge/.NET-11-a8231b)
![C#](https://img.shields.io/badge/C%23-a8231b)
![Azure Functions](https://img.shields.io/badge/Azure_Functions-a8231b)
![Azure Service Bus](https://img.shields.io/badge/Azure_Service_Bus-a8231b)
![Entity Framework Core](https://img.shields.io/badge/Entity_Framework_Core-a8231b)
![SQL Server 2025](https://img.shields.io/badge/SQL_Server-2025-a8231b)
![xUnit](https://img.shields.io/badge/xUnit-a8231b)

> [!NOTE]
> It charges the cards through [payment-orchestrator](https://github.com/dragunDaniel/payment-orchestrator), whose processors are simulated. No real money or card number is involved.

## How it works

```mermaid
flowchart TD
    timer([Once a day]) --> find[EnqueueDueCharges]
    find -- one message per subscription --> queue[(Service Bus queue)]
    queue --> charge[ChargeSubscription]
    charge -- charge the card --> api[payment-orchestrator]
    charge -- save the result --> db[(SQL Server)]
```

1. `EnqueueDueCharges` runs once a day. It finds the subscriptions that are due and puts a message for each one in a Service Bus queue.
2. `ChargeSubscription` takes each message, charges the card through the payments API and saves the result.

| What happens | What the functions do |
|---|---|
| The payment is approved | Charge again on the same day of the next month |
| The bank declines it, or no processor can take it | Try again the next day. After four tries the subscription is `Unpaid` and is not charged any more |
| The API does not answer, or does not know the result yet | Repeat **the same payment**: up to 10 times in a row, and again the next day. It does not count as a try |
| The daily function runs twice, or a message arrives twice | Nothing. That try is already done |

## See it work

The demo makes five subscriptions go through four days and the next month. Every day it runs the daily function twice at the same time, to check that nobody pays twice.

| Case | Day 1 | Day 2 | Day 3 | Day 4 | Next month | Subscription | Charges |
|---|---|---|---|---|---|---|:-:|
| The card works | Approved | | | | Approved | Active | 2 |
| The bank declines it | Declined | Declined | Declined | Declined | | Unpaid | 0 |
| No processor answers | Failed | Failed | Failed | Failed | | Unpaid | 0 |
| Charged, but the answer is lost | Approved | | | | Approved | Active | 2 |
| The result is not known at first | Approved | | | | Approved | Active | 2 |

The charges are counted at the processors, not here. Two is right: one for each month.

## Three projects that work together

```mermaid
flowchart LR
    panel[merchant-panel] --> api[payment-orchestrator]
    billing[subscription-billing] --> api
    api --> alpha[(Alpha)]
    api --> beta[(Beta)]
    style billing fill:#a8231b,stroke:#f0a59b,color:#ffffff
```

| Project | What it does |
|---|---|
| [payment-orchestrator](https://github.com/dragunDaniel/payment-orchestrator) | Charges and refunds the cards |
| [merchant-panel](https://github.com/dragunDaniel/merchant-panel) | A website where the staff of the shop see those payments and refund them |
| **subscription-billing** | Charges monthly subscriptions through the same API |

## Run it

You do not need an Azure account: Service Bus and Storage run in Docker, with the official emulators.

You need Docker, the [.NET 11 SDK](https://dotnet.microsoft.com/download) and [Azure Functions Core Tools](https://github.com/Azure/azure-functions-core-tools/releases) 4.17 or later in your PATH. Commands are for PowerShell.

1. Clone both repositories into the same folder.

   ```powershell
   git clone https://github.com/dragunDaniel/payment-orchestrator
   git clone https://github.com/dragunDaniel/subscription-billing
   ```

2. Start the payments API and leave it running. Go on when it shows its address.

   ```powershell
   ./payment-orchestrator/scripts/start.ps1
   ```

3. In another terminal, start the functions. The first time it downloads the emulators, accepting the [license](https://github.com/Azure/azure-service-bus-emulator-installer/blob/main/EMULATOR_EULA.txt) of the Service Bus one, which is free for development and testing.

   ```powershell
   ./subscription-billing/scripts/start.ps1
   ```

4. When it lists the two functions, run the demo in a third terminal.

   ```powershell
   ./subscription-billing/scripts/demo.ps1
   ```

If Windows blocks a script, run it with `powershell -ExecutionPolicy Bypass -File`, followed by its path.

During the demo, the terminal of the functions shows some errors. They are the lost answers that the demo causes on purpose, and Service Bus repeats those messages.

`Ctrl+C` stops the functions. `docker compose down`, from the `subscription-billing` folder, stops the emulators.

## Design decisions

- **The key of a payment names the month and the try, not the day.** The payments API makes one payment per key. If a try gets no clear answer, repeating it tomorrow uses the same key, so it cannot charge twice.
- **Each message says which month and which try it is.** If that try already has a result, the message is old and the function ignores it.
- **The database has the last word.** Service Bus can deliver a message twice. The primary key of a result is the subscription, the month and the try, so two copies processed at the same time cannot both be saved.
- **Due dates are counted from the first day.** A subscription that starts on 31 January is charged on 28 February and then on 31 March, not on 28 March.
- **What is late is still due.** If the functions do not run for a day, the next run charges what was left.

## Where to look in the code

| File | What it does |
|---|---|
| [BillingService.cs](src/SubscriptionBilling/BillingService.cs) | Finds what is due and charges each month once. Start here |
| [Subscription.cs](src/SubscriptionBilling/Subscription.cs) | Decides when to charge again, and when to stop |
| [ChargeRequest.cs](src/SubscriptionBilling/ChargeRequest.cs) | The message in the queue, and the key that prevents a second charge |
| [BillingFunctions.cs](src/SubscriptionBilling/BillingFunctions.cs) | The two functions: the timer and the queue |
| [BillingServiceTests.cs](tests/SubscriptionBilling.Tests/BillingServiceTests.cs) | Repeated messages, lost answers and days without running, tested |

## Tests

```powershell
dotnet test
```

They need Docker running. They use a temporary SQL Server, a clock that moves between days and a small stand-in for the payments API, which has its own tests in its repository.

## Publishing it to Azure

It has not been published. It would need an Azure account with:

- A Function App for .NET 11 in the isolated worker model.
- A Service Bus namespace with a queue called `charges`. The Basic tier is enough.
- A storage account, which the timer uses.
- An Azure SQL database.
- payment-orchestrator, published where the functions can reach it.

| Setting | What it is |
|---|---|
| `ConnectionStrings__Billing` | The SQL database |
| `PaymentsUrl`, `PaymentsApiKey` | The address and the key of payment-orchestrator |
| `ServiceBus` | The connection string of the Service Bus namespace |
| `AzureWebJobsStorage` | The storage account |

The timer runs every day at 9:00 in the time zone of the host. In Azure that is UTC, so it is 6:00 in Argentina.

## Limits

- There is no screen or API to add, cancel or reactivate subscriptions. The demo adds them to the database.
- Nobody is told when a card fails.
- Service Bus repeats a failed message at once. If the payments API is down for longer than those 10 deliveries take, the charge waits for the next day.
