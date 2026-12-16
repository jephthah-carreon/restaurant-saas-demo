using System.Buffers.Binary;
using System.Buffers.Text;
using System.Formats.Cbor;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Demo.IntegrationTests.Auth;

/// <summary>
/// A passkey authenticator in memory: one ES256 credential that answers WebAuthn creation and request options the way a
/// browser hands them to the page, with "none" attestation and the user present and verified.
/// </summary>
internal sealed class SoftwareAuthenticator(string rpId) : IDisposable
{
    private const byte UserPresent = 0x01;
    private const byte UserVerified = 0x04;
    private const byte AttestedCredentialData = 0x40;
    private static readonly string[] _transports = ["internal"];

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private byte[] _userHandle = [];
    private uint _signCount;

    public byte[] CredentialId { get; } = RandomNumberGenerator.GetBytes(16);

    public string Id => Base64Url.EncodeToString(CredentialId);

    /// <summary>Answers <c>navigator.credentials.create</c> for a page on <paramref name="origin"/>.</summary>
    public JsonElement Create(JsonElement creationOptions, string origin)
    {
        _userHandle = Base64Url.DecodeFromChars(creationOptions.GetProperty("user").GetProperty("id").GetString());
        var clientData = ClientData("webauthn.create", creationOptions.GetProperty("challenge").GetString()!, origin);
        var parameters = _key.ExportParameters(includePrivateParameters: false);

        var publicKey = new CborWriter(CborConformanceMode.Lax);
        publicKey.WriteStartMap(5);
        publicKey.WriteInt32(1);
        publicKey.WriteInt32(2);
        publicKey.WriteInt32(3);
        publicKey.WriteInt32(-7);
        publicKey.WriteInt32(-1);
        publicKey.WriteInt32(1);
        publicKey.WriteInt32(-2);
        publicKey.WriteByteString(parameters.Q.X!);
        publicKey.WriteInt32(-3);
        publicKey.WriteByteString(parameters.Q.Y!);
        publicKey.WriteEndMap();

        var length = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)CredentialId.Length);
        byte[] authenticatorData =
        [
            .. AuthenticatorData(UserPresent | UserVerified | AttestedCredentialData, 0),
            .. new byte[16],
            .. length,
            .. CredentialId,
            .. publicKey.Encode(),
        ];

        var attestation = new CborWriter(CborConformanceMode.Lax);
        attestation.WriteStartMap(3);
        attestation.WriteTextString("fmt");
        attestation.WriteTextString("none");
        attestation.WriteTextString("attStmt");
        attestation.WriteStartMap(0);
        attestation.WriteEndMap();
        attestation.WriteTextString("authData");
        attestation.WriteByteString(authenticatorData);
        attestation.WriteEndMap();

        return Credential(new
        {
            clientDataJSON = Base64Url.EncodeToString(clientData),
            attestationObject = Base64Url.EncodeToString(attestation.Encode()),
            transports = _transports,
        });
    }

    /// <summary>
    /// Answers <c>navigator.credentials.get</c> for a page on <paramref name="origin"/>, counting each use, or with the
    /// given <paramref name="signCount"/>.
    /// </summary>
    public JsonElement Get(JsonElement requestOptions, string origin, uint? signCount = null)
    {
        _signCount = signCount ?? _signCount + 1;
        var clientData = ClientData("webauthn.get", requestOptions.GetProperty("challenge").GetString()!, origin);
        var authenticatorData = AuthenticatorData(UserPresent | UserVerified, _signCount);
        var signature = _key.SignData(
            [.. authenticatorData, .. SHA256.HashData(clientData)], HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

        return Credential(new
        {
            clientDataJSON = Base64Url.EncodeToString(clientData),
            authenticatorData = Base64Url.EncodeToString(authenticatorData),
            signature = Base64Url.EncodeToString(signature),
            userHandle = Base64Url.EncodeToString(_userHandle),
        });
    }

    public void Dispose() => _key.Dispose();

    private byte[] AuthenticatorData(byte flags, uint signCount)
    {
        var count = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(count, signCount);
        return [.. SHA256.HashData(Encoding.UTF8.GetBytes(rpId)), flags, .. count];
    }

    private static byte[] ClientData(string type, string challenge, string origin) =>
        JsonSerializer.SerializeToUtf8Bytes(new { type, challenge, origin, crossOrigin = false });

    private JsonElement Credential(object response) => JsonSerializer.SerializeToElement(new
    {
        id = Id,
        rawId = Id,
        type = "public-key",
        response,
        clientExtensionResults = new { },
        authenticatorAttachment = "platform",
    });
}
