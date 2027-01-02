#region
using Chaos.Client.Collections;
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.Generic;
using Chaos.Client.Controls.Scrolling;
using Chaos.Client.Data;
using Chaos.Client.Data.Models;
using Chaos.Client.Extensions;
using Chaos.Client.ViewModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using static Chaos.Client.Extensions.AbilityMetadataExtensions;
#endregion

namespace Chaos.Client.Controls.World.Popups.Profile;

/// <summary>
///     Detail popup for a skill/spell entry (_nui_ske prefab). Shows icon, name, level, stat requirements, prerequisites,
///     and description. Dismisses on any click or Escape.
/// </summary>
public sealed class AbilityMetadataDetailsControl : PrefabPanel
{
    /// <summary>
    ///     How the first line of an ability's requirements begins. The server writes them after the description.
    /// </summary>
    private const string REQUIREMENTS_START = "{=vGold Required:";

    private static readonly Color UnmetColor = LegendColors.Scarlet;
    private readonly UILabel? ConLabel;
    private readonly RichUILabel DescLabel;
    private readonly UILabel? DexLabel;
    private readonly UIImage? IconImage;
    private readonly UILabel? IntLabel;
    private readonly UILabel? LevelLabel;
    private readonly UILabel? NameLabel;
    private readonly UILabel? StrLabel;
    private readonly UILabel? Sub1Label;
    private readonly UILabel? Sub2Label;
    private readonly UILabel? WisLabel;

    public AbilityMetadataDetailsControl()
        : base("_nui_ske")
    {
        Visible = false;
        IsModal = true;
        UsesControlStack = true;

        IconImage = CreateImage("ICON");
        LevelLabel = CreateLabel("LEV");
        LevelLabel?.ForegroundColor = LegendColors.White;
        StrLabel = CreateLabel("STR");
        StrLabel?.ForegroundColor = LegendColors.White;
        StrLabel?.PaddingLeft = 0;
        StrLabel?.PaddingRight = 0;
        
        IntLabel = CreateLabel("INT");
        IntLabel?.ForegroundColor = LegendColors.White;
        IntLabel?.PaddingLeft = 0;
        IntLabel?.PaddingRight = 0;
        
        WisLabel = CreateLabel("WIS");
        WisLabel?.ForegroundColor = LegendColors.White;
        WisLabel?.PaddingLeft = 0;
        WisLabel?.PaddingRight = 0;
        
        ConLabel = CreateLabel("CON");
        ConLabel?.ForegroundColor = LegendColors.White;
        ConLabel?.PaddingLeft = 0;
        ConLabel?.PaddingRight = 0;
        
        DexLabel = CreateLabel("DEX");
        DexLabel?.ForegroundColor = LegendColors.White;
        DexLabel?.PaddingLeft = 0;
        DexLabel?.PaddingRight = 0;
        
        NameLabel = CreateLabel("NAME");
        NameLabel?.ForegroundColor = LegendColors.White;
        Sub1Label = CreateLabel("SUB1");
        Sub1Label?.ForegroundColor = LegendColors.White;
        Sub2Label = CreateLabel("SUB2");
        Sub2Label?.ForegroundColor = LegendColors.White;

        //the description scrolls so entries can carry more text than the prefab rect holds; the viewer owns the
        //right-hand bar (dormant while the text fits) and the wheel, and re-sizes the label to the leftover width.
        var descRect = GetRect("DESC");

        DescLabel = new RichUILabel
        {
            Width = descRect.Width,
            Height = descRect.Height,
            ForegroundColor = LegendColors.White,
            VerticalAlignment = VerticalAlignment.Top,

            //what an ability costs and where it is learned follows its description. An item or a place there can have a
            //glossary term in its name ("Veltain Guardian's Talon") without meaning it
            KeywordsEndAt = REQUIREMENTS_START,

            //one colour for every glossary term, so the rule reads as "you can hover this" rather than as part of the
            //word it sits under -- the tags are each written in their own colour, and would each mark it differently
            UnderlineColor = LegendColors.White
        };

        AddChild(
            new ScrollViewerControl(DescLabel)
            {
                X = descRect.X,
                Y = descRect.Y,
                Width = descRect.Width,
                Height = descRect.Height
            });
    }

    private static string FormatPreReq(string? name, byte level)
    {
        if (name is null)
            return string.Empty;

        //0 means any level: the name alone
        return level == 0 ? name : $"{name} {level}";
    }

