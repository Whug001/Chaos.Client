#if DEBUG
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.Custom;
using Chaos.Client.Controls.World.Popups.Battleworld;
using Microsoft.Xna.Framework;

namespace Chaos.Client.Systems.TestHook;

public enum UiNodeKind { Other, Panel, Label, TextBox, Button, Image }

public sealed record UiNode(
    string Name,
    string Type,
    Rectangle ScreenBounds,
    bool Visible,
    UiNodeKind Kind,
    string? Text,
    bool MultiLine,
    IReadOnlyList<UiNode> Children)
{
    /// <summary>True when a click on the middle of this control would land on something else.</summary>
    public bool ClickBlocked { get; init; }

    public static UiNode From(UIElement element) => From(element, element as UIPanel);

    private static bool IsClickBlocked(UIElement element, UIPanel? root)
    {
        if ((root is null) || element is not (UIButton or CustomButton or UITextBox or BattleworldRow) || !element.Visible || !element.Enabled || !element.IsHitTestVisible)
            return false;

        var center = element.ScreenBounds.Center;

        for (var hit = InputDispatcher.HitTest(root, center.X, center.Y); hit is not null; hit = hit.Parent)
            if (hit == element)
                return false;

        return true;
    }

    private static UiNode From(UIElement element, UIPanel? root)
    {
        var type = element.GetType().Name;
        var name = string.IsNullOrEmpty(element.Name) ? type : element.Name;

        var (kind, text, multiLine) = element switch
        {
            UITextBox box => (UiNodeKind.TextBox, box.Text, box.IsMultiLine),
            UILabel label => (UiNodeKind.Label, label.Text, false),
            UIButton => (UiNodeKind.Button, (string?)null, false),
            UIImage => (UiNodeKind.Image, (string?)null, false),
            UIPanel => (UiNodeKind.Panel, (string?)null, false),
            _ => (UiNodeKind.Other, (string?)null, false)
        };

        var children = element is UIPanel panel
            ? panel.Children.Select(child => From(child, root)).ToList()
            : [];

        return new UiNode(name, type, element.ScreenBounds, element.Visible, kind, text, multiLine, children)
        {
            ClickBlocked = IsClickBlocked(element, root)
        };
    }
}
#endif
