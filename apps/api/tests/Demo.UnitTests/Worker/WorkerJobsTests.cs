using Demo.Jobs;
using Demo.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Demo.UnitTests.Worker;

/// <summary>The worker has every job with all it needs, which otherwise only shows when a job runs.</summary>
public sealed class WorkerJobsTests
{
    public static TheoryData<Type> Jobs =>
        [.. typeof(IJob).Assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IJob)))];

    [Theory]
    [MemberData(nameof(Jobs))]
    public void Every_job_is_scheduled_and_can_be_made(Type job)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Development, DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Demo"] = "Server=nowhere;Database=Demo",
            ["Payments:Provider"] = "Test",
            ["Media:Folder"] = Path.GetTempPath(),
            ["SigningKeys:AuditChain:CurrentKeyId"] = "k1",
            ["SigningKeys:AuditChain:Keys:k1"] = Convert.ToBase64String(new byte[32]),
        });
        builder.AddDemoWorker();
        using var host = builder.Build();
        using var scope = host.Services.CreateScope();

        scope.ServiceProvider.GetRequiredService(job).ShouldNotBeNull();
        host.Services.GetServices<IHostedService>().ShouldContain(service => service.GetType().GenericTypeArguments.Contains(job));
    }
}
