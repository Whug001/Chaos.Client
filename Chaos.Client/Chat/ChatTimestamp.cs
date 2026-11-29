#region
using System.Globalization;
#endregion

namespace Chaos.Client.Chat;

/// <summary>
///     The short local-time prefix ("[14:05] ") the chat panel draws in front of a line when F4's "Chat timestamps" is on.
///     Display only: it is never part of a message's stored text, so filters, translation and hover text never see it.
/// </summary>
public static class ChatTimestamp
{
    /// <summary>24-hour "[HH:mm] ", trailing space included, in the invariant culture so it never picks up a locale's digits.</summary>
    public static string Format(DateTime time) => $"[{time.ToString("HH:mm", CultureInfo.InvariantCulture)}] ";

    /// <summary>The prefix for a line received at <paramref name="time" />, or null while the setting is off (or the time is unknown).</summary>
    public static string? PrefixFor(DateTime time, bool enabled) => enabled && (time != default) ? Format(time) : null;
}
