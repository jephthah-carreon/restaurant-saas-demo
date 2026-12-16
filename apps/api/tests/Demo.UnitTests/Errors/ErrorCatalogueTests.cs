using System.Reflection;
using System.Text.RegularExpressions;
using Demo.Platform.Errors;

namespace Demo.UnitTests.Errors;

public sealed partial class ErrorCatalogueTests
{
    [Fact]
    public void Every_defined_error_is_in_the_list_once()
    {
        var defined = typeof(ErrorCatalogue).GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(ErrorDefinition))
            .Select(property => (ErrorDefinition)property.GetValue(null)!)
            .ToList();

        ErrorCatalogue.All.ShouldBe(defined, ignoreOrder: true);
        ErrorCatalogue.All.Select(error => error.Code).ShouldBeUnique();
    }

    [Fact]
    public void Codes_are_stable_dotted_names_with_error_statuses()
    {
        ErrorCatalogue.All.ShouldAllBe(error => CodeShape().IsMatch(error.Code) && error.Status >= 400 && error.Status <= 599
            && !string.IsNullOrWhiteSpace(error.Title));
    }

    [Theory]
    [InlineData(400, "request.rejected")]
    [InlineData(401, "request.unauthenticated")]
    [InlineData(403, "request.forbidden")]
    [InlineData(404, "request.not_found")]
    [InlineData(405, "request.rejected")]
    [InlineData(409, "request.conflict")]
    [InlineData(415, "request.rejected")]
    [InlineData(429, "request.rate_limited")]
    [InlineData(500, "server.error")]
    [InlineData(503, "server.error")]
    public void Each_status_has_a_general_code(int status, string code)
    {
        ErrorCatalogue.ForStatus(status).Code.ShouldBe(code);
    }

    [Fact]
    public void Only_catalogued_codes_are_found()
    {
        ErrorCatalogue.Find("permission.denied").ShouldBe(ErrorCatalogue.PermissionDenied);
        ErrorCatalogue.Find("permission.made_up").ShouldBeNull();
    }

    [GeneratedRegex("^[a-z]+(\\.[a-z]+(_[a-z]+)*)+$")]
    private static partial Regex CodeShape();
}
