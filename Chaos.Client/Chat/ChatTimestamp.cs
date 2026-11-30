#region
using System.Globalization;
#endregion

namespace Chaos.Client.Chat;

/// <summary>
///     The local arrival time the chat panel shows in a line's hover tooltip ("2:05 PM", or "2:05 PM - original" over a
///     translated line). Display only: it is never part of a message's stored text, so filters and translation never
///     see it.
/// </summary>
public static class ChatTimestamp
{
    /// <summary>12-hour "h:mm AM/PM", in the invariant culture so it never picks up a locale's digits or AM/PM words.</summary>
    public static string Format(DateTime time) => time.ToString("h:mm tt", CultureInfo.InvariantCulture);

    /// <summary>
    ///     The hover tooltip for a line received at <paramref name="time" />: the time, followed by the line's own hover
    ///     text (a translated line's original) when it has one. Just the hover text when the time is unknown.
    /// </summary>
    public static string? HoverFor(DateTime time, string? hoverText)
    {
        if (time == default)
            return hoverText;

        return string.IsNullOrEmpty(hoverText) ? Format(time) : $"{Format(time)} - {hoverText}";
    }
}
