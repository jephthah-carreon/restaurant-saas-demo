using Demo.Platform.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.Integrations.Media;

public static class MediaExtensions
{
    /// <summary>Registers the <see cref="IBlobStore"/>: the folder in <c>Media:Folder</c>.</summary>
    public static IServiceCollection AddBlobStore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MediaOptions>()
            .Bind(configuration.GetSection(MediaOptions.SectionName))
            .Validate(options => Path.IsPathRooted(options.Folder), "Media:Folder must be an absolute path.")
            .ValidateOnStart();
        return services.AddSingleton<IBlobStore, LocalBlobStore>();
    }

    public static IServiceCollection AddImageProcessor(this IServiceCollection services) =>
        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
}
