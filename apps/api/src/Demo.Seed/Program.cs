using Demo.Data;
using Demo.Seed;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddDemoData();
builder.Services.AddDemoSeed(builder.Configuration);

using var host = builder.Build();
await host.Services.GetRequiredService<DemoSeeder>().RunAsync(CancellationToken.None);
