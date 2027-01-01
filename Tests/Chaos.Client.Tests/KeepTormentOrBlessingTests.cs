using Chaos.Client.Controls.World.Popups.Options;
using Chaos.Client.Rendering;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using FluentAssertions;

namespace Chaos.Client.Tests;

public class KeepTormentOrBlessingTests
{
    [Test]
    public void Definition_IsInteractionDropdownOnUserOption34()
    {
        var def = SettingDefinitions.ByKey(SettingKey.KeepTormentOrBlessing);

        def.Label.Should().Be("Keep Torment or Blessing");
        def.Section.Should().Be(SettingSection.Interaction);
        def.Category.Should().Be(SettingCategory.ServerOption);
        def.Span.Should().Be(SettingSpan.Full);
        def.UserOption.Should().Be(UserOption.KeepTormentOrBlessing);
        ((byte)def.UserOption!.Value).Should().Be(34);
        def.Choices.Should().Equal("Either", "Torment", "Blessing");
        def.Help.Should().Equal("Stops the other buff from replacing the one you pick.");
    }

    [Test]
    public void Choices_MatchEnumOrder()
    {
        //the dropdown index IS the wire value: position 0 must read Either, 1 Torment, 2 Blessing.
        var def = SettingDefinitions.ByKey(SettingKey.KeepTormentOrBlessing);

        def.Choices.Should().HaveCount(3);

        for (var i = 0; i < def.Choices!.Count; i++)
            def.Choices[i].Should().Be(((KeepTormentOrBlessing)i).ToString());
    }

    [Test]
    public void FreshOptions_DefaultToEither()
    {
        var options = new UserOptions();

        options.ChoiceValue(SettingKey.KeepTormentOrBlessing).Should().Be(0);
        options.KeepTormentOrBlessing.Should().Be(KeepTormentOrBlessing.Either);
    }

    [Test]
    public void SelectChoice_RaisesUserChoiceSelectedWithByteIndex()
    {
        //server-controlled choices echo back like toggles do: the pick is sent as a byte and the cache
        //moves only when the server applies it.
        var options = new UserOptions();
        var selected = new List<(SettingKey Key, int Index)>();
        options.UserChoiceSelected += (key, index) => selected.Add((key, index));

        options.SelectChoice(SettingKey.KeepTormentOrBlessing, 2);

        selected.Should().ContainSingle().Which.Should().Be((SettingKey.KeepTormentOrBlessing, 2));
        ((byte)selected[0].Index).Should().Be(2);
        options.KeepTormentOrBlessing.Should().Be(KeepTormentOrBlessing.Either);
    }

    [Test]
    public void SyncPayloadApplies_ChoiceFromServer()
    {
        //the same seam HandleUserOptions uses: the trailing byte from the sync payload.
        var options = new UserOptions();
        var payload = new UserOptionsArgs
        {
            ShowBodyAnimations = true,
            ListenToHitSounds = true,
            PriorityAnimations = true,
            LockGear = false,
            WhisperSound = true,
            AllowExchange = true,
            HideEnemyHealthBars = false,
            AlwaysShowFriendlyNametags = false,
            DamageNumbersMyOutputOnly = false,
            KeepTormentOrBlessing = (byte)KeepTormentOrBlessing.Torment
        };

        options.ApplyChoice(SettingKey.KeepTormentOrBlessing, payload.KeepTormentOrBlessing);

        options.KeepTormentOrBlessing.Should().Be(KeepTormentOrBlessing.Torment);
    }

    [Test]
    public void ClearServerSettings_ResetsToEitherWhenAnotherCharacterLogsIn()
    {
        var options = new UserOptions();
        options.ApplyChoice(SettingKey.KeepTormentOrBlessing, 2);

        options.ClearServerSettings();

        options.KeepTormentOrBlessing.Should().Be(KeepTormentOrBlessing.Either);
    }

    [Test]
    public void ControlsCategory_StillFitsTheF4WindowWithTheNewRow()
    {
        var (width, height) = SettingsLayout.ResolveWindowSize(320, 240, SettingsLayout.MaxWindowHeight);
        var contentWidth = SettingsLayout.RightContentWidth(width);

        SettingsLayout.CategoryContentHeight(SettingPanelCategory.Controls, 0, contentWidth)
                      .Should()
                      .BeLessThanOrEqualTo(SettingsLayout.ViewerHeight(height));
        SettingsLayout.RequiredRowWidth(SettingDefinitions.ByKey(SettingKey.KeepTormentOrBlessing))
                      .Should()
                      .BeLessThanOrEqualTo(SettingsLayout.RequiredContentWidth());
    }

    [Test]
    public void HelpLayout_WrapsTheHelpLineAndGrowsHeight()
    {
        var help = SettingDefinitions.ByKey(SettingKey.KeepTormentOrBlessing).Help!;
        const int WIDTH = 200;

        (var lines, var height) = SettingsControl.HelpLayout(help, WIDTH);

        lines.Should().OnlyContain(line => TextRenderer.MeasureWidth(line) <= WIDTH);
        height.Should().Be((lines.Count * TextRenderer.CHAR_HEIGHT) + 6);
        height.Should().BeGreaterThan(0);
    }
}
