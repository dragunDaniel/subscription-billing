using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SubscriptionBilling;

var builder = FunctionsApplication.CreateBuilder(args);

var connectionString = Required("ConnectionStrings:Billing");
var paymentsUrl = Required("PaymentsUrl");
var paymentsApiKey = Required("PaymentsApiKey");

// Entity Framework reports every failed command, even one that is handled. The others are logged by the host.
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.None);
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<BillingDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddHttpClient<PaymentsClient>(client =>
{
    client.BaseAddress = new Uri($"{paymentsUrl.TrimEnd('/')}/");
    client.DefaultRequestHeaders.Add("X-Api-Key", paymentsApiKey);
});
builder.Services.AddScoped<BillingService>();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Database.MigrateAsync();
}

await app.RunAsync();

string Required(string key) =>
    builder.Configuration[key] is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"Missing configuration value '{key}'.");
