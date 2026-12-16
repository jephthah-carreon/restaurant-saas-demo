using System.Text.Json;
using Demo.Platform.Audit;

namespace Demo.UnitTests.Audit;

public sealed class AuditChangesTests
{
    [Fact]
    public void An_ordinary_field_keeps_its_before_and_after()
    {
        var json = AuditChanges.ToJson([new FieldChange("Name", "Old", "New", IsPersonal: false)]);

        var field = JsonDocument.Parse(json).RootElement.EnumerateArray().Single();
        field.GetProperty("field").GetString().ShouldBe("Name");
        field.GetProperty("before").GetString().ShouldBe("Old");
        field.GetProperty("after").GetString().ShouldBe("New");
    }

    [Fact]
    public void Personal_data_is_recorded_as_changed_without_its_values()
    {
        var json = AuditChanges.ToJson([new FieldChange("Email", "old@example.test", "new@example.test", IsPersonal: true)]);

        json.ShouldNotContain("example.test");
        var field = JsonDocument.Parse(json).RootElement.EnumerateArray().Single();
        field.GetProperty("field").GetString().ShouldBe("Email");
        field.GetProperty("changed").GetBoolean().ShouldBeTrue();
        field.TryGetProperty("before", out _).ShouldBeFalse();
        field.TryGetProperty("after", out _).ShouldBeFalse();
    }

    [Fact]
    public void An_added_row_has_no_before_and_enums_are_words()
    {
        var json = AuditChanges.ToJson([new FieldChange("Type", null, DayOfWeek.Monday, IsPersonal: false)]);

        var field = JsonDocument.Parse(json).RootElement.EnumerateArray().Single();
        field.GetProperty("before").ValueKind.ShouldBe(JsonValueKind.Null);
        field.GetProperty("after").GetString().ShouldBe("monday");
    }

    [Fact]
    public void A_field_written_without_loading_the_row_says_its_before_is_unknown()
    {
        var json = AuditChanges.ToJson([new FieldChange("Name", "Same", "Same", IsPersonal: false, BeforeKnown: false)]);

        var field = JsonDocument.Parse(json).RootElement.EnumerateArray().Single();
        field.GetProperty("after").GetString().ShouldBe("Same");
        field.GetProperty("beforeUnknown").GetBoolean().ShouldBeTrue();
        field.TryGetProperty("before", out _).ShouldBeFalse();
    }
}
