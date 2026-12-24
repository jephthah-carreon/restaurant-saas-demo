using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Demo.Api.VisitorRestaurants;

/// <summary>
/// What lets a browser into a visitor's own restaurant (D1.2m): a code in a link from the admin app, good for a minute,
/// that the restaurant's host swaps for a cookie good until the restaurant's day is over. Both name the restaurant, so
/// neither works for the next one at the same address, and nothing about them is stored.
/// </summary>
internal sealed class VisitorPasses(IDataProtectionProvider protection, TimeProvider time)
{
    public const string CookieName = "__Host-visitor";

    /// <summary>
    /// Carries the code. No other site can send a header of its own here, which stands in for the antiforgery token:
    /// handing that out would tell a stranger that the address is taken.
    /// </summary>
    public const string CodeHeader = "X-Visit-Code";

    private const int Length = 16 + (2 * sizeof(long));

    private static readonly TimeSpan _codeLifetime = TimeSpan.FromMinutes(1);

    private readonly IDataProtector _codes = protection.CreateProtector("Demo.Api.VisitorRestaurants.Code.v1");
    private readonly IDataProtector _cookies = protection.CreateProtector("Demo.Api.VisitorRestaurants.Cookie.v1");

    public string CodeFor(Guid tenantId, DateTimeOffset endsAt) =>
        Write(_codes, tenantId, time.GetUtcNow() + _codeLifetime, endsAt);

    /// <summary>Whether the request comes from a browser that was let in.</summary>
    public bool HasCookie(HttpRequest request, Guid tenantId) => Read(_cookies, request.Cookies[CookieName], tenantId) is not null;

    /// <summary>When the restaurant that the request's code is for ends; <see langword="null"/> for a code that isn't good here and now.</summary>
    public DateTimeOffset? EndOf(HttpRequest request, Guid tenantId) => Read(_codes, request.Headers[CodeHeader], tenantId);

    public void SetCookie(HttpResponse response, Guid tenantId, DateTimeOffset endsAt) =>
        response.Cookies.Append(CookieName, Write(_cookies, tenantId, endsAt, endsAt), new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = "/",
            IsEssential = true,
            Expires = endsAt,
        });

    private static string Write(IDataProtector protector, Guid tenantId, DateTimeOffset until, DateTimeOffset endsAt)
    {
        var pass = new byte[Length];
        tenantId.TryWriteBytes(pass);
        BinaryPrimitives.WriteInt64BigEndian(pass.AsSpan(16), until.UtcTicks);
        BinaryPrimitives.WriteInt64BigEndian(pass.AsSpan(16 + sizeof(long)), endsAt.UtcTicks);
        return Base64Url.EncodeToString(protector.Protect(pass));
    }

    private DateTimeOffset? Read(IDataProtector protector, string? text, Guid tenantId)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        byte[] pass;
        try
        {
            pass = protector.Unprotect(Base64Url.DecodeFromChars(text));
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            return null;
        }

        return pass.Length == Length
            && new Guid(pass.AsSpan(0, 16)) == tenantId
            && BinaryPrimitives.ReadInt64BigEndian(pass.AsSpan(16)) > time.GetUtcNow().UtcTicks
            ? new DateTimeOffset(BinaryPrimitives.ReadInt64BigEndian(pass.AsSpan(16 + sizeof(long))), TimeSpan.Zero)
            : null;
    }
}

/// <summary>
/// Endpoint metadata: the one endpoint of a visitor's own restaurant that a browser without the cookie may reach, with a
/// good code. Every other restaurant's host answers it 404.
/// </summary>
internal sealed class SwapsVisitCode;
