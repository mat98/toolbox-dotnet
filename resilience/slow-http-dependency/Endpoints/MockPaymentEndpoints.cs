using SlowHttpDependency.Models;

namespace SlowHttpDependency.Endpoints;

// Simulação local da integração de pagamento.
public static class MockPaymentEndpoints
{
    public static void MapMockPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/mock/payments/{id:int}", GetPaymentAsync);
    }

    private static async Task<IResult> GetPaymentAsync(int id, CancellationToken ct)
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
    }
}
