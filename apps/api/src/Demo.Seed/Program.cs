using Demo.Data;
using Demo.Seed;
using Demo.Seed.Volume;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddDemoData();
builder.Services.AddDemoSeed(builder.Configuration);

using var host = builder.Build();
if (host.Services.GetRequiredService<IOptions<VolumeOptions>>().Value.Orders > 0)
{
    await host.Services.GetRequiredService<OrderVolumeSeeder>().RunAsync(CancellationToken.None);
}
else
{
    await host.Services.GetRequiredService<DemoSeeder>().RunAsync(CancellationToken.None);
}
