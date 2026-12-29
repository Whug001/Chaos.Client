using Chaos.Client.Rendering.Definitions;
using Chaos.Client.Screens;
using FluentAssertions;

namespace Chaos.Client.Tests;

/// <summary>
///     The J group highlight lights up group members in yellow, including a member who carries a status tint
///     (a curse). The hit flash and the hover highlight still outrank it, and the status tint comes straight
///     back when the group highlight ends.
/// </summary>
public class EntityTintResolutionTests
{
    [Test]
    public void Group_highlight_wins_over_the_status_tint()
    {
        WorldScreen.DecideEntityTint(
                   hitTintActive: false,
                   hoverHighlighted: false,
                   groupHighlighted: true,
                   hasStatusTint: true)
                   .Should()
                   .Be(EntityTintType.Group);
    }

    [Test]
    public void Status_tint_returns_when_the_group_highlight_ends()
    {
        WorldScreen.DecideEntityTint(
                   hitTintActive: false,
                   hoverHighlighted: false,
                   groupHighlighted: false,
                   hasStatusTint: true)
                   .Should()
                   .Be(EntityTintType.Status);
    }

    [Test]
    public void Hit_tint_wins_over_group_and_status()
    {
        WorldScreen.DecideEntityTint(
                   hitTintActive: true,
                   hoverHighlighted: true,
                   groupHighlighted: true,
                   hasStatusTint: true)
                   .Should()
                   .Be(EntityTintType.HitTint);
    }

    [Test]
    public void Hover_highlight_wins_over_group_and_status()
    {
        WorldScreen.DecideEntityTint(
                   hitTintActive: false,
                   hoverHighlighted: true,
                   groupHighlighted: true,
                   hasStatusTint: true)
                   .Should()
                   .Be(EntityTintType.Highlight);
    }

    [Test]
    public void Group_highlight_applies_without_a_status_tint()
    {
        WorldScreen.DecideEntityTint(
                   hitTintActive: false,
                   hoverHighlighted: false,
                   groupHighlighted: true,
                   hasStatusTint: false)
                   .Should()
                   .Be(EntityTintType.Group);
    }

    [Test]
    public void No_tint_without_any_source()
    {
        WorldScreen.DecideEntityTint(
                   hitTintActive: false,
                   hoverHighlighted: false,
                   groupHighlighted: false,
                   hasStatusTint: false)
                   .Should()
                   .Be(EntityTintType.None);
    }
}
