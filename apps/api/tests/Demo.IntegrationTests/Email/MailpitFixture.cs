using System.Net.Http.Json;
using System.Text.Json;
using Demo.IntegrationTests.Sql;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Demo.IntegrationTests.Email;

/// <summary>A Mailpit container, the image Compose runs, so tests can send over SMTP and read the mail back.</summary>
public sealed class MailpitFixture : IAsyncLifetime
{
    private const int SmtpPort = 1025;
    private const int ApiPort = 8025;

    private readonly IContainer _container = new ContainerBuilder(ComposeMailpitImage())
        .WithPortBinding(SmtpPort, true)
        .WithPortBinding(ApiPort, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPath("/livez").ForPort(ApiPort)))
        .Build();

    private HttpClient _api = null!;

    public string Host => _container.Hostname;

    public int Port => _container.GetMappedPublicPort(SmtpPort);

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync(TestContext.Current.CancellationToken);
        _api = new HttpClient { BaseAddress = new Uri($"http://{_container.Hostname}:{_container.GetMappedPublicPort(ApiPort)}") };
    }

    public async ValueTask DisposeAsync()
    {
        _api?.Dispose();
        await _container.DisposeAsync();
    }

    /// <summary>One caught message: its Message-ID (without brackets) and its plain and HTML bodies.</summary>
    public async Task<(string MessageId, string Text, string Html)> MessageAsync(string to)
    {
        var list = await _api.GetFromJsonAsync<JsonElement>("/api/v1/messages", TestContext.Current.CancellationToken);
        var id = list.GetProperty("messages").EnumerateArray()
            .Single(message => message.GetProperty("To")[0].GetProperty("Address").GetString() == to).GetProperty("ID").GetString();
        var message = await _api.GetFromJsonAsync<JsonElement>($"/api/v1/message/{id}", TestContext.Current.CancellationToken);
        return (message.GetProperty("MessageID").GetString()!, message.GetProperty("Text").GetString()!, message.GetProperty("HTML").GetString()!);
    }

    /// <summary>The recipients and subjects of every caught message.</summary>
    public async Task<IReadOnlyList<(string To, string Subject)>> MessagesAsync()
    {
        var body = await _api.GetFromJsonAsync<JsonElement>("/api/v1/messages", TestContext.Current.CancellationToken);
        return [.. body.GetProperty("messages").EnumerateArray().Select(message => (
            message.GetProperty("To")[0].GetProperty("Address").GetString()!,
            message.GetProperty("Subject").GetString()!))];
    }

    public async Task ClearAsync()
    {
        using var response = await _api.DeleteAsync("/api/v1/messages", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>The Mailpit image pinned in docker-compose.yml, so the tests and the stack never drift apart.</summary>
    private static string ComposeMailpitImage() =>
        File.ReadAllLines(SqlServerFixture.RepositoryFile("docker-compose.yml"))
            .Select(line => line.Trim())
            .First(line => line.StartsWith("image: axllent/mailpit:", StringComparison.Ordinal))["image: ".Length..];
}
