using System.Net.Http.Json;
using Microsoft.Extensions.Http.Resilience;
using Polly.CircuitBreaker;
using Polly.Timeout;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddHttpClient("payments", client =>
    {
        client.BaseAddress = new Uri("http://localhost:5080");
    })
    .AddStandardResilienceHandler(o =>
    {
        o.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(700);
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(2);

        o.Retry.MaxRetryAttempts = 1;
        o.Retry.Delay = TimeSpan.FromMilliseconds(150);
        o.Retry.UseJitter = true;
        o.Retry.DisableForUnsafeHttpMethods();

        o.CircuitBreaker.MinimumThroughput = 4;
        o.CircuitBreaker.FailureRatio = 0.5;
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(10);
        o.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(5);
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/checkout/{id:int}", async Task<IResult> (
    int id, IHttpClientFactory factory, CancellationToken ct) =>
{
    try
    {
        var client = factory.CreateClient("payments");
        using var response = await client.GetAsync($"/mock/payments/{id}", ct);

        if (!response.IsSuccessStatusCode)
        {
            return (int)response.StatusCode switch
            {
                404 => Results.NotFound(),
                429 or >= 500 => PaymentUnavailable(),
                _ => Results.StatusCode(502)
            };
        }

        var payment = await response.Content.ReadFromJsonAsync<Payment>(ct);
        return payment is null ? Results.StatusCode(502) : Results.Ok(payment);
    }
    catch (Exception ex) when (ex is TimeoutRejectedException
        or BrokenCircuitException or HttpRequestException)
    {
        return PaymentUnavailable();
    }
})
.Produces<Payment>()
.Produces(StatusCodes.Status404NotFound)
.Produces(StatusCodes.Status502BadGateway)
.ProducesProblem(StatusCodes.Status503ServiceUnavailable);

// Simulação local da integração de pagamento.
app.MapGet("/mock/payments/{id:int}", async Task<IResult> (
    int id, CancellationToken ct) =>
{
    if (id == 2)
        await Task.Delay(TimeSpan.FromSeconds(3), ct);

    if (id == 3)
        return Results.StatusCode(503);

    return id is 1 or 2
        ? Results.Ok(new Payment(id, "approved"))
        : Results.NotFound();
});

app.Run();

static IResult PaymentUnavailable() =>
    Results.Problem("O status do pagamento está temporariamente indisponível.",
        statusCode: 503);

record Payment(int Id, string Status);
