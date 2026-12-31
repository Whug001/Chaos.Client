#region
using System.Text;
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.Custom;
using Chaos.Client.Rendering;
using Chaos.Client.Rendering.Definitions;
using Chaos.Client.ViewModel.Battleworld;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.Controls.World.Popups.Battleworld;

/// <summary>
///     One room setting row, with the control its <see cref="BattleworldSettingKind" /> calls for: a toggle button
///     for Boolean, steppers for Choice (plus a text box when the allowed list was cut), a text box with Apply for
///     Integer/Decimal/Duration/Text. Read-only for everyone but the host.
/// </summary>
public sealed class BattleworldSettingRow
{
    private static readonly Encoding PacketEncoding = Encoding.GetEncoding(949);

    private readonly UILabel Label;
    private readonly CustomButton BoolButton;
    private readonly CustomButton PrevButton;
    private readonly UILabel ValueLabel;
    private readonly CustomButton NextButton;
    private readonly CustomTextBox Box;
    private readonly CustomButton ApplyButton;

    private readonly Action<string, string> SendSettingText;

    private BattleworldSetting? Setting;
    private bool BoxEditable;

    //the box text when it last lost focus; clicking Apply blurs the box before the click lands,
    //and a refresh in between must not lose what was typed
    private string? BlurDraftText;
    private string? BlurDraftKey;

    public BattleworldSettingRow(UIPanel group, int left, int top, Action<string, string> sendSettingText)
    {
        SendSettingText = sendSettingText;
        Label = new UILabel
        {
            X = left,
            Y = top + 5,
            Width = 170,
            Height = TextRenderer.CHAR_HEIGHT,
            ForegroundColor = LegendColors.White,
            IsHitTestVisible = false
        };
        group.AddChild(Label);

        BoolButton = new CustomButton("On", 92) { X = left + 176, Y = top };
        BoolButton.Clicked += () =>
        {
            if (Setting is { } setting)
                sendSettingText(setting.Key, BattleworldLobbyState.FlipBoolean(setting.CurrentValue));
        };
        group.AddChild(BoolButton);

        PrevButton = new CustomButton("<", 28) { X = left + 176, Y = top };
        PrevButton.Clicked += () => Step(sendSettingText, -1);
        group.AddChild(PrevButton);

        ValueLabel = new UILabel
        {
            X = left + 210,
            Y = top + 5,
            Width = 196,
            Height = TextRenderer.CHAR_HEIGHT,
            HorizontalAlignment = HorizontalAlignment.Center,
            ForegroundColor = LegendColors.White,
            IsHitTestVisible = false
        };
        group.AddChild(ValueLabel);

        NextButton = new CustomButton(">", 28) { X = left + 412, Y = top };
        NextButton.Clicked += () => Step(sendSettingText, 1);
        group.AddChild(NextButton);

        Box = new CustomTextBox
        {
            X = left + 176,
            Y = top,
            Width = 200,
            Height = CustomButton.HEIGHT,
            IsSelectable = true,
            IsTabStop = true,
            MaxLength = 64,
            MaxByteCount = BattleworldProtocol.MAX_VALUE_BYTES,
            ByteEncoding = PacketEncoding
        };
        Box.LostFocus += _ =>
        {
            BlurDraftText = Box.Text;
            BlurDraftKey = Setting?.Key;
        };
        group.AddChild(Box);

        ApplyButton = new CustomButton("Apply", 84) { X = left + 382, Y = top };
        ApplyButton.Clicked += () => TryApplyBox();
        group.AddChild(ApplyButton);
    }

    public bool IsVisible => Label.Visible;

    public bool BoxIsFocused => Box.IsFocused;

    public BattleworldSetting? BoundSetting => Setting;

    public string BoxText => Box.Text;

