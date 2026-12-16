#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.Generic;
using Chaos.Client.Rendering.Models;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Controls.World.Popups.Dialog;

/// <summary>
///     NPC dialog/menu session container using the lnpcd prefab. This is the Layer 1 container that is always visible when
///     any dialog or menu is open. It provides the bottom bar (nd_talk.spf), NPC portrait (nd_npcbg.spf), NPC name, dialog
///     text, and navigation buttons (Next/Prev/Close/Top). Content sub-panels (Layer 2) float on top for specific
///     interaction types.
/// </summary>
public sealed class NpcSessionControl : PrefabPanel
{
    //scroll arrow buttons for dialog text overflow (nd_arw.spf)
    private const float ARROW_ANIM_INTERVAL = 0.5f;

    //container controls from lnpcd prefab
    private readonly UIButton? CloseButton;
    private readonly UILabel DialogTextLabel;
    private readonly MenuShopPanel MenuShop;
    private readonly UIButton? NextButton;

    private readonly UILabel? NpcNameLabel;
    private readonly UIImage? NpcTileImage;
    private readonly Rectangle PortraitRect;

    //the dialog text and navigation buttons in the bottom bar, as one bounding rect in local coords: a sprite portrait
    //reaching into it would cover the text and the buttons, so it is scaled down to the portrait tile instead
    private readonly Rectangle DialogTextButtonRect;
    private readonly UIButton? PreviousButton;

    //sub-panels (layer 2 content) — exposed for focus tracking by inputdispatcher
    public DialogTextEntryPanel DialogTextEntry { get; }
    public MenuListPanel MenuList { get; }
    public MenuTextEntryPanel MenuTextEntry { get; }
    public DialogOptionPanel DialogOption { get; }
    public DialogProtectedTextEntryPanel DialogProtectedTextEntry { get; }
    private readonly UIButton? ScrollDownButton;
    private readonly Texture2D?[] ScrollDownFrames = new Texture2D?[2];
    private readonly UIButton? ScrollUpButton;
    private readonly Texture2D?[] ScrollUpFrames = new Texture2D?[2];
    private readonly UIButton? TopButton;
    private bool ArrowAnimFrame;
    private float ArrowAnimTimer;
    private bool OwnsPortraitTexture;
    private SpriteFrame? PortraitSpriteFrame;

    //portrait texture (owned illustration or cached sprite frame)
    private Texture2D? PortraitTexture;
    private int ScrollLine;

    //the dialog is covered by a popup that answers for it, e.g. the learn-ability popup: nothing is drawn or clickable,
    //but the dialog stays open underneath. The panels hidden for it, so SetHiddenBehindPopup(false) shows exactly those
    //again.
    private bool BodyHidden;
    private readonly List<UIPanel> PanelsHiddenForBody = [];

    //how long the dialog stays hidden after a popup answered for it, waiting for the server's next dialog. The reply
    //normally lands well inside this; if it never does, the dialog shows again rather than staying open out of sight.
    private const float POPUP_ANSWER_TIMEOUT_SECONDS = 2f;
    private float? PopupAnswerTimer;
    public DialogType? CurrentDialogType { get; private set; }
    public MenuType? CurrentMenuType { get; private set; }
    public ushort DialogId { get; private set; }
    public bool IsDialogOpcode { get; private set; }

    //menu args echoed back for menuwithargs
    public string? MenuArgs { get; private set; }

    //portrait metadata for rendering by worldscreen
    public string? NpcName { get; private set; }
    public DisplayColor PortraitColor { get; private set; }
    public ushort PortraitSpriteId { get; private set; }
    public ushort PursuitId { get; private set; }

    /// <summary>
    ///     Server-sent index into the NPC's variant list. Picks which SPF filename to load when the current NPC
    ///     name has multiple variants defined in <c>npci.tbl</c> or the server's <c>NPCIllust</c> metafile. 0 is the
    ///     near-universal default and means "first filename".
    /// </summary>
    public byte IllustrationIndex { get; private set; }

    //session state
    public EntityType SourceEntityType { get; private set; }
    public uint? SourceId { get; private set; }

    //speak dialog: prompt prefix and epilog suffix for the say broadcast
    public string? SpeakEpilog { get; private set; }
    public string? SpeakPrompt { get; private set; }

