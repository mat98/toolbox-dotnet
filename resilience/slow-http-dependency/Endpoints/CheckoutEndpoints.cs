using Polly.CircuitBreaker;
using Polly.Timeout;
using SlowHttpDependency.Models;
using SlowHttpDependency.Resilience;

namespace SlowHttpDependency.Endpoints;

// Checkout: consulta o pagamento e traduz o resultado para quem chamou.
public static class CheckoutEndpoints
{
    public static void MapCheckoutEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/checkout/{id:int}", GetCheckoutAsync)
            // Informa ao Swagger quais respostas este endpoint pode devolver.
            .Produces<Payment>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static async Task<IResult> GetCheckoutAsync(
        int id, IHttpClientFactory factory, CancellationToken ct)
    {
        try
        {
            // Cria o cliente de pagamento. As proteções agem nesta chamada.
            var client = factory.CreateClient(PaymentsClientExtensions.ClientName);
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
    }

    // Resposta padrão (503) para quando não dá para saber o status do pagamento.
    private static IResult PaymentUnavailable() =>
        Results.Problem("O status do pagamento está temporariamente indisponível.",
            statusCode: 503);
}
