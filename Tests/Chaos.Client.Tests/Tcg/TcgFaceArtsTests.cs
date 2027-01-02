using Chaos.Client.Controls.World.Popups.Tcg;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Tests;

public sealed class TcgFaceArtsTests
{
    private static readonly Func<string, int> AllFiles = Files(("tcgart007.spf", 6), ("tcgframe.spf", 7), ("tcgframex.spf", 7), ("tcgframef.spf", 7));

    private static TcgCatalogCardView Card(ushort painting, TcgRarity rarity = TcgRarity.Rare, TcgElement element = TcgElement.Water)
        => new(
            "imp",
            "Imp",
            element,
            rarity,
            TcgCardType.Creature,
            1,
            0,
            0,
            0,
            0,
            0,
            0,
            1,
            1,
            TcgKeyword.None,
            string.Empty,
            TcgArtKind.Creature,
            206,
            TcgTargetKind.None,
            painting);

    private static Func<string, int> Files(params (string Name, int Frames)[] files)
        => name => files.FirstOrDefault(file => file.Name == name).Frames;

    [Test]
    public void No_painting_draws_the_sprite()
    {
        foreach (var style in Enum.GetValues<TcgCardStyle>())
            TcgFaceArts.Resolve(Card(0), style, AllFiles).Should().Be(TcgFaceArt.Sprite);
    }

    [Test]
    public void A_missing_painting_file_draws_the_sprite()
        => TcgFaceArts.Resolve(Card(8), TcgCardStyle.Full, AllFiles).Should().Be(TcgFaceArt.Sprite);

    [Test]
    public void Each_style_draws_its_painting()
    {
        TcgFaceArts.Resolve(Card(7), TcgCardStyle.Normal, AllFiles).Should().Be(TcgFaceArt.Normal);
        TcgFaceArts.Resolve(Card(7), TcgCardStyle.Extended, AllFiles).Should().Be(TcgFaceArt.Extended);
        TcgFaceArts.Resolve(Card(7), TcgCardStyle.Full, AllFiles).Should().Be(TcgFaceArt.Full);
    }

    [Test]
    public void Full_art_needs_a_rare_or_better_card()
    {
        TcgFaceArts.Resolve(Card(7, TcgRarity.Uncommon), TcgCardStyle.Full, AllFiles).Should().Be(TcgFaceArt.Extended);
        TcgFaceArts.Resolve(Card(7, TcgRarity.Mythic), TcgCardStyle.Full, AllFiles).Should().Be(TcgFaceArt.Full);
    }

    [Test]
    public void Old_frame_files_drop_to_the_normal_painting()
    {
        var old = Files(("tcgart007.spf", 6), ("tcgframe.spf", 6));

        TcgFaceArts.Resolve(Card(7), TcgCardStyle.Extended, old).Should().Be(TcgFaceArt.Normal);
        TcgFaceArts.Resolve(Card(7), TcgCardStyle.Full, old).Should().Be(TcgFaceArt.Normal);
    }

    [Test]
    public void Painting_files_have_three_digits()
    {
        TcgFaceArts.PaintingFile(7).Should().Be("tcgart007.spf");
        TcgFaceArts.PaintingFile(121).Should().Be("tcgart121.spf");
    }

    [Test]
    public void A_mythic_uses_frame_6_when_the_file_has_it()
    {
        TcgFaceArts.FrameIndex(Card(7, TcgRarity.Mythic, TcgElement.Fire), 7).Should().Be(6);
        TcgFaceArts.FrameIndex(Card(7, TcgRarity.Mythic, TcgElement.Fire), 6).Should().Be(0);
        TcgFaceArts.FrameIndex(Card(7, TcgRarity.Rare, TcgElement.Earth), 7).Should().Be(3);
    }

