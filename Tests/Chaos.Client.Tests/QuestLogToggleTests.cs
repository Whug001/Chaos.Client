using Chaos.Client.Screens;
using FluentAssertions;

namespace Chaos.Client.Tests;

public class QuestLogToggleTests
{
    [Test]
    public async Task First_press_toggles_the_quest_log()
    {
        WorldScreen.DecideQuestLogToggle(false, false, false)
                   .Should()
                   .Be(WorldScreen.QuestLogToggle.Toggle);

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_key_repeat_only_claims_the_key()
    {
        //holding Shift+Q must not toggle over and over; the repeat is claimed so bare Q cannot open Options
        WorldScreen.DecideQuestLogToggle(true, false, false)
                   .Should()
                   .Be(WorldScreen.QuestLogToggle.Claim);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Typing_in_chat_only_claims_the_key()
    {
        //Shift+Q types a Q while the chat box is focused, so it never toggles from there
        WorldScreen.DecideQuestLogToggle(false, true, false)
                   .Should()
                   .Be(WorldScreen.QuestLogToggle.Claim);

        await Task.CompletedTask;
    }

    [Test]
    public async Task A_popup_open_only_claims_the_key()
    {
        //over a popup the key is claimed and does nothing, so bare Q cannot open Options instead
        WorldScreen.DecideQuestLogToggle(false, false, true)
                   .Should()
                   .Be(WorldScreen.QuestLogToggle.Claim);

        await Task.CompletedTask;
    }

    [Test]
    public async Task Every_blocker_together_still_only_claims_the_key()
    {
        WorldScreen.DecideQuestLogToggle(true, true, true)
                   .Should()
                   .Be(WorldScreen.QuestLogToggle.Claim);

        await Task.CompletedTask;
    }
}
