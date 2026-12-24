namespace Demo.Platform.Email;

/// <summary>How a customer's emails are sent.</summary>
public sealed class OrderEmailOptions
{
    /// <summary>Whether they never leave the app, whatever the address: so in a demo (D7.4 (6)), and until a host says otherwise.</summary>
    public bool StayInApp { get; set; } = true;
}
