using Chaos.Client.Rendering;
using FluentAssertions;

namespace Chaos.Client.Tests;

/// <summary>Twinkle Lights pulse softly between 25% and 75%; Tinsel specks catch the light now and then.</summary>
public class ChristmasParticleTests
{
    [Test]
    public void Twinkle_lights_pulse_between_a_quarter_and_three_quarters()
    {
        var style = ParticleStyle.TwinkleLights;
        var random = new Random(7);

        for (var n = 0; n < 50; n++)
        {
            var alpha = style.AlphaMin + ((float)random.NextDouble() * (style.AlphaMax - style.AlphaMin));
            var freq = style.TwinkleFreqMin + ((float)random.NextDouble() * (style.TwinkleFreqMax - style.TwinkleFreqMin));
            var phase = (float)random.NextDouble() * MathF.Tau;

            for (var t = 0f; t < 30f; t += 0.05f)
                (alpha * ParticleRenderer.TwinkleAt(style, freq, phase, t)).Should().BeInRange(0.25f - 1e-4f, 0.75f + 1e-4f);
        }
    }

    [Test]
    public void Twinkle_lights_take_two_and_a_half_to_five_seconds_a_cycle()
    {
        ParticleStyle.TwinkleLights.TwinkleFreqMin.Should().BeApproximately(0.2f, 1e-6f);
        ParticleStyle.TwinkleLights.TwinkleFreqMax.Should().BeApproximately(0.4f, 1e-6f);
    }

    [Test]
    public void A_glint_is_brightest_at_its_start_and_gone_by_its_end()
    {
        ParticleRenderer.GlintLevel(0f, 0.15f).Should().Be(1f);
        ParticleRenderer.GlintLevel(0.075f, 0.15f).Should().BeInRange(0.01f, 0.99f);
        ParticleRenderer.GlintLevel(0.15f, 0.15f).Should().Be(0f);
        ParticleRenderer.GlintLevel(1f, 0.15f).Should().Be(0f);
    }

    [Test]
    public void Tinsel_glints_every_five_to_twelve_seconds()
    {
        var tinsel = ParticleStyle.TinselGlitter;

        ParticleRenderer.GlintGap(tinsel, 0f).Should().BeApproximately(5f, 1e-6f);
        ParticleRenderer.GlintGap(tinsel, 1f).Should().BeApproximately(12f, 1e-6f);
        tinsel.GlintSeconds.Should().BeApproximately(0.15f, 1e-6f);
        tinsel.GlintRay.Should().Be(5);
    }

    [Test]
    public void Styles_without_glints_never_glint()
        => ParticleRenderer.GlintGap(ParticleStyle.Fireflies, 0.5f).Should().Be(float.PositiveInfinity);
}
