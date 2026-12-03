using Chaos.Client.Controls.Components;
using FluentAssertions;

namespace Chaos.Client.Tests;

[NotInParallel]
public sealed class ChatInputFocusTests
{
    [Test]
    public void FocusChatRestoresDispatcherFocusWhenTheChatBoxAlreadyLooksFocused()
    {
        var dispatcher = new InputDispatcher();
        var chat = new UITextBox { IsFocused = true };
        var other = new UITextBox();
        dispatcher.SetExplicitFocus(other);

        dispatcher.FocusChatInput(chat);

        dispatcher.ExplicitFocus.Should().BeSameAs(chat);
        chat.IsFocused.Should().BeTrue();
    }
}
