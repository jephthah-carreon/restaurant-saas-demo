using Demo.Jobs;
using Demo.Platform.Email;

namespace Demo.UnitTests.Email;

public sealed class EmailSendersTests
{
    [Theory]
    [InlineData("owner@bean.test", false, false)]
    [InlineData("owner@bean.test", true, true)]
    [InlineData("alex@example.test", false, true)]
    [InlineData("ALEX@EXAMPLE.TEST", false, true)]
    [InlineData("alex@example.test.evil", false, false)]
    public void Demo_mail_and_seeded_addresses_stay_in_the_app(string to, bool demo, bool staysInApp) =>
        EmailSenders.StaysInApp(new EmailMessage(to, "Subject", "Body", Demo: demo)).ShouldBe(staysInApp);

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(4, 240)]
    [InlineData(7, 1920)]
    [InlineData(8, 3600)]
    [InlineData(20, 3600)]
    public void The_wait_doubles_from_thirty_seconds_up_to_an_hour(int attempts, int seconds) =>
        EmailDeliveryJob.WaitAfter(attempts).ShouldBe(TimeSpan.FromSeconds(seconds));
}