    public NpcSessionControl()
        : base("lnpcd", false)
    {
        Name = "NpcSession";
        Visible = false;
        UsesControlStack = true;
        X = 0;
        Y = 0;

        //darkness gradient (behind everything else in the dialog)
        AddChild(new DialogAlphaGradient());

        //background images (drawn after gradient so they render on top of it)
        CreateImage("MessageDialog"); //nd_talk.spf — bottom dialog bar
        NpcTileImage = CreateImage("NPCTile"); //nd_npcbg.spf — portrait background

        //container buttons (added after images so they draw on top)
        CloseButton = CreateButton("CloseBtn");
        NextButton = CreateButton("NextBtn");
        PreviousButton = CreateButton("PrevBtn");
        TopButton = CreateButton("TopBtn");

        //scroll arrow buttons for dialog text overflow (nd_arw.spf: 0-1 = up, 2-3 = down)
        var uiCache = UiRenderer.Instance!;
        ScrollUpFrames[0] = uiCache.GetSpfTexture("nd_arw.spf");
        ScrollUpFrames[1] = uiCache.GetSpfTexture("nd_arw.spf", 1);
        ScrollDownFrames[0] = uiCache.GetSpfTexture("nd_arw.spf", 2);
        ScrollDownFrames[1] = uiCache.GetSpfTexture("nd_arw.spf", 3);
        var upArrowTexture = ScrollUpFrames[0]!;
        var downArrowTexture = ScrollDownFrames[0]!;

        if (CloseButton is not null)
        {
            ScrollDownButton = new UIButton
            {
                Name = "ScrollDown",
                NormalTexture = downArrowTexture,
                X = CloseButton.X + CloseButton.Width - downArrowTexture.Width - 3,
                Y = CloseButton.Y - downArrowTexture.Height - 1,
                Width = downArrowTexture.Width,
                Height = downArrowTexture.Height,
                Visible = false
            };

            ScrollUpButton = new UIButton
            {
                Name = "ScrollUp",
                NormalTexture = upArrowTexture,
                X = ScrollDownButton.X - 3,
                Y = ScrollDownButton.Y - upArrowTexture.Height - 27,
                Width = upArrowTexture.Width,
                Height = upArrowTexture.Height,
                Visible = false
            };

            AddChild(ScrollDownButton);
            AddChild(ScrollUpButton);

            ScrollDownButton.Clicked += () => ScrollText(1);
            ScrollUpButton.Clicked += () => ScrollText(-1);
        }

        //layout rects
        NpcNameLabel = CreateLabel("Name");
        NpcNameLabel?.Y -= 2;
        
        PortraitRect = GetRect("NPCTile");

        //dialog text label — word-wrapped, shifted up 10px from prefab rect
        var textRect = GetRect("Text");

        DialogTextLabel = new UILabel
        {
            X = textRect.X,
            Y = textRect.Y - 3,
            Width = textRect.Width,
            Height = 4 * TextRenderer.CHAR_HEIGHT + 2,
            WordWrap = true,
            VerticalAlignment = VerticalAlignment.Top,
            ForegroundColor = TextColors.Default
        };

        AddChild(DialogTextLabel);

        DialogTextButtonRect = new Rectangle(DialogTextLabel.X, DialogTextLabel.Y, DialogTextLabel.Width, DialogTextLabel.Height);

        foreach (var button in new UIElement?[] { CloseButton, NextButton, PreviousButton, TopButton })
            if (button is not null)
                DialogTextButtonRect = Union(DialogTextButtonRect, new Rectangle(button.X, button.Y, button.Width, button.Height));

        //wire container button events
        if (CloseButton is not null)
            CloseButton.Clicked += () =>
            {
                HideAll();
                OnClose?.Invoke();
            };

        if (NextButton is not null)
            NextButton.Clicked += () => OnNext?.Invoke();

        if (PreviousButton is not null)
            PreviousButton.Clicked += () => OnPrevious?.Invoke();

        if (TopButton is not null)
            TopButton.Clicked += () =>
            {
                HideAll();
                OnTop?.Invoke();
            };

        //create sub-panels as children
        DialogOption = new DialogOptionPanel();
        DialogTextEntry = new DialogTextEntryPanel();
        MenuTextEntry = new MenuTextEntryPanel();
        MenuShop = new MenuShopPanel();
        MenuList = new MenuListPanel();
        DialogProtectedTextEntry = new DialogProtectedTextEntryPanel();

        AddChild(DialogOption);
        AddChild(DialogTextEntry);
        AddChild(MenuTextEntry);
        AddChild(MenuShop);
        AddChild(MenuList);
        AddChild(DialogProtectedTextEntry);

        //wire sub-panel events — forward to container events
        DialogOption.OnOptionSelected += index => OnOptionSelected?.Invoke(index);

        DialogOption.OnClose += () =>
        {
            HideAll();
            OnClose?.Invoke();
        };

        DialogTextEntry.OnTextSubmit += text => OnTextSubmit?.Invoke(text);

        DialogTextEntry.OnClose += () =>
        {
            HideAll();
            OnClose?.Invoke();
        };

        MenuTextEntry.OnTextSubmit += text => OnTextSubmit?.Invoke(text);

        MenuTextEntry.OnClose += () =>
        {
            HideAll();
            OnClose?.Invoke();
        };

        MenuShop.OnItemSelected += index => OnMerchantItemSelected?.Invoke(index);
        MenuShop.OnItemHoverEnter += name => OnItemHoverEnter?.Invoke(name);
        MenuShop.OnItemHoverExit += () => OnItemHoverExit?.Invoke();

        MenuShop.OnClose += () =>
        {
            HideAll();
            OnClose?.Invoke();
        };

        MenuList.OnItemSelected += index => OnListItemSelected?.Invoke(index);

        MenuList.OnClose += () =>
        {
            HideAll();
            OnClose?.Invoke();
        };

        DialogProtectedTextEntry.OnProtectedSubmit += (id, pw) => OnProtectedSubmit?.Invoke(id, pw);

        DialogProtectedTextEntry.OnClose += () =>
        {
            HideAll();
            OnClose?.Invoke();
        };
    }

