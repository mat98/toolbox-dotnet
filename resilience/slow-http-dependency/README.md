# Dependência HTTP lenta

Como impedir que um serviço de pagamento lento ou instável derrube o seu checkout, usando `AddStandardResilienceHandler` (.NET 10).

## Rodar

```powershell
dotnet watch run
```

O `watch` recompila ou recarrega o app quando você salva um arquivo. Para rodar sem isso, use `dotnet run`. `Ctrl+C` encerra.

O projeto não gera `.exe` (`UseAppHost=false` no `.csproj`): o app roda como DLL pelo próprio `dotnet`.

Sobe em `http://localhost:5080`. O próprio app simula o serviço de pagamento em `/mock/payments/{id}`.

## Estrutura

| Arquivo                                  | Responsabilidade                              |
|------------------------------------------|-----------------------------------------------|
| `Program.cs`                             | monta e inicia a aplicação                    |
| `Resilience/PaymentsClientExtensions.cs` | cliente HTTP com timeout, retry e circuit breaker |
| `Endpoints/CheckoutEndpoints.cs`         | `/checkout/{id}` e tratamento das falhas      |
| `Endpoints/MockPaymentEndpoints.cs`      | pagamento simulado                            |
| `Models/Payment.cs`                      | dados do pagamento                            |

## Testar

### Pelo Swagger

Abra <http://localhost:5080/swagger>, escolha `GET /checkout/{id}`, clique em **Try it out**, informe o id e depois **Execute**. O Swagger só é ligado no ambiente `Development`.

### Pelo terminal

Em outro terminal:

```powershell
curl.exe -i http://localhost:5080/checkout/1
```

| id | O mock faz       | O checkout responde | Tempo aprox. | O que mostra                  |
|----|------------------|---------------------|--------------|-------------------------------|
| 1  | responde na hora | 200                 | imediato     | caminho feliz                 |
| 2  | demora 3 s       | 503                 | 1,6 s        | timeout por tentativa + retry |
| 3  | devolve 503      | 503                 | 0,2 s        | retry em erro do servidor     |
| 4  | não encontra     | 404                 | imediato     | 404 não gera retry            |

A tabela vale com o circuito fechado. **Reinicie o app entre um cenário e outro**: chamando 1, 2, 3, 4 em sequência, as falhas do 2 e do 3 abrem o circuito e o 4 responde 503 em vez de 404.

## Por que cada cenário responde assim

### 1: sucesso (200)

O mock responde na hora, dentro dos 700 ms. Nenhuma proteção é acionada e o checkout repassa o pagamento.

### 2: dependência lenta (503 em ~1,6 s)

1. A 1ª tentativa é cancelada aos 700 ms (`AttemptTimeout`), antes dos 3 s do mock.
2. Timeout é considerado falha passageira, então há um retry após uma pausa curta (~150 ms, variável por causa do jitter).
3. A 2ª tentativa também estoura os 700 ms.
4. Sem mais retries, sobe uma `TimeoutRejectedException`. O `catch` a transforma em 503.

Conta: 700 + 150 + 700 ≈ 1,6 s, abaixo dos 2 s do `TotalRequestTimeout`. Sem essas proteções o cliente esperaria os 3 s e receberia um 200 atrasado.

### 3: dependência com erro (503 em ~0,2 s)

1. O mock devolve 503 na hora.
2. Erro 5xx é considerado passageiro, então há um retry.
3. O mock devolve 503 de novo.
4. Aqui não há exceção: a resposta chega ao checkout, e o `switch` (`>= 500`) a transforma no 503 com a mensagem amigável.

É rápido porque o tempo gasto é praticamente só a pausa do retry.

### 4: pagamento inexistente (404 imediato)

404 é uma resposta válida, não uma instabilidade: repetir daria o mesmo resultado. Por isso não há retry, o circuit breaker não conta como falha e o `switch` devolve 404.

## Cenário 5: circuit breaker aberto

Com o app recém-iniciado:

```powershell
1..3 | ForEach-Object { curl.exe -s -o NUL -w "%{http_code} em %{time_total}s`n" http://localhost:5080/checkout/3 }
```

| Chamada | Tentativas com falha | Circuito                       |
|---------|----------------------|--------------------------------|
| 1ª      | 2                    | fechado (menos de 4 tentativas)|
| 2ª      | 4                    | abre                           |
| 3ª      | nenhuma é feita      | aberto, responde na hora       |

**Por quê:** foram 4 tentativas (`MinimumThroughput`) com mais de 50% de falha (`FailureRatio`) em menos de 10 s (`SamplingDuration`).

Com o circuito aberto, o Polly lança `BrokenCircuitException` sem chamar o pagamento, e o `catch` devolve 503. Isso vale para **todos os ids**, porque o circuito é do cliente `payments` e não de cada pagamento.

Espere 6 s e chame o 1:

```powershell
curl.exe -i http://localhost:5080/checkout/1
```

Volta **200**: passados os 5 s (`BreakDuration`), o circuito deixa passar uma chamada de teste, e como ela dá certo, ele fecha.

## A configuração

| Opção                              | Valor      | Para quê                                         |
|------------------------------------|------------|--------------------------------------------------|
| `AttemptTimeout`                   | 700 ms     | limite de cada tentativa                         |
| `TotalRequestTimeout`              | 2 s        | limite da operação inteira, com retry            |
| `Retry.MaxRetryAttempts`           | 1          | no máximo 2 chamadas                             |
| `Retry.Delay` + `UseJitter`        | 150 ms     | espera variável, evita retries sincronizados     |
| `Retry.DisableForUnsafeHttpMethods`| ligado     | não repete POST etc. (evita cobrança duplicada)  |
| `CircuitBreaker.MinimumThroughput` | 4          | mínimo de tentativas antes de avaliar            |
| `CircuitBreaker.FailureRatio`      | 0,5        | abre com 50% de falhas                           |
| `CircuitBreaker.SamplingDuration`  | 10 s       | janela de avaliação                              |
| `CircuitBreaker.BreakDuration`     | 5 s        | tempo aberto                                     |

Cada tentativa conta para o circuit breaker, então uma única requisição com retry vale 2.

## Para levar

- Toda chamada externa precisa de um limite de tempo.
- Retry só onde repetir é seguro.
- Falha da dependência vira uma resposta clara (503), não um erro 500.
- Os valores são de demonstração. Em produção, ajuste pela latência real do serviço.
