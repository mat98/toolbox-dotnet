using Microsoft.Extensions.Http.Resilience;

namespace SlowHttpDependency.Resilience;

// Cliente HTTP do serviço de pagamento, com proteções contra lentidão e falhas.
public static class PaymentsClientExtensions
{
    // Nome usado para registrar o cliente e para pedi-lo depois.
    public const string ClientName = "payments";

    public static IServiceCollection AddPaymentsClient(this IServiceCollection services)
    {
        services
            .AddHttpClient(ClientName, client =>
            {
                // Aponta para o próprio app, onde está o pagamento simulado.
                client.BaseAddress = new Uri("http://localhost:5080");
            })
            // É esta chamada que cria o timeout, o retry e o circuit breaker.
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

        return services;
    }
}