    public override void Dispose()
    {
        DisposePortrait();
        base.Dispose();
    }

    private void DisposePortrait()
    {
        if (OwnsPortraitTexture)
            PortraitTexture?.Dispose();

        PortraitTexture = null;
        OwnsPortraitTexture = false;
    }

    public override void Draw(SpriteBatch spriteBatch)
    {
        //covered by a popup answering for it: open, but out of sight
        if (!Visible || BodyHidden)
            return;

        UpdateClipRect();

        if ((ClipRect.Width <= 0) || (ClipRect.Height <= 0))
            return;

        //1. background
        if (Background is not null)
            DrawTexture(
                spriteBatch,
                Background,
                new Vector2(ScreenX, ScreenY),
                Color.White);

        //2. base-layer children (alpha pane, bottom bar, portrait bg, buttons, labels)
        foreach (var child in Children)
            if (child.Visible && !IsSubPanel(child))
            {
                child.Draw(spriteBatch);
                DebugOverlay.DrawElement(spriteBatch, child);
            }

        //3. portrait — on top of base layer, behind sub-panels
        DrawPortrait(spriteBatch);

        //4. sub-panels — always in front of portrait
        foreach (var child in Children)
            if (child.Visible && IsSubPanel(child))
            {
                child.Draw(spriteBatch);
                DebugOverlay.DrawElement(spriteBatch, child);
            }
    }

    private void DrawPortrait(SpriteBatch spriteBatch)
    {
        if (PortraitTexture is null)
            return;

        if (OwnsPortraitTexture)
        {
            //npcillustration: left-aligned, bottom edge sits on top of the bottom bar (y=372)
            var illustY = 372 - PortraitTexture.Height;
            DrawTexture(spriteBatch, PortraitTexture, new Vector2(0, illustY), Color.White);
        } else if (PortraitRect != Rectangle.Empty)
        {
            //creature/item sprite: center the sprite's visual anchor in the npctile rect
            var sx = ScreenX;
            var sy = ScreenY;
            var rectCenterX = sx + PortraitRect.X + PortraitRect.Width / 2;
            var rectCenterY = sy + PortraitRect.Y + PortraitRect.Height / 2;

            int drawX;
            int drawY;

            if (PortraitSpriteFrame is { } frame)
            {
                drawX = rectCenterX - (PortraitTexture.Width + frame.Left) / 2;
                drawY = rectCenterY - (PortraitTexture.Height + frame.Top) / 2;
            } else
            {
                drawX = (int)(rectCenterX - PortraitTexture.Width / 2f);
                drawY = (int)(rectCenterY - PortraitTexture.Height / 2f);
            }

            var naturalRect = new Rectangle(drawX, drawY, PortraitTexture.Width, PortraitTexture.Height);
            var portraitRect = new Rectangle(sx + PortraitRect.X, sy + PortraitRect.Y, PortraitRect.Width, PortraitRect.Height);
            var forbiddenRect = new Rectangle(sx + DialogTextButtonRect.X, sy + DialogTextButtonRect.Y, DialogTextButtonRect.Width, DialogTextButtonRect.Height);
            var destRect = PortraitDestination(portraitRect, forbiddenRect, naturalRect);

            //destRect is naturalRect unless the sprite reached into the dialog text/buttons, in which case it is scaled
            //to fit the portrait tile — drawn fitted (same point-sampled batch) instead of at native size
            if (destRect == naturalRect)
                DrawTexture(spriteBatch, PortraitTexture, new Vector2(drawX, drawY), Color.White);
            else
                DrawTextureFitted(spriteBatch, PortraitTexture, destRect, Color.White);
        }
    }

