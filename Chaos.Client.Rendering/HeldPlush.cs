namespace Chaos.Client.Rendering;

/// <summary>
///     The crane Plush an aisling holds, drawn as a shrunken copy of <paramref name="Look" /> where the Toy Doll would be.
///     A reference record, so <see cref="AislingAppearance" /> keeps its value equality and the composite cache redraws
///     when the look changes.
/// </summary>
public sealed record HeldPlush(AislingAppearance Look);
