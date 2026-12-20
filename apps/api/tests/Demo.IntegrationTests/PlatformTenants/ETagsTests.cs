using Demo.Api.Concurrency;
using Microsoft.AspNetCore.Http;

namespace Demo.IntegrationTests.PlatformTenants;

public sealed class ETagsTests
{
    private static readonly byte[] _version = [0, 0, 0, 0, 0, 0, 7, 209];

    [Fact]
    public void An_etag_is_the_row_version_quoted() => ETags.For(_version).ShouldBe("\"AAAAAAAAB9E=\"");

    [Fact]
    public void Reads_back_the_version_it_wrote()
    {
        var (kind, version) = ETags.ReadIfMatch(Request(ETags.For(_version)));

        kind.ShouldBe(IfMatchKind.Version);
        version.ShouldBe(_version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("*")]
    public void No_header_or_a_wildcard_is_missing(string? header) => ETags.ReadIfMatch(Request(header)).Kind.ShouldBe(IfMatchKind.Missing);

    [Theory]
    [InlineData("W/\"AAAAAAAAB9E=\"")]
    [InlineData("\"AAAAAAAAB9E=\", \"AAAAAAAAB9I=\"")]
    [InlineData("\"not base64!\"")]
    [InlineData("\"AAAA\"")]
    [InlineData("AAAAAAAAB9E=")]
    public void Anything_but_one_strong_etag_of_ours_never_matches(string header) =>
        ETags.ReadIfMatch(Request(header)).Kind.ShouldBe(IfMatchKind.Unmatched);

    private static HttpRequest Request(string? ifMatch)
    {
        var context = new DefaultHttpContext();
        if (ifMatch is not null)
        {
            context.Request.Headers.IfMatch = ifMatch;
        }

        return context.Request;
    }
}
