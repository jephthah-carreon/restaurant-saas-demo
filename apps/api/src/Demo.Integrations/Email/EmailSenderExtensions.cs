using Demo.Platform.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.Integrations.Email;

public static class EmailSenderExtensions
{
    public const string ProviderKey = "Email:Provider";

    /// <summary>
    /// Registers the sender named by <c>Email:Provider</c> (<c>InApp</c>, the default, or <c>Mailpit</c>) behind
    /// <see cref="DemoMailGuard"/>, as the only <see cref="IEmailSender"/>.
    /// </summary>
    public static IServiceCollection AddEmailSenders(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<InAppEmailSender>();
        var provider = configuration[ProviderKey];
        if (string.IsNullOrWhiteSpace(provider) || provider.Equals("InApp", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<InAppEmailSender>());
        }
        else if (provider.Equals("Mailpit", StringComparison.OrdinalIgnoreCase))
        {
            services.AddOptions<SmtpOptions>()
                .Bind(configuration.GetSection("Email:Smtp"))
                .Validate(SmtpOptions.IsValid, "Email:Smtp needs a catcher Host (loopback or a Compose service name), a Port from 1 to 65535, a From address and a Timeout from 00:00:01 to 00:01:00.")
                .ValidateOnStart();
            services.AddSingleton<SmtpEmailSender>();
            services.AddSingleton<IEmailSender>(sp =>
                new DemoMailGuard(sp.GetRequiredService<SmtpEmailSender>(), sp.GetRequiredService<InAppEmailSender>()));
        }
        else
        {
            throw new InvalidOperationException($"{ProviderKey} must be InApp or Mailpit; it is {provider}.");
        }

        return services;
    }
}
