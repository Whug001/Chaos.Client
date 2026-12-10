using Chaos.Client.Rendering;
using FluentAssertions;

namespace Chaos.Client.Tests;

/// <summary>Frosted Edges: frost creeps in from the edges and corners, never into the middle of the screen.</summary>
public class FrostEdgeTests
{
    //formatter:off
    [Test]
    [Arguments(1f)]
    [Arguments(0.9f)]
    //formatter:on
    public void The_middle_of_the_screen_stays_clear(float depth)
    {
        for (var u = 0.22f; u <= 0.78f; u += 0.01f)
            for (var v = 0.22f; v <= 0.78f; v += 0.01f)
                FrostEdgeRenderer.MaskAlpha(u, v, depth).Should().Be(0f, $"({u:F2}, {v:F2}) is in the middle");
    }

    [Test]
    public void Frost_is_thickest_in_the_corners()
    {
        var corner = FrostEdgeRenderer.MaskAlpha(0f, 0f, 1f);
        var edge = FrostEdgeRenderer.MaskAlpha(0.5f, 0f, 1f);

        corner.Should().BeApproximately(0.45f, 1e-4f);
        edge.Should().BeGreaterThan(0f).And.BeLessThan(corner);

        foreach (var (u, v) in new[] { (1f, 0f), (0f, 1f), (1f, 1f) })
            FrostEdgeRenderer.MaskAlpha(u, v, 1f).Should().BeApproximately(corner, 1e-4f);
    }

    [Test]
    public void Frost_never_passes_its_corner_strength()
    {
        for (var u = 0f; u <= 1f; u += 0.02f)
            for (var v = 0f; v <= 1f; v += 0.02f)
                FrostEdgeRenderer.MaskAlpha(u, v, 1f).Should().BeInRange(0f, 0.45f + 1e-4f);
    }

    [Test]
    public void The_frost_breathes_by_ten_percent_over_twenty_seconds()
    {
        for (var t = 0f; t < 60f; t += 0.1f)
            FrostEdgeRenderer.Depth(t).Should().BeInRange(0.9f - 1e-5f, 1f + 1e-5f);

        FrostEdgeRenderer.Depth(0f).Should().BeApproximately(FrostEdgeRenderer.Depth(20f), 1e-4f);
        FrostEdgeRenderer.Depth(0f).Should().BeApproximately(1f, 1e-5f);
        FrostEdgeRenderer.Depth(10f).Should().BeApproximately(0.9f, 1e-5f);
    }
}
