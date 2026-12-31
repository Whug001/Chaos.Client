#region
using System.Text;
using Chaos.Client.ViewModel.Battleworld;
using Chaos.DarkAges.Definitions;
using FluentAssertions;
#endregion

namespace Chaos.Client.Tests.Battleworld;

public class BattleworldPacketTextTests
{
    static BattleworldPacketTextTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    [Test]
    public void Text_the_game_encoding_round_trips_fits()
    {
        BattleworldPacketText.Fits(null).Should().BeTrue();
        BattleworldPacketText.Fits(string.Empty).Should().BeTrue();
        BattleworldPacketText.Fits("Battle Royale").Should().BeTrue();
        BattleworldPacketText.Fits("한글 이름").Should().BeTrue("code page 949 carries Korean");
        BattleworldPacketText.Fits(new string('a', BattleworldProtocol.MAX_VALUE_BYTES)).Should().BeTrue();
    }

    [Test]
    public void Text_the_game_encoding_cannot_carry_does_not_fit()
    {
        BattleworldPacketText.Fits("☃").Should().BeFalse("a snowman is not in code page 949 and would arrive as a different character");
        BattleworldPacketText.Fits("winner 🎉").Should().BeFalse();
        BattleworldPacketText.Fits(new string('a', BattleworldProtocol.MAX_VALUE_BYTES + 1)).Should().BeFalse("too long for one packet value");
    }
}
