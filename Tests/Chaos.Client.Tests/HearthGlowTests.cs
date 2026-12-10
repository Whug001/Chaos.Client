using Chaos.Client.Rendering;
using FluentAssertions;

namespace Chaos.Client.Tests;

/// <summary>
///     Hearth Glow: firelight that flickers gently and slowly (nothing at 1 Hz or faster), from the bottom and sides of
///     the screen with the top left clear.
/// </summary>
public class HearthGlowTests
{
    private static IEnumerable<float> Samples(float seconds)
    {
        for (var t = 0f; t < seconds; t += 1f / 60f)
            yield return MistRenderer.Flicker(t);
    }

    [Test]
    public void Flicker_stays_within_its_range()
        => Samples(120f).Should().OnlyContain(level => (level >= 0.82f) && (level <= 1.08f));

    [Test]
    public void Flicker_peaks_are_at_least_a_second_apart()
    {
        var levels = Samples(120f).ToArray();
        var peaks = new List<int>();

        for (var i = 1; i < levels.Length - 1; i++)
            if ((levels[i] > levels[i - 1]) && (levels[i] >= levels[i + 1]))
                peaks.Add(i);

        peaks.Zip(peaks.Skip(1), (a, b) => (b - a) / 60f).Should().OnlyContain(gap => gap >= 1f);
    }

    [Test]
    public void Default_edge_weights_leave_the_vignette_as_it_was()
    {
        var style = new MistStyle { VignetteInner = 0.55f };

        foreach (var (u, v) in new[] { (0f, -1f), (1f, 0f), (0f, 1f), (0.8f, 0.8f), (0.3f, -0.2f) })
            MistRenderer.VignetteAlphaAt(style, u, v).Should().BeApproximately(MistRenderer.VignetteAlphaAt(new MistStyle { VignetteInner = 0.55f, VignetteTop = 1f, VignetteBottom = 1f, VignetteSides = 1f }, u, v), 1e-6f);

        MistRenderer.VignetteAlphaAt(style, 0f, 1f).Should().BeApproximately(1f, 1e-6f);
        MistRenderer.VignetteAlphaAt(style, 0f, 0f).Should().Be(0f);
    }

    [Test]
    public void The_hearth_glows_from_the_bottom_and_sides_and_leaves_the_top_clear()
    {
        var hearth = MistStyle.Hearth;

        MistRenderer.VignetteAlphaAt(hearth, 0f, -1f).Should().Be(0f);
        MistRenderer.VignetteAlphaAt(hearth, 0f, 1f).Should().BeGreaterThan(MistRenderer.VignetteAlphaAt(hearth, 1f, 0f));
        MistRenderer.VignetteAlphaAt(hearth, 1f, 0f).Should().BeGreaterThan(0f);
        hearth.Pulse.Should().Be(MistPulse.Flicker);
    }

    [Test]
    public void Embers_rise_and_are_gone_above_the_lower_third()
    {
        var embers = ParticleStyle.HearthEmbers;

        embers.VelocityMax.Y.Should().BeLessThan(0f);
        ParticleRenderer.HeightFade(0.5f, embers.HeightFadeTop).Should().Be(0f);
        ParticleRenderer.HeightFade(0.66f, embers.HeightFadeTop).Should().Be(0f);
        ParticleRenderer.HeightFade(1f, embers.HeightFadeTop).Should().BeApproximately(1f, 1e-6f);
        ParticleRenderer.HeightFade(0.85f, embers.HeightFadeTop).Should().BeInRange(0.01f, 0.99f);
    }

    [Test]
    public void Styles_without_a_height_fade_draw_everywhere()
        => ParticleRenderer.HeightFade(0.1f, 0f).Should().Be(1f);
}
