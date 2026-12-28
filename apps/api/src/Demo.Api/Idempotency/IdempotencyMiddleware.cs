using System.Security.Cryptography;
using System.Text;
using Demo.Api.Errors;
using Demo.Platform.Audit;
using Demo.Platform.Errors;
using Demo.Platform.Idempotency;
using Microsoft.Net.Http.Headers;

namespace Demo.Api.Idempotency;

/// <summary>
/// Does the work of an endpoint marked <see cref="IdempotencyKeyRequired"/> once per key, and gives a repeated request the
/// first answer. Only a successful answer is kept: a refusal changed nothing, so the same key can be sent again. An
/// endpoint must therefore change nothing when it refuses. One that throws may have done part of its work, so its key
/// stays held for <see cref="IdempotencyKey.HeldFor"/>.
/// </summary>
internal sealed partial class IdempotencyMiddleware(RequestDelegate next, ILogger<IdempotencyMiddleware> logger)
{
    public const string HeaderName = "Idempotency-Key";

    /// <summary>The largest body read: the whole of it is hashed before the endpoint can refuse it.</summary>
    public const int MaxBodyBytes = 64 * 1024;

    /// <summary>Says that the answer is a kept one.</summary>
    public const string ReplayedHeaderName = "Idempotent-Replayed";

    /// <summary>The key of a request that got past here.</summary>
    public static Guid KeyOf(HttpContext context) => Guid.Parse(context.Request.Headers[HeaderName].ToString());

    public async Task InvokeAsync(HttpContext context, IdempotencyKeys keys, AuditContextHolder audit)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<IdempotencyKeyRequired>() is null)
        {
            await next(context);
            return;
        }

        if (!Guid.TryParse(context.Request.Headers[HeaderName].ToString(), out var key) || key == Guid.Empty)
        {
            await ApiProblems.For(ErrorCatalogue.IdempotencyKeyRequired, $"Send a new UUID in {HeaderName}.").ExecuteAsync(context);
            return;
        }

        if (await ReadBodyAsync(context.Request, context.RequestAborted) is not { } sent)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        using var requestBody = new MemoryStream(sent, writable: false);
        context.Request.Body = requestBody;
        var claimId = Guid.NewGuid();
        var hash = Hash(context.Request, Asker(audit.Current), sent);
        Guid? orderId = Guid.TryParse(context.GetRouteValue("orderId")?.ToString(), out var about) ? about : null;
        var (outcome, kept) = await keys.ClaimAsync(key, claimId, hash, orderId, context.RequestAborted);
        switch (outcome)
        {
            case ClaimOutcome.Claimed:
                await WorkAsync(context, keys, key, claimId);
                break;
            case ClaimOutcome.Answered:
                context.Response.Headers[ReplayedHeaderName] = "true";
                await AnswerAsync(context.Response, kept!, context.RequestAborted);
                break;
            case ClaimOutcome.Unreadable:
                await ApiProblems.For(ErrorCatalogue.Conflict, "This was already done, and its answer can't be shown again.").ExecuteAsync(context);
                break;
            case ClaimOutcome.Reused:
                await ApiProblems.For(ErrorCatalogue.IdempotencyKeyReused, "Send a new key with a changed request.").ExecuteAsync(context);
                break;
            default:
                context.Response.Headers.RetryAfter = "1";
                await ApiProblems.For(ErrorCatalogue.IdempotencyInProgress).ExecuteAsync(context);
                break;
        }
    }

    private async Task WorkAsync(HttpContext context, IdempotencyKeys keys, Guid key, Guid claimId)
    {
        var response = context.Response;
        var client = response.Body;
        using var body = new MemoryStream();
        response.Body = body;
        // Work that has begun is finished and its answer kept, even when the client goes away: it will ask again.
        var clientGone = context.RequestAborted;
        context.RequestAborted = CancellationToken.None;
        try
        {
            await next(context);
        }
        catch (BadHttpRequestException)
        {
            // The body couldn't be read, so the endpoint never ran.
            await TryAsync(() => keys.ReleaseAsync(key, claimId));
            throw;
        }
        finally
        {
            response.Body = client;
            context.RequestAborted = clientGone;
        }

        await TryAsync(() => response.StatusCode is >= 200 and < 300
            ? keys.CompleteAsync(key, claimId, new(
                response.StatusCode,
                response.ContentType,
                response.Headers.Location,
                response.Headers.ETag,
                response.Headers.CacheControl,
                body.ToArray()))
            : keys.ReleaseAsync(key, claimId));

        body.Position = 0;
        await body.CopyToAsync(client, context.RequestAborted);
    }

    /// <summary>The work is over either way, so a failure here is logged and never replaces the endpoint's own answer.</summary>
    private async Task TryAsync(Func<Task> write)
    {
        try
        {
            await write();
        }
#pragma warning disable CA1031 // Any failure: the endpoint's answer matters more.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogNotSettled(logger, exception);
        }
    }

    private static async Task AnswerAsync(HttpResponse response, KeptResponse kept, CancellationToken cancellationToken)
    {
        response.StatusCode = kept.Status;
        response.ContentType = kept.ContentType;
        if (kept.Location is not null)
        {
            response.Headers.Location = kept.Location;
        }

        if (kept.ETag is not null)
        {
            response.Headers.ETag = kept.ETag;
        }

        if (kept.CacheControl is not null)
        {
            response.Headers.CacheControl = kept.CacheControl;
        }

        if (kept.Body.Length > 0)
        {
            await response.Body.WriteAsync(kept.Body, cancellationToken);
        }
    }

    /// <summary>The whole body, or <see langword="null"/> when it is over the limit.</summary>
    private static async Task<byte[]?> ReadBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxBodyBytes + 1];
        var read = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        return read > MaxBodyBytes ? null : buffer[..read];
    }

    /// <summary>Names a member, platform staff in a support session, or nobody in particular.</summary>
    private static string Asker(IAuditContext? actor) => actor is null ? "" : $"{actor.ActorType}:{actor.ActorId}:{actor.UserId}";

    /// <summary>
    /// Who asked is part of the request, so one person's key never gives another their answer. So is <c>If-Match</c>: the
    /// same change to a newer version is another request.
    /// </summary>
    private static byte[] Hash(HttpRequest request, string asker, byte[] body)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(
            $"{asker}\n{request.Method}\n{request.Path}{request.QueryString}\n{request.Headers[HeaderNames.IfMatch]}\n"));
        hash.AppendData(body);
        return hash.GetHashAndReset();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "An idempotency key could not be settled; it stays held for a short while")]
    private static partial void LogNotSettled(ILogger logger, Exception exception);
}
