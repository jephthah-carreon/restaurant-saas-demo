using Demo.Platform.Text;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.Integrations.Text;

public static class TextFilterExtensions
{
    public static IServiceCollection AddTextFilter(this IServiceCollection services) =>
        services.AddSingleton<ITextFilter, LocalTextFilter>();
}