    /// <summary>Sends the box text as the bound setting's new value. False when the row shows no editable box.</summary>
    public bool TryApplyBox()
    {
        if (!Box.Visible || !BoxEditable || (Setting is not { } setting))
            return false;

        //from here the server's value counts, or a refused text would come back on every refresh. Sending refreshes
        //the window at once, so the box is let go and its text forgotten first.
        var text = Box.Text;

        Box.IsFocused = false;

        //the dispatcher may still point at a box that was blurred before, and would keep the mouse for it
        if (InputDispatcher.Instance is { } dispatcher && (dispatcher.ExplicitFocus == Box))
            dispatcher.ClearExplicitFocus();

        ForgetBlurDraft();
        SendSettingText(setting.Key, text);
        return true;
    }

    private void Step(Action<string, string> sendSettingText, int direction)
    {
        if ((Setting is { } setting) && (BattleworldLobbyState.NextAllowedValue(setting, direction) is { } value))
            sendSettingText(setting.Key, value);
    }

    /// <summary>Which choice controls show: a truncated allowed list is typed, a complete one is stepped through.</summary>
    internal static (bool Steppers, bool ValueLabel, bool Box) ChoiceControls(bool hasAllowedValues, uint omitted)
        => omitted > 0 ? (false, false, true) : (hasAllowedValues, true, false);

    /// <summary>
    ///     Shows a setting with its kind's control. A null setting hides the row. A focused box keeps its
    ///     half-typed text: what shows is worked out first and each control is assigned once, so a box that
    ///     stays visible is never hidden and shown again (which would drop its focus).
    /// </summary>
    public void Bind(BattleworldSetting? setting, bool canEdit, bool pending)
    {
        Setting = setting;
        BoxEditable = canEdit && !pending;

        if ((setting is not null) && (BlurDraftKey != setting.Key))
            ForgetBlurDraft();

        var showBool = false;
        var showSteppers = false;
        var showValue = false;
        var showBox = false;

        if (setting is not null)
        {
            switch (setting.Kind)
            {
                case BattleworldSettingKind.Boolean:
                    showBool = true;
                    break;
                case BattleworldSettingKind.Choice:
                {
                    var (steppers, valueLabel, box) = ChoiceControls(setting.AllowedValues.Items.Count > 0, setting.AllowedValues.Omitted);
                    showSteppers = steppers;
                    showValue = valueLabel;
                    showBox = box;
                    break;
                }
                default:
                    showBox = true;
                    break;
            }
        }

        Label.Visible = setting is not null;
        BoolButton.Visible = showBool;
        PrevButton.Visible = showSteppers;
        ValueLabel.Visible = showValue;
        NextButton.Visible = showSteppers;
        Box.Visible = showBox;
        ApplyButton.Visible = showBox;

        BoolButton.Enabled = BoxEditable;
        PrevButton.Enabled = BoxEditable;
        NextButton.Enabled = BoxEditable;
        ApplyButton.Enabled = BoxEditable;

        if (setting is null)
            return;

        var range = (setting.Minimum, setting.Maximum) switch
        {
            (null, null) => string.Empty,
            ({ } min, null) => $" ({min}+)",
            (null, { } max) => $" (up to {max})",
            ({ } min, { } max) => $" ({min}-{max})"
        };
        Label.Text = setting.Label + range;

        switch (setting.Kind)
        {
            case BattleworldSettingKind.Boolean:
                BoolButton.Caption = BattleworldLobbyState.BooleanCaption(setting.CurrentValue);
                break;
            case BattleworldSettingKind.Choice:
                ValueLabel.Text = setting.CurrentValue;
                break;
        }
    }

    /// <summary>
    ///     Sets the box from the viewer's draft (or the current value) unless the box is focused. Text typed
    ///     just before the box lost focus (clicking Apply blurs it first) is kept as the draft, so this
    ///     refresh cannot overwrite it with the older value.
    /// </summary>
    public void ShowDraft(BattleworldLobbyState state, BattleworldSetting setting)
    {
        if (Box.IsFocused)
            return;

        if ((BlurDraftText is not null) && (BlurDraftKey == setting.Key))
            state.SetSettingDraft(setting, BlurDraftText);

        ForgetBlurDraft();

        Box.Text = state.SettingDraft(setting);
    }

    public void ClearBox()
    {
        Box.Text = string.Empty;
        ForgetBlurDraft();
    }

    private void ForgetBlurDraft()
    {
        BlurDraftText = null;
        BlurDraftKey = null;
    }
}