    private static Color RequirementColor(int required, int? current) => current >= required ? LegendColors.White : UnmetColor;

    private static Color RequirementColor(bool met) => met ? LegendColors.White : UnmetColor;

    /// <summary>
    ///     Populates and shows the detail view for the given ability entry.
    /// </summary>
    public void ShowEntry(AbilityMetadataEntry entry, Rectangle viewport)
    {
        this.CenterIn(viewport);

        var attrs = WorldState.Attributes.Current;

        NameLabel?.Text = entry.Name;

        if (LevelLabel is not null)
        {
            //an advanced-class ability carries both the master flag and an ability level. The ability level is the one
            //that tells the player where they actually get it, so it wins the label -- but the colour still has to
            //account for the master flag, or a non-master would see the requirement in met white.
            if (entry.AbilityLevel > 0)
            {
                //abbreviated, unlike the entry rows. The prefab boxes LEV between x57 and x117 and puts the STR
                //field at x124, so there is no room to widen it -- "ability 10" already overflowed 60px and came
                //back ellipsised. "AB 999" fits with room to spare.
                LevelLabel.Text = $"AB {entry.AbilityLevel}";

                LevelLabel.ForegroundColor = RequirementColor(
                    (attrs?.Ability >= entry.AbilityLevel) && (!entry.RequiresMaster || WorldState.IsMaster));
            } else if (entry.RequiresMaster)
            {
                LevelLabel.Text = "master";
                LevelLabel.ForegroundColor = WorldState.IsMaster ? LegendColors.White : UnmetColor;
            } else
            {
                LevelLabel.Text = $"level {entry.Level}";
                LevelLabel.ForegroundColor = RequirementColor(entry.Level, attrs?.Level);
            }
        }

        if (StrLabel is not null)
        {
            StrLabel.Text = entry.Str.ToString();
            StrLabel.ForegroundColor = RequirementColor(entry.Str, attrs?.Str);
        }

        if (IntLabel is not null)
        {
            IntLabel.Text = entry.Int.ToString();
            IntLabel.ForegroundColor = RequirementColor(entry.Int, attrs?.Int);
        }

        if (WisLabel is not null)
        {
            WisLabel.Text = entry.Wis.ToString();
            WisLabel.ForegroundColor = RequirementColor(entry.Wis, attrs?.Wis);
        }

        if (ConLabel is not null)
        {
            ConLabel.Text = entry.Con.ToString();
            ConLabel.ForegroundColor = RequirementColor(entry.Con, attrs?.Con);
        }

        if (DexLabel is not null)
        {
            DexLabel.Text = entry.Dex.ToString();
            DexLabel.ForegroundColor = RequirementColor(entry.Dex, attrs?.Dex);
        }

        if (Sub1Label is not null)
        {
            Sub1Label.Text = FormatPreReq(entry.PreReq1Name, entry.PreReq1Level);
            Sub1Label.ForegroundColor = RequirementColor(HasPreRequisite(entry.PreReq1Name, entry.PreReq1Level));
        }

        if (Sub2Label is not null)
        {
            Sub2Label.Text = FormatPreReq(entry.PreReq2Name, entry.PreReq2Level);
            Sub2Label.ForegroundColor = RequirementColor(HasPreRequisite(entry.PreReq2Name, entry.PreReq2Level));
        }

        DescLabel.Text = entry.Description;

        //not at construction: the metafiles are not on disk yet when the popup is built. The repository caches it.
        DescLabel.Keywords = DataContext.MetaFiles.GetGlossaryMetadata()
                                        ?.Keywords ?? [];
        DescLabel.ScrollOffset = 0;

        IconImage?.Texture = entry.ResolveIconState()
                                  .ResolveIcon(entry);

        Show();
    }

    /// <summary>
    ///     The text a keyword tooltip may search while this popup is open, or null while it is closed. Only the
    ///     description -- the ability's own name and its requirements are not game terms.
    /// </summary>
    public RichUILabel? HoverableText => Visible ? DescLabel : null;

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (e.Keycode is Keycode.Escape or Keycode.Enter)
        {
            Hide();
            e.Handled = true;
        }
    }

    public override void OnClick(ClickEvent e)
    {
        //the bar's arrow/page clicks bubble up here — scrolling must not dismiss the popup
        if (e.Target is ScrollBarControl)
            return;

        Hide();
        e.Handled = true;
    }
}