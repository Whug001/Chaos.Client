#region
using System.Text;
using Chaos.DarkAges.Definitions;
#endregion

namespace Chaos.Client.ViewModel.Battleworld;

/// <summary>
///     Whether a piece of text fits one Battleworld packet value: the packet writer refuses text the game's
///     encoding (code page 949) cannot carry, so the window answers here instead of failing in the writer.
/// </summary>
public static class BattleworldPacketText
{
    public static readonly Encoding PacketEncoding = Encoding.GetEncoding(949);

    public static bool Fits(string? text)
    {
        if (text is null)
            return true;

        var bytes = PacketEncoding.GetBytes(text);

        return (bytes.Length <= BattleworldProtocol.MAX_VALUE_BYTES) && (PacketEncoding.GetString(bytes) == text);
    }
}
