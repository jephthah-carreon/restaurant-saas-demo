using Demo.Api.Configuration;
using Demo.Api.Endpoints;
using Demo.Api.Health;
using Demo.Api.Middleware;
using Demo.Api.OpenApi;
using Demo.Api.Telemetry;
using Demo.Api.Tenancy;
using Demo.Data;
using Demo.Platform.Json;

if (HealthProbe.IsRequested(args))
{
    return await HealthProbe.RunAsync(HealthProbe.LiveUrl(Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS")));
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAppOptions(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDemoData();
builder.Services.ConfigureHttpJsonOptions(options => JsonDefaults.Apply(options.SerializerOptions));
builder.Services.AddApiProblemDetails();
builder.Services.AddApiHealthChecks();
builder.Services.AddApiDocuments();
builder.Services.AddApiTelemetry(builder.Configuration);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseMiddleware<HostResolutionMiddleware>();

app.MapApiHealthChecks();
app.MapOpenApi(ApiDocuments.RoutePattern);
ApiRouteGroups.Map(app);

app.Run();

return 0;
