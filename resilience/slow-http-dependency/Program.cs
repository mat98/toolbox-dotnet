using SlowHttpDependency.Endpoints;
using SlowHttpDependency.Resilience;

var builder = WebApplication.CreateBuilder(args);

// Cliente de pagamento com resiliência (ver Resilience/).
builder.Services.AddPaymentsClient();

// Registra o Swagger, a página para testar os endpoints.
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Liga o Swagger apenas no ambiente de desenvolvimento.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Endpoints (ver Endpoints/).
app.MapCheckoutEndpoints();
app.MapMockPaymentEndpoints();

// Inicia o servidor.
app.Run();
