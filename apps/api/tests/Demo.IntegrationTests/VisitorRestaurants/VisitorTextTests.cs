using Demo.Api.Text;

namespace Demo.IntegrationTests.VisitorRestaurants;

/// <summary>
/// A new text field in a request can't slip past the rules of a visitor's restaurant (D21.1 (2)): it has a
/// <c>[VisitorText]</c>, or stands here under the reason why it needs none.
/// </summary>
public sealed class VisitorTextTests
{
    private static readonly Dictionary<string, string[]> _exempt = new()
    {
        ["Checked by its own endpoint"] =
        [
            "CreateVisitorRestaurantRequest.Name", "UpdateTenantRequest.Name",
            "StartSupportSessionRequest.Reason", "AllowSupportChangesRequest.Reason",
        ],
        ["Refused to a demo admin or in a demo restaurant"] =
        [
            "AddPasskeyRequest.Name", "AddStoreRequest.Name", "AddStoreRequest.Slug", "CreateTenantRequest.Name", "CreateTenantRequest.Slug",
            "InviteRequest.DisplayName", "InviteRequest.Email", "OwnerInviteRequest.DisplayName", "OwnerInviteRequest.Email",
        ],
        ["At checkout, where only the sample customer's details are taken"] =
        [
            "ContactRequest.Email", "ContactRequest.Name", "ContactRequest.Phone",
            "AddressRequest.City", "AddressRequest.Line1", "AddressRequest.Line2", "AddressRequest.PostalCode", "AddressRequest.Region",
            "PlaceOrderRequest.Instructions",
        ],
        ["A choice from a list, or a time"] =
        [
            "AddStoreRequest.TimeZone", "ApplyTaxPresetRequest.Preset", "CreateTenantRequest.Currency", "CreateTenantRequest.TimeZone",
            "MenuItemRequest.PresetImageKey", "PresetItemRequest.PresetKey", "SetTaxRateRequest.Code", "StorePeriodRequest.ClosesAt",
            "StartComparisonRequest.Report", "StorePeriodRequest.OpensAt", "UpdateStoreRequest.TimeZone", "UpdateTenantPlanRequest.Plan", "UpdateTenantRequest.Currency",
            "UpdateTenantRequest.TimeZone",
        ],
        ["Looked up or compared, never shown"] =
        [
            "AcceptInviteRequest.Password", "AcceptInviteRequest.Token", "CartRequest.PromoCode", "ConfirmAuthenticatorRequest.Code",
            "ConfirmPasswordResetRequest.NewPassword", "ConfirmPasswordResetRequest.Token", "CustomerSearchRequest.Cursor", "CustomerSearchRequest.Search",
            "FindOrderPaymentRequest.Token",
            "FindTableRequest.Token", "InviteTokenRequest.Token", "PasswordResetRequest.Email", "PlaceOrderRequest.Replaces",
            "PlaceOrderRequest.Table", "QuoteRequest.Replaces", "SecondFactorRequest.Code", "SecondFactorRequest.RecoveryCode",
            "SignInRequest.Email", "SignInRequest.Password", "SupportSignInRequest.Code", "TestPaymentRequest.ClientSecret",
            "TrackOrderRequest.Token", "UpdateStorePaymentSettingsRequest.Currency",
        ],
        ["Held to a strict pattern"] = ["UpdateDeviceRequest.ReaderId"],
    };

    [Fact]
    public void Every_text_field_of_a_request_keeps_to_the_rules_or_says_why_not()
    {
        var unmarked = typeof(VisitorTextAttribute).Assembly.GetExportedTypes()
            .Where(type => type.Name.EndsWith("Request", StringComparison.Ordinal))
            .SelectMany(type => type.GetProperties())
            .Where(property => property.PropertyType == typeof(string) && !Attribute.IsDefined(property, typeof(VisitorTextAttribute)))
            .Select(property => $"{property.DeclaringType!.Name}.{property.Name}")
            .Distinct();

        unmarked.ShouldBe(_exempt.Values.SelectMany(fields => fields), ignoreOrder: true);
    }
}
