using Chaos.Client.Controls.World.Hud.Panel.Slots;
using Chaos.Client.Controls.World.Hud.Panel;
using FluentAssertions;

namespace Chaos.Client.Tests;

public sealed class PanelBaseHitTestTests
{
    [Test]
    public void AHiddenSlotIsNotEligibleForHoverOrClickHitTesting()
    {
        var slot = new PanelSlot { Visible = false };

        PanelBase.IsSlotVisibleForHitTest(slot).Should().BeFalse();

        slot.Visible = true;

        PanelBase.IsSlotVisibleForHitTest(slot).Should().BeTrue();
    }
}
