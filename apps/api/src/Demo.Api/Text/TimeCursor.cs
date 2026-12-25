using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Demo.Api.Text;

/// <summary>Where a page ended in a list by time, newest first, with the id for rows of the same moment.</summary>
internal static class TimeCursor
{
    public static string Encode(DateTime atUtc, Guid id) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{atUtc.Ticks}:{id:N}")));

    /// <summary>Null when it isn't one of ours.</summary>
    public static (DateTime AtUtc, Guid Id)? Decode(string cursor)
    {
        try
        {
            var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(cursor)).Split(':');
            return parts.Length == 2
                && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                && ticks <= DateTime.MaxValue.Ticks
                && Guid.TryParseExact(parts[1], "N", out var id)
                    ? (new DateTime(ticks, DateTimeKind.Utc), id)
                    : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
