using System.Diagnostics;

namespace Demo.Worker.Scheduling;

internal static class JobTelemetry
{
    public const string SourceName = "Demo.Worker.Jobs";

    public static ActivitySource Source { get; } = new(SourceName);
}
