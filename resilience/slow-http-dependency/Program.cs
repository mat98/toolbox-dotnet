using System.Net.Http.Json;
using Microsoft.Extensions.Http.Resilience;
using Polly.CircuitBreaker;
using Polly.Timeout;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Cliente HTTP do serviço de pagamento, com proteções contra lentidão e falhas.
// ---------------------------------------------------------------------------
builder.Services
    .AddHttpClient("payments", client =>
    {
        client.BaseAddress = new Uri("http://localhost:5080");
    })
    .AddStandardResilienceHandler(o =>
    {
        // Tempo limite de cada tentativa.
        o.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(700);
        // Tempo limite da operação inteira, somando tentativas e pausas.
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(2);

        // Retry: repete uma única vez quando a falha parece passageira.
        o.Retry.MaxRetryAttempts = 1;
        // Pausa base antes de repetir.
        o.Retry.Delay = TimeSpan.FromMilliseconds(150);
        // Varia a pausa para vários clientes não repetirem ao mesmo tempo.
        o.Retry.UseJitter = true;
        // Não repete POST, PUT, DELETE etc. (evita, por exemplo, cobrar duas vezes).
        o.Retry.DisableForUnsafeHttpMethods();

        // Circuit breaker: para de chamar um serviço que está falhando.
        // Só avalia depois de pelo menos 4 tentativas...
        o.CircuitBreaker.MinimumThroughput = 4;
        // ...abre se 50% ou mais delas falharem...
        o.CircuitBreaker.FailureRatio = 0.5;
        // ...dentro de uma janela de 10 segundos.
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(10);
        // Fica aberto por 5 segundos antes de testar o serviço de novo.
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

// ---------------------------------------------------------------------------
// Checkout: consulta o pagamento e traduz o resultado para quem chamou.
// ---------------------------------------------------------------------------
app.MapGet("/checkout/{id:int}", async Task<IResult> (
    int id, IHttpClientFactory factory, CancellationToken ct) =>
{
    try
    {
        // Cria o cliente configurado acima. As proteções agem nesta chamada.
        var client = factory.CreateClient("payments");
        // O "ct" cancela a chamada se quem pediu o checkout desistir.
        using var response = await client.GetAsync($"/mock/payments/{id}", ct);

        // O serviço respondeu, mas com um status de erro.
        if (!response.IsSuccessStatusCode)
        {
            return (int)response.StatusCode switch
            {
                404 => Results.NotFound(),             // pagamento não existe
                429 or >= 500 => PaymentUnavailable(), // sobrecarregado ou com erro
                _ => Results.StatusCode(502)           // resposta inesperada
            };
        }

        // Sucesso: converte o JSON em Payment. Corpo "null" vira 502.
        var payment = await response.Content.ReadFromJsonAsync<Payment>(ct);
        return payment is null ? Results.StatusCode(502) : Results.Ok(payment);
    }
    // Não houve resposta: timeout, circuito aberto ou falha de rede.
    catch (Exception ex) when (ex is TimeoutRejectedException
        or BrokenCircuitException or HttpRequestException)
    {
        return PaymentUnavailable();
    }
})
// Informa ao Swagger quais respostas este endpoint pode devolver.
.Produces<Payment>()
.Produces(StatusCodes.Status404NotFound)
.Produces(StatusCodes.Status502BadGateway)
.ProducesProblem(StatusCodes.Status503ServiceUnavailable);

// ---------------------------------------------------------------------------
// Simulação local da integração de pagamento.
// ---------------------------------------------------------------------------
app.MapGet("/mock/payments/{id:int}", async Task<IResult> (
    int id, CancellationToken ct) =>
{
    // id 2: serviço lento (3 s, acima do limite de 700 ms).
    if (id == 2)
        await Task.Delay(TimeSpan.FromSeconds(3), ct);

    // id 3: serviço com erro.
    if (id == 3)
        return Results.StatusCode(503);

    // ids 1 e 2 existem; qualquer outro não é encontrado.
    return id is 1 or 2
        ? Results.Ok(new Payment(id, "approved"))
        : Results.NotFound();
});

// Inicia o servidor.
app.Run();

// Resposta padrão (503) para quando não dá para saber o status do pagamento.
static IResult PaymentUnavailable() =>
    Results.Problem("O status do pagamento está temporariamente indisponível.",
        statusCode: 503);

// Dados de um pagamento.
record Payment(int Id, string Status);
