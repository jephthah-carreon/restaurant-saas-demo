using Demo.Integrations.Text;
using Demo.Platform.Text;

namespace Demo.UnitTests.Text;

/// <summary>What text visitors of the shared demo may show each other (D21.1).</summary>
public sealed class LocalTextFilterTests
{
    private readonly LocalTextFilter _filter = new();

    [Theory]
    [InlineData("Ticket 1042: the menu page is empty")]
    [InlineData("Guest waited 45 min. Comped dessert")]
    [InlineData("Order 118 on 2026-12-23")]
    [InlineData("Shiitake, meatballs & cocktail sauce")]
    [InlineData("Virgin mojito and crack pepper steak")]
    [InlineData("Scunthorpe store, e.g. table 5")]
    [InlineData("Meet @ 5, temp < 60 or > 80")]
    [InlineData("Table 455 waited as 5 orders were late")]
    [InlineData("SUMMER10")]
    [InlineData("Crème brûlée")]
    public void Everyday_restaurant_text_passes_unchanged(string text) => _filter.Check(text).ShouldBe(new TextCheck(text, null));

    [Theory]
    [InlineData("see https://spam.example", TextProblem.Link)]
    [InlineData("see www.spam", TextProblem.Link)]
    [InlineData("go to SPAM.com now", TextProblem.Link)]
    [InlineData("spam.example/menu", TextProblem.Link)]
    [InlineData("write to me@spam.example", TextProblem.ContactDetails)]
    [InlineData("follow @spammer", TextProblem.ContactDetails)]
    [InlineData("call +1 (312) 555-0142", TextProblem.ContactDetails)]
    [InlineData("call 0491 570 006", TextProblem.ContactDetails)]
    [InlineData("<b>hello</b>", TextProblem.Markup)]
    [InlineData("<!-- hello", TextProblem.Markup)]
    [InlineData("[hello](there)", TextProblem.Markup)]
    [InlineData("**hello**", TextProblem.Markup)]
    [InlineData("`hello`", TextProblem.Markup)]
    [InlineData("this is bullshit", TextProblem.BadLanguage)]
    [InlineData("this is bull$h1t", TextProblem.BadLanguage)]
    [InlineData("b u l l s h i t", TextProblem.BadLanguage)]
    [InlineData("BULLSHIT20", TextProblem.BadLanguage)]
    [InlineData("fuckthis", TextProblem.BadLanguage)]
    public void Links_contact_details_markup_and_bad_language_are_named(string text, TextProblem problem) =>
        _filter.Check(text).Problem.ShouldBe(problem);

    [Theory]
    [InlineData("  Late  \r\n order ", "Late order")]
    [InlineData("La\u200Bte\u202E order", "Late order")]
    [InlineData("\uFF2C\uFF41\uFF54\uFF45", "Late")]
    public void The_text_to_store_has_one_form_and_nothing_invisible(string text, string stored) =>
        _filter.Check(text).ShouldBe(new TextCheck(stored, null));

    [Theory]
    [InlineData("bull\u200Bshit", TextProblem.BadLanguage)]
    [InlineData("\uFF57\uFF57\uFF57.spam", TextProblem.Link)]
    public void Hiding_a_problem_in_unusual_characters_does_not_help(string text, TextProblem problem) =>
        _filter.Check(text).Problem.ShouldBe(problem);

    [Fact]
    public void Text_of_only_invisible_characters_comes_out_empty() => _filter.Check(" \u200B\u2060 ").ShouldBe(new TextCheck("", null));
}