    /// <summary>
    ///     Returns the name of the list menu entry at the given index.
    /// </summary>
    public string? GetListEntryName(int index) => MenuList.GetEntryName(index);

    /// <summary>
    ///     Returns the slot byte for the list menu entry at the given index.
    /// </summary>
    public byte? GetListEntrySlot(int index) => MenuList.GetEntrySlot(index);

    /// <summary>
    ///     Returns the previous args string for menu text entry (TextEntryWithArgs).
    /// </summary>
    public string? GetMenuTextPreviousArgs() => MenuTextEntry.PreviousArgs;

    /// <summary>
    ///     Returns the name of the merchant entry at the given index.
    /// </summary>
    public string? GetMerchantEntryName(int index) => MenuShop.GetEntryName(index);

    /// <summary>
    ///     Returns the slot byte for the merchant entry at the given index.
    /// </summary>
    public byte? GetMerchantEntrySlot(int index) => MenuShop.GetEntrySlot(index);

    /// <summary>
    ///     Returns the pursuit ID for the option at the given index in the OptionMenu sub-panel.
    /// </summary>
    public ushort GetOptionPursuitId(int index) => DialogOption.GetOptionPursuitId(index);

    /// <summary>
    ///     Hides the container and all sub-panels.
    /// </summary>
    public void HideAll()
    {
        KeyboardReplyPending = false;
        DisposePortrait();
        HideAllSubPanels();
        Hide();
    }

    private void HideAllSubPanels()
    {
        KeyboardReplyPending = false;
        //a new dialog, menu or close resets the body: nothing stays hidden for a popup that no longer applies
        BodyHidden = false;
        IsHitTestVisible = true;
        PanelsHiddenForBody.Clear();
        PopupAnswerTimer = null;
        DialogTextLabel.Visible = true;

        DialogOption.Hide();
        DialogTextEntry.Hide();
        MenuTextEntry.Hide();
        MenuShop.Hide();
        MenuList.Hide();
        DialogProtectedTextEntry.Hide();
        ScrollLine = 0;
        DialogTextLabel.ScrollOffset = 0;
        DialogTextLabel.Text = string.Empty;
        UpdateScrollButtons();
    }

    private void HideNavigationButtons()
    {
        if (NextButton is not null)
        {
            NextButton.Visible = false;
            NextButton.Enabled = false;
        }

        if (PreviousButton is not null)
        {
            PreviousButton.Visible = false;
            PreviousButton.Enabled = false;
        }

        if (CloseButton is not null)
        {
            CloseButton.Visible = false;
            CloseButton.Enabled = false;
        }

        if (TopButton is not null)
        {
            TopButton.Visible = false;
            TopButton.Enabled = false;
        }
    }

    private bool IsSubPanel(UIElement child)
        => (child == DialogOption)
           || (child == DialogTextEntry)
           || (child == MenuTextEntry)
           || (child == MenuShop)
           || (child == MenuList)
           || (child == DialogProtectedTextEntry);

    //events — worldscreen.wiring subscribes to these
    public event CloseHandler? OnClose;
    public event ItemHoverEnterHandler? OnItemHoverEnter;
    public event ItemHoverExitHandler? OnItemHoverExit;
    public event ItemSelectedHandler? OnListItemSelected;
    public event ItemSelectedHandler? OnMerchantItemSelected;
    public event NextHandler? OnNext;
    public event OptionSelectedHandler? OnOptionSelected;
    public event PreviousHandler? OnPrevious;
    public event ProtectedSubmitHandler? OnProtectedSubmit;
    public event TextSubmitHandler? OnTextSubmit;
    public event TopHandler? OnTop;