    [Test]
    public void Light_and_dark_use_frames_7_and_8_when_the_file_has_them()
    {
        TcgFaceArts.ElementFrame(TcgElement.Light).Should().Be(7);
        TcgFaceArts.ElementFrame(TcgElement.Dark).Should().Be(8);
        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Light), 9).Should().Be(TcgFaceArts.LIGHT_FRAME);
        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Dark), 9).Should().Be(TcgFaceArts.DARK_FRAME);
    }

    [Test]
    public void Light_and_dark_fall_back_to_the_neutral_frame_on_old_files()
    {
        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Light), 7).Should().Be(TcgFaceArts.NEUTRAL_FRAME);
        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Dark), 7).Should().Be(TcgFaceArts.NEUTRAL_FRAME);
    }

    [Test]
    public void An_eight_frame_file_has_the_light_frame_but_not_the_dark_one()
    {
        //frame 7 is the last frame of an 8-frame file; frame 8 is already past the end
        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Light), 8).Should().Be(TcgFaceArts.LIGHT_FRAME);
        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Dark), 8).Should().Be(TcgFaceArts.NEUTRAL_FRAME);
        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Neutral), 8).Should().Be(TcgFaceArts.NEUTRAL_FRAME);
    }

    [Test]
    public void Each_frame_file_falls_back_by_its_own_length()
    {
        //the normal, extended and full frame files need not have been updated together
        var files = Files(
            ("tcgart007.spf", 6),
            (TcgFaceArts.FRAME_FILE, 9),
            (TcgFaceArts.FRAME_X_FILE, 8),
            (TcgFaceArts.FRAME_F_FILE, 7));

        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Light), files(TcgFaceArts.FRAME_FILE)).Should().Be(TcgFaceArts.LIGHT_FRAME);
        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Light), files(TcgFaceArts.FRAME_X_FILE)).Should().Be(TcgFaceArts.LIGHT_FRAME);
        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Light), files(TcgFaceArts.FRAME_F_FILE)).Should().Be(TcgFaceArts.NEUTRAL_FRAME);

        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Dark), files(TcgFaceArts.FRAME_FILE)).Should().Be(TcgFaceArts.DARK_FRAME);
        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Dark), files(TcgFaceArts.FRAME_X_FILE)).Should().Be(TcgFaceArts.NEUTRAL_FRAME);
        TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Dark), files(TcgFaceArts.FRAME_F_FILE)).Should().Be(TcgFaceArts.NEUTRAL_FRAME);
    }

    [Test]
    public void A_light_or_dark_mythic_uses_the_mythic_frame()
    {
        TcgFaceArts.FrameIndex(Card(7, TcgRarity.Mythic, TcgElement.Light), 9).Should().Be(TcgFaceArts.MYTHIC_FRAME);
        TcgFaceArts.FrameIndex(Card(7, TcgRarity.Mythic, TcgElement.Dark), 9).Should().Be(TcgFaceArts.MYTHIC_FRAME);
        TcgFaceArts.FrameIndex(Card(7, TcgRarity.Mythic, TcgElement.Light), 7).Should().Be(TcgFaceArts.MYTHIC_FRAME);
    }

    [Test]
    public void The_old_five_elements_keep_their_frames_in_old_and_new_files()
    {
        foreach (var count in new[] { 7, 9 })
        {
            TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Fire), count).Should().Be(0);
            TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Water), count).Should().Be(1);
            TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Wind), count).Should().Be(2);
            TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Earth), count).Should().Be(3);
            TcgFaceArts.FrameIndex(Card(7, element: TcgElement.Neutral), count).Should().Be(TcgFaceArts.NEUTRAL_FRAME);
        }
    }

    [Test]
    public void Light_and_dark_have_their_own_colours()
    {
        TcgCardFace.ElementColor(TcgElement.Light).Should().Be(new Color(214, 184, 96));
        TcgCardFace.ElementColor(TcgElement.Dark).Should().Be(new Color(112, 52, 112));
        TcgCardFace.ElementColor(TcgElement.Light).Should().NotBe(TcgCardFace.ElementColor(TcgElement.Wind));
        TcgCardFace.ElementColor(TcgElement.Dark).Should().NotBe(TcgCardFace.ElementColor(TcgElement.Wind));
    }
}
