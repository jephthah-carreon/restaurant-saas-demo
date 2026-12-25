using Demo.Data;
using Demo.Seed;
using Demo.Seed.Volume;
using Microsoft.Extensions.Options;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddDemoData();
builder.Services.AddDemoSeed(builder.Configuration);

using var host = builder.Build();
var volume = host.Services.GetRequiredService<IOptions<VolumeOptions>>().Value;
if (volume.Register)
{
    await host.Services.GetRequiredService<VolumeRegistration>().RunAsync(CancellationToken.None);
}
else if (builder.Configuration[$"{VolumeOptions.SectionName}:{nameof(VolumeOptions.Orders)}"] is not null)
{
    await host.Services.GetRequiredService<OrderVolumeSeeder>().RunAsync(CancellationToken.None);
}
else
{
    await host.Services.GetRequiredService<DemoSeeder>().RunAsync(CancellationToken.None);
}