    private void ScrollText(int direction)
    {
        var totalLines = DialogTextLabel.ContentHeight / TextRenderer.CHAR_HEIGHT;
        var innerH = DialogTextLabel.Height - DialogTextLabel.PaddingTop + DialogTextLabel.PaddingBottom;
        var visibleLines = innerH / TextRenderer.CHAR_HEIGHT;
        var maxScroll = Math.Max(0, totalLines - visibleLines);

        ScrollLine = Math.Clamp(ScrollLine + direction, 0, maxScroll);
        DialogTextLabel.ScrollOffset = ScrollLine * TextRenderer.CHAR_HEIGHT;

        UpdateScrollButtons();
    }

    public override void OnMouseScroll(MouseScrollEvent e)
    {
        //wheel scrolls overflowing dialog text, same as the up/down arrow buttons.
        //ScrollText clamps, so this no-ops (and stays unhandled, falling through to the world)
        //when the text fits. positive Delta = wheel up = scroll toward the top.
        var before = ScrollLine;
        ScrollText(-e.Delta);

        if (ScrollLine != before)
            e.Handled = true;
    }

    private void SetDialogText(string? text)
    {
        ScrollLine = 0;
        DialogTextLabel.ScrollOffset = 0;
        DialogTextLabel.Text = text ?? string.Empty;
        UpdateScrollButtons();
    }

    private void SetNavigationButtons(bool hasNext, bool hasPrevious)
    {
        if (NextButton is not null)
        {
            NextButton.Visible = true;
            NextButton.Enabled = hasNext;
        }

        if (PreviousButton is not null)
        {
            PreviousButton.Visible = true;
            PreviousButton.Enabled = hasPrevious;
        }

        if (CloseButton is not null)
        {
            CloseButton.Visible = true;
            CloseButton.Enabled = true;
        }

        if (TopButton is not null)
        {
            TopButton.Visible = false;
            TopButton.Enabled = false;
        }
    }

    /// <summary>
    ///     Answers the current dialog or menu with the option at 0-based <paramref name="index" />, exactly as clicking that
    ///     option would. Used by popups that stand in for the option list.
    /// </summary>
    public void SelectOption(int index) => OnOptionSelected?.Invoke(index);

    /// <summary>
    ///     Answers with the option at 0-based <paramref name="index" /> on behalf of a popup that was covering the dialog,
    ///     keeping the dialog hidden so its options do not flash up before the server's reply replaces them. The reply (any
    ///     new dialog, menu or close) shows the dialog again; if none arrives within a couple of seconds it shows again
    ///     on its own.
    /// </summary>
    public void AnswerFromPopup(int index)
    {
        if (BodyHidden)
            PopupAnswerTimer = POPUP_ANSWER_TIMEOUT_SECONDS;

        SelectOption(index);
    }

    /// <summary>
    ///     Hides (or shows again) the whole dialog -- frame, portrait, name, text, buttons and option panels -- while a popup
    ///     answers for it. The dialog stays open (still <see cref="UIElement.Visible" />, so the popup can tell when it
    ///     closes) but draws nothing and takes no clicks. Showing again restores only the panels this hid. Any new dialog,
    ///     menu or close resets it.
    /// </summary>
    public void SetHiddenBehindPopup(bool hidden)
    {
        if (hidden == BodyHidden)
            return;

        BodyHidden = hidden;
        PopupAnswerTimer = null;
        IsHitTestVisible = !hidden;
        DialogTextLabel.Visible = !hidden;

        if (hidden)
        {
            PanelsHiddenForBody.Clear();

            //only the picker panels: the text-entry panels own a focused textbox that hiding would drop
            foreach (UIPanel panel in (ReadOnlySpan<UIPanel>)[DialogOption, MenuList, MenuShop])
                if (panel.Visible)
                {
                    panel.Visible = false;
                    PanelsHiddenForBody.Add(panel);
                }
        } else
        {
            foreach (var panel in PanelsHiddenForBody)
                panel.Visible = true;

            PanelsHiddenForBody.Clear();
        }

        UpdateScrollButtons();
    }

    /// <summary>
    ///     Sets the NPC portrait texture. If ownsTexture is true, the container will dispose the texture when replaced or
    ///     hidden.
    /// </summary>
    public void SetPortrait(Texture2D? texture, bool ownsTexture)
    {
        DisposePortrait();
        PortraitTexture = texture;
        PortraitSpriteFrame = null;
        OwnsPortraitTexture = ownsTexture;

        //show the npctile background only for sprite portraits (not illustrations, not when hidden)
        NpcTileImage?.Visible = texture is not null && !ownsTexture;
    }

