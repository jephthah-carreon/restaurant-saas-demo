using Demo.Api.Access;
using Demo.Api.Audit;
using Demo.Api.AuditLog;
using Demo.Api.Auth;
using Demo.Api.Configuration;
using Demo.Api.DemoSignIn;
using Demo.Api.Devices;
using Demo.Api.Endpoints;
using Demo.Api.Health;
using Demo.Api.Menus;
using Demo.Api.Middleware;
using Demo.Api.Notices;
using Demo.Api.OpenApi;
using Demo.Api.Payments;
using Demo.Api.PlatformAuditLog;
using Demo.Api.PlatformAuth;
using Demo.Api.PlatformHealth;
using Demo.Api.PlatformStaff;
using Demo.Api.PlatformSupport;
using Demo.Api.PlatformTenants;
using Demo.Api.PlatformUsers;
using Demo.Api.RateLimiting;
using Demo.Api.Security;
using Demo.Api.Settings;
using Demo.Api.Storefront;
using Demo.Api.Stores;
using Demo.Api.Support;
using Demo.Api.Taxes;
using Demo.Api.Telemetry;
using Demo.Api.Tenancy;
using Demo.Data;
using Demo.Data.Messaging;
using Demo.Features.Menus;
using Demo.Features.Ordering;
using Demo.Features.Taxes;
using Demo.Integrations.Media;
using Demo.Integrations.Text;
using Demo.Platform.Json;

if (HealthProbe.IsRequested(args))
{
    return await HealthProbe.RunAsync(HealthProbe.LiveUrl(Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS")));
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAppOptions(builder.Configuration);
builder.Services.AddKeyStorage(builder.Configuration);
builder.Services.Configure<DemoOptions>(builder.Configuration.GetSection(DemoOptions.SectionName));
builder.Services.AddScoped<DemoStaffCleanup>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDemoData();
builder.Services.AddOutboxDispatcher();
builder.Services.AddBlobStore(builder.Configuration);
builder.Services.AddImageProcessor();
builder.Services.AddTextFilter();
builder.Services.AddSingleton<MediaUrls>();
builder.Services.AddScoped<MenuResolver>();
builder.Services.AddScoped<StoreTermsReader>();
builder.Services.AddSingleton<ITaxCalculator, TaxCalculator>();
builder.Services.AddSingleton<OrderPricer>();
builder.Services.ConfigureHttpJsonOptions(options => JsonDefaults.Apply(options.SerializerOptions));
builder.Services.AddApiProblemDetails();
builder.Services.AddValidation();
builder.Services.AddTenantSignIn();
builder.Services.AddPlatformSignIn();
builder.Services.AddSupportAccess();
builder.Services.AddRecentMfaPolicy();
builder.Services.AddCsrfDefences();
builder.Services.AddRateLimits(builder.Configuration);
builder.Services.AddEndpointAccess();
builder.Services.AddApiHealthChecks();
builder.Services.AddApiDocuments();
builder.Services.AddApiTelemetry(builder.Configuration);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseRateLimiter();
app.Services.GetRequiredService<RateLimitRejections>(); // Counts from the start, not from the first refusal.
app.UseMiddleware<HostResolutionMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseAuditContext();
app.UseCsrfDefences();
app.UseEndpointAccess();

app.MapApiHealthChecks();
app.MapOpenApi(ApiDocuments.RoutePattern);
var routeGroups = ApiRouteGroups.Map(app);
StorefrontEndpoints.Map(routeGroups);
QuoteEndpoints.Map(routeGroups.Storefront);
AuthEndpoints.Map(routeGroups.Auth);
MfaEndpoints.Map(routeGroups.Auth);
InviteEndpoints.MapAuth(routeGroups.Auth);
PasswordResetEndpoints.Map(routeGroups.Auth);
InviteEndpoints.MapBackoffice(routeGroups.Backoffice);
SecuritySettingsEndpoints.Map(routeGroups.Backoffice);
MeEndpoints.Map(routeGroups.Backoffice);
NoticeEndpoints.Map(routeGroups.Backoffice);
AuditLogEndpoints.Map(routeGroups.Backoffice);
DeviceEndpoints.Map(routeGroups.Backoffice);
PaymentSettingsEndpoints.Map(routeGroups.Backoffice);
MenuEndpoints.Map(routeGroups.Backoffice);
StoreMenuEndpoints.Map(routeGroups.Backoffice);
StoreHoursEndpoints.Map(routeGroups.Backoffice);
StoreOrderingEndpoints.Map(routeGroups.Backoffice);
StoreTaxEndpoints.Map(routeGroups.Backoffice);
PlatformAuthEndpoints.Map(routeGroups.Platform);
PlatformTenantEndpoints.Map(routeGroups.Platform);
PlatformStoreEndpoints.Map(routeGroups.Platform);
PlatformDeviceEndpoints.Map(routeGroups.Platform);
PlatformPaymentEndpoints.Map(routeGroups.Platform);
PlatformPlanEndpoints.Map(routeGroups.Platform);
PlatformUserEndpoints.Map(routeGroups.Platform);
PlatformStaffEndpoints.Map(routeGroups.Platform);
PlatformAuditEndpoints.Map(routeGroups.Platform);
SupportSessionEndpoints.Map(routeGroups.Platform);
PlatformHealthEndpoints.Map(routeGroups.Platform);
DemoSignInEndpoints.MapTenant(routeGroups.Auth);
SupportSignInEndpoints.Map(routeGroups.Auth);
DemoSignInEndpoints.MapPlatform(routeGroups.Platform);

app.Run();

return 0;
