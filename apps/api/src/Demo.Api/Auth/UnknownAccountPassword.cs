using Demo.Platform.Identity;
using Microsoft.AspNetCore.Identity;

namespace Demo.Api.Auth;

/// <summary>
/// Checks a password for an email with no account against a throwaway hash, so a sign-in for an unknown email takes as
/// long as one with a wrong password and the timing doesn't tell which emails have accounts.
/// </summary>
internal sealed class UnknownAccountPassword(IPasswordHasher<User> hasher)
{
    private static readonly User _nobody = new();
    private static string? _hash;

    public void Check(string password)
    {
        var hash = _hash ??= hasher.HashPassword(_nobody, Guid.NewGuid().ToString());
        hasher.VerifyHashedPassword(_nobody, hash, password);
    }
}