    public void SetPortrait(SpriteFrame spriteFrame)
    {
        DisposePortrait();
        PortraitTexture = spriteFrame.Texture;
        PortraitSpriteFrame = spriteFrame;
        OwnsPortraitTexture = false;

        NpcTileImage?.Visible = true;
    }

    /// <summary>
    ///     Shows the container for a DisplayDialog packet (opcode 0x30).
    /// </summary>
    public void ShowDialog(DisplayDialogArgs args)
    {
        if (args.DialogType is DialogType.CloseDialog)
        {
            HideAll();

            return;
        }

        IsDialogOpcode = true;
        CurrentDialogType = args.DialogType;
        CurrentMenuType = null;
        SourceEntityType = args.EntityType;
        SourceId = args.SourceId;
        PursuitId = args.PursuitId ?? 0;
        DialogId = args.DialogId;
        NpcName = args.Name;
        PortraitSpriteId = args.Sprite;
        PortraitColor = args.Color;
        IllustrationIndex = args.IllustrationIndex;

        HideAllSubPanels();
        SetDialogText(args.Text);
        SetNavigationButtons(args.HasNextButton, args.HasPreviousButton);
        MenuArgs = null;
        SpeakPrompt = null;
        SpeakEpilog = null;

        switch (args.DialogType)
        {
            case DialogType.Normal:
                break;

            case DialogType.DialogMenu:
            case DialogType.CreatureMenu:
                if (args.Options is not null && (args.Options.Count > 0))
                {
                    var options = args.Options
                                      .Select(o => (o, (ushort)0))
                                      .ToList();
                    DialogOption.ShowOptions(options);
                }

                break;

            case DialogType.TextEntry:
            case DialogType.Speak:
                HideNavigationButtons();

                var prompt = args.TextBoxPrompt ?? string.Empty;
                var epilog = string.Empty;

                if (args.DialogType is DialogType.Speak)
                {
                    SpeakPrompt = prompt;
                    SpeakEpilog = epilog;
                }

                DialogTextEntry.ShowTextEntry(prompt, (byte)(args.TextBoxLength ?? 255), epilog);

                break;

            case DialogType.Protected:
                HideNavigationButtons();
                DialogProtectedTextEntry.ShowProtected(args.Text);

                break;

            default:
                return;
        }

        if (NpcNameLabel is not null)
        {
            NpcNameLabel.Text = args.Name;
            NpcNameLabel.ForegroundColor = new Color(0, 255, 0);
        }

        Show();
    }

    /// <summary>
    ///     Shows the container for a DisplayMenu packet (opcode 0x2F).
    /// </summary>
    public void ShowMenu(DisplayMenuArgs args)
    {
        IsDialogOpcode = false;
        CurrentDialogType = null;
        CurrentMenuType = args.MenuType;
        SourceEntityType = args.EntityType;
        SourceId = args.SourceId;
        PursuitId = args.PursuitId;
        DialogId = 0;
        NpcName = args.Name;
        PortraitSpriteId = args.Sprite;
        PortraitColor = args.Color;
        IllustrationIndex = args.IllustrationIndex;

        MenuArgs = args.Args;
        HideAllSubPanels();
        HideNavigationButtons();
        SetDialogText(args.Text);

        switch (args.MenuType)
        {
            case MenuType.Menu:
            case MenuType.MenuWithArgs:
                if (args.Options is not null && (args.Options.Count > 0))
                {
                    var options = args.Options
                                      .Select(o => (o.Text, o.Pursuit))
                                      .ToList();
                    DialogOption.ShowOptions(options);
                }

                break;

            case MenuType.TextEntry:
                MenuTextEntry.ShowTextEntry(null);

                break;

            case MenuType.TextEntryWithArgs:
                MenuTextEntry.ShowTextEntry(args.Args);

                break;

            case MenuType.ShowItems:
                MenuShop.ShowMerchant(args);

                break;

            case MenuType.ShowPlayerItems:
            case MenuType.ShowSkills:
            case MenuType.ShowSpells:
            case MenuType.ShowPlayerSkills:
            case MenuType.ShowPlayerSpells:
                MenuList.ShowList(args);

                break;

            default:
                return;
        }

        if (CloseButton is not null)
        {
            CloseButton.Visible = true;
            CloseButton.Enabled = true;
        }

        if (TopButton is not null)
        {
            TopButton.Visible = true;
            TopButton.Enabled = true;
        }

        if (NpcNameLabel is not null)
        {
            NpcNameLabel.Text = args.Name;
            NpcNameLabel.ForegroundColor = LegendColors.Lime;
        }

        Show();
    }

