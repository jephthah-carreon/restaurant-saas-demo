using Demo.Platform.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Demo.Integrations.Email;

public static class EmailSenderExtensions
{
    public const string ProviderKey = "Email:Provider";

    /// <summary>
    /// Registers the sender named by <c>Email:Provider</c> (<c>InApp</c>, the default, or <c>Mailpit</c>) as
    /// <see cref="IEmailSender"/>, and the in-app sender under <see cref="EmailSenders.InApp"/> for demo mail.
    /// </summary>
    public static IServiceCollection AddEmailSenders(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddKeyedSingleton<IEmailSender, InAppEmailSender>(EmailSenders.InApp);
        var provider = configuration[ProviderKey] ?? "InApp";
        switch (provider)
        {
            case "InApp":
                services.AddSingleton<IEmailSender, InAppEmailSender>();
                break;
            case "Mailpit":
                services.AddOptions<SmtpOptions>()
                    .Bind(configuration.GetSection("Email:Smtp"))
                    .Validate(SmtpOptions.IsValid, "Email:Smtp needs a Host, a Port from 1 to 65535 and a From address.")
                    .ValidateOnStart();
                services.AddSingleton<IEmailSender, SmtpEmailSender>();
                break;
            default:
                throw new InvalidOperationException($"{ProviderKey} must be InApp or Mailpit; it is {provider}.");
        }

        return services;
    }
}
