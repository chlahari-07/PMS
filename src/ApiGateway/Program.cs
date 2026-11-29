using System.Text.Json.Nodes;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// Add YARP Reverse Proxy configuration
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

// Add HttpClient for aggregating downstream Swagger JSON documents on the backend
builder.Services.AddHttpClient("SwaggerAggregator", client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
});

// Add Swagger / OpenAPI for API Gateway
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Pharmacy Management - Unified API Gateway",
        Version = "v1",
        Description = "Unified Gateway routing for Pharmacy Management Microservices."
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter JWT Bearer token format: Bearer {token}"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// Serve JavaScript helper (auto-authorize JWT on login) from wwwroot
app.UseStaticFiles();

// Unified Swagger JSON aggregation endpoint (fetches from 5001-5005 on backend and rewrites servers to port 5000)
var swaggerServiceTargets = new Dictionary<string, (string DisplayName, string ClusterId, string FallbackBaseUrl)>(StringComparer.OrdinalIgnoreCase)
{
    ["auth"] = ("AuthService", "auth-cluster", "http://localhost:5001"),
    ["inventory"] = ("InventoryService", "inventory-cluster", "http://localhost:5002"),
    ["orders"] = ("OrderService", "order-cluster", "http://localhost:5003"),
    ["payments"] = ("PaymentService", "payment-cluster", "http://localhost:5004"),
    ["salereports"] = ("SaleReportService", "salereport-cluster", "http://localhost:5005")
};

app.MapGet("/swagger-docs/{service}/v1/swagger.json", async (
    string service,
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    HttpRequest request,
    CancellationToken cancellationToken) =>
{
    if (!swaggerServiceTargets.TryGetValue(service, out var target))
    {
        return Results.NotFound(new { error = $"Unknown microservice '{service}'." });
    }

    var baseUrl = configuration[$"ReverseProxy:Clusters:{target.ClusterId}:Destinations:destination1:Address"]
                  ?? target.FallbackBaseUrl;
    var downstreamUrl = $"{baseUrl.TrimEnd('/')}/swagger/v1/swagger.json";

    try
    {
        var client = httpClientFactory.CreateClient("SwaggerAggregator");
        using var response = await client.GetAsync(downstreamUrl, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return Results.StatusCode((int)response.StatusCode);
        }

        var rawJson = await response.Content.ReadAsStringAsync(cancellationToken);
        var rootNode = JsonNode.Parse(rawJson)?.AsObject();
        if (rootNode == null)
        {
            return Results.Content(rawJson, "application/json");
        }

        // Rewrite OpenAPI servers so Swagger UI Try It Out always targets the gateway origin (http://localhost:5000)
        var gatewayOrigin = $"{request.Scheme}://{request.Host}";
        rootNode["servers"] = new JsonArray
        {
            new JsonObject
            {
                ["url"] = gatewayOrigin,
                ["description"] = "YARP API Gateway (Same-Origin)"
            }
        };

        return Results.Content(rootNode.ToJsonString(), "application/json");
    }
    catch (Exception ex)
    {
        return Results.Json(
            new { error = $"{target.DisplayName} Swagger document is unavailable at {downstreamUrl}.", detail = ex.Message },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).ExcludeFromDescription();

// Enable Unified Swagger UI at http://localhost:5000/swagger displaying all five microservices
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger-docs/auth/v1/swagger.json", "AuthService");
    c.SwaggerEndpoint("/swagger-docs/inventory/v1/swagger.json", "InventoryService");
    c.SwaggerEndpoint("/swagger-docs/orders/v1/swagger.json", "OrderService");
    c.SwaggerEndpoint("/swagger-docs/payments/v1/swagger.json", "PaymentService");
    c.SwaggerEndpoint("/swagger-docs/salereports/v1/swagger.json", "SaleReportService");
    c.RoutePrefix = "swagger";
    c.InjectJavascript("/swagger-auth.js");
});

app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

// Gateway Health endpoints
app.MapGet("/health/live", () => Results.Ok(new
{
    status = "Healthy",
    service = "ApiGateway",
    timestamp = DateTime.UtcNow
}));

app.MapGet("/health/ready", () => Results.Ok(new
{
    status = "Ready",
    service = "ApiGateway",
    routingLayer = "YARP",
    timestamp = DateTime.UtcNow
}));

// Map YARP Reverse Proxy routes
app.MapReverseProxy();

app.Run();