    public override void Update(GameTime gameTime)
    {
        if (!Visible || !Enabled)
            return;

        //a popup answered for this dialog and the server never replied: show the dialog again
        if (PopupAnswerTimer is { } remaining)
        {
            remaining -= (float)gameTime.ElapsedGameTime.TotalSeconds;

            if (remaining <= 0)
                SetHiddenBehindPopup(false);
            else
                PopupAnswerTimer = remaining;
        }

        //animate scroll arrow buttons (flip frames every 500ms)
        var anyArrowVisible = ScrollUpButton is { Visible: true } || ScrollDownButton is { Visible: true };

        if (anyArrowVisible)
        {
            ArrowAnimTimer += (float)gameTime.ElapsedGameTime.TotalSeconds;

            if (ArrowAnimTimer >= ARROW_ANIM_INTERVAL)
            {
                ArrowAnimTimer -= ARROW_ANIM_INTERVAL;
                ArrowAnimFrame = !ArrowAnimFrame;
                var frameIndex = ArrowAnimFrame ? 1 : 0;

                if (ScrollUpButton is { Visible: true })
                    ScrollUpButton.NormalTexture = ScrollUpFrames[frameIndex];

                if (ScrollDownButton is { Visible: true })
                    ScrollDownButton.NormalTexture = ScrollDownFrames[frameIndex];
            }
        }

        base.Update(gameTime);
    }

    public override void OnKeyDown(KeyDownEvent e)
    {
        if (IsKeyboardReplyBlocked(e, KeyboardReplyPending))
        {
            e.Handled = true;

            return;
        }

        if (e.Keycode == Keycode.Escape)
        {
            HideAll();
            OnClose?.Invoke();
            e.Handled = true;

            return;
        }

        //a fresh enter/space press decides whether this hold may keep picking. A press that buys or picks from a shop
        //or list latches the hold, because the server answers with a confirm whose first option is highlighted and the
        //repeats would accept it. Any other press leaves the hold free, so holding space keeps answering plain option
        //menus -- refining a stack of ore, gems or fiber one confirm after another, as it always has
        ShopPickHeld = NextShopPickHeld(e, MenuShop.Visible || MenuList.Visible, ShopPickHeld);

        if (IsHeldPick(e, MenuShop.Visible || MenuList.Visible || ShopPickHeld))
        {
            e.Handled = true;

            return;
        }

        //shop and list menus browse with the arrows and buy/pick with enter or space
        if (MenuShop.Visible && MenuShop.HandleNavigationKey(e.Keycode))
        {
            e.Handled = true;

            return;
        }

        if (MenuList.Visible && MenuList.HandleNavigationKey(e.Keycode))
        {
            e.Handled = true;

            return;
        }

        //up/down — move the highlighted option in menus
        if (e.Keycode is Keycode.Up or Keycode.Down && DialogOption is { Visible: true, OptionCount: > 0 })
        {
            DialogOption.MoveHighlight(e.Keycode == Keycode.Up ? -1 : 1);
            e.Handled = true;

            return;
        }

        //space/enter — advance normal dialogs via next button, or select the highlighted option in menus
        if (e.Keycode is Keycode.Space or Keycode.Enter)
        {
            if (DialogOption is { Visible: true, OptionCount: > 0 })
            {
                MarkKeyboardReplySent(ref KeyboardReplyPending);
                OnOptionSelected?.Invoke(DialogOption.HighlightedIndex);
                e.Handled = true;
            } else if (NextButton is { Visible: true, Enabled: true })
            {
                MarkKeyboardReplySent(ref KeyboardReplyPending);
                OnNext?.Invoke();
                e.Handled = true;
            } else if (!DialogOption.Visible || (DialogOption.OptionCount == 0))
            {
                MarkKeyboardReplySent(ref KeyboardReplyPending);
                HideAll();
                OnClose?.Invoke();
                e.Handled = true;
            }
        }
    }

    /// <summary>
    ///     Set when the current Enter/Space hold started on a shop or list pick, so its repeats cannot answer the confirm
    ///     that pick brings up. Cleared by the next fresh press anywhere else.
    /// </summary>
    private bool ShopPickHeld;

    private bool KeyboardReplyPending;

    private static Rectangle Union(Rectangle a, Rectangle b)
    {
        var x = Math.Min(a.X, b.X);
        var y = Math.Min(a.Y, b.Y);
        var right = Math.Max(a.Right, b.Right);
        var bottom = Math.Max(a.Bottom, b.Bottom);

        return new Rectangle(x, y, right - x, bottom - y);
    }

    /// <summary>
    ///     Where a creature/item sprite portrait is drawn. <paramref name="naturalRect" /> is where it lands unscaled
    ///     (centred on the portrait tile's anchor). Only when that rect reaches into <paramref name="forbiddenRect" />
    ///     (the dialog text/button area of the bottom bar) is the sprite scaled down evenly — aspect ratio kept — so the
    ///     whole sprite fits inside <paramref name="portraitRect" />, centred in it. Every other portrait is returned
    ///     unchanged.
    /// </summary>
    internal static Rectangle PortraitDestination(Rectangle portraitRect, Rectangle forbiddenRect, Rectangle naturalRect)
    {
        if ((naturalRect.Width <= 0) || (naturalRect.Height <= 0) || (portraitRect.Width <= 0) || (portraitRect.Height <= 0))
            return naturalRect;

        if ((forbiddenRect.Width <= 0) || (forbiddenRect.Height <= 0) || !naturalRect.Intersects(forbiddenRect))
            return naturalRect;

        var scale = Math.Min(portraitRect.Width / (double)naturalRect.Width, portraitRect.Height / (double)naturalRect.Height);

        if (scale >= 1)
            return naturalRect;

        var width = Math.Max(1, (int)(naturalRect.Width * scale));
        var height = Math.Max(1, (int)(naturalRect.Height * scale));

        return new Rectangle(
            portraitRect.X + ((portraitRect.Width - width) / 2),
            portraitRect.Y + ((portraitRect.Height - height) / 2),
            width,
            height);
    }

    internal static bool IsKeyboardReplyBlocked(KeyDownEvent e, bool pending)
        => pending && (e.Keycode is Keycode.Enter or Keycode.Space);

    internal static void MarkKeyboardReplySent(ref bool pending) => pending = true;

    internal static void ResetKeyboardReply(ref bool pending) => pending = false;

    /// <summary>
    ///     The hold latch after <paramref name="e" />: a fresh Enter/Space press latches when it lands on an open shop or
    ///     list and frees otherwise; repeats and other keys leave it as it was.
    /// </summary>
    internal static bool NextShopPickHeld(KeyDownEvent e, bool shopOrListOpen, bool current)
        => !e.IsRepeat && (e.Keycode is Keycode.Enter or Keycode.Space) ? shopOrListOpen : current;

    /// <summary>
    ///     Whether <paramref name="e" /> is an auto-repeat of Enter or Space that must be swallowed: one made while a shop
    ///     or list is open, or one continuing a hold that began on a shop or list pick. Repeats on plain option menus and
    ///     dialog text go through, so a held key keeps answering them.
    /// </summary>
    internal static bool IsHeldPick(KeyDownEvent e, bool pickerOpen)
        => pickerOpen && e.IsRepeat && (e.Keycode is Keycode.Enter or Keycode.Space);

    private void UpdateScrollButtons()
    {
        var totalLines = DialogTextLabel.ContentHeight / TextRenderer.CHAR_HEIGHT;
        var innerH = DialogTextLabel.Height - DialogTextLabel.PaddingTop + DialogTextLabel.PaddingBottom;
        var visibleLines = innerH / TextRenderer.CHAR_HEIGHT;

        if (BodyHidden || (totalLines <= visibleLines))
        {
            ScrollUpButton?.Visible = false;

            ScrollDownButton?.Visible = false;

            return;
        }

        var maxScroll = totalLines - visibleLines;

        if (ScrollUpButton is not null)
        {
            ScrollUpButton.Visible = ScrollLine > 0;
            ScrollUpButton.Enabled = ScrollLine > 0;
        }

        if (ScrollDownButton is not null)
        {
            ScrollDownButton.Visible = ScrollLine < maxScroll;
            ScrollDownButton.Enabled = ScrollLine < maxScroll;
        }
    }
}
