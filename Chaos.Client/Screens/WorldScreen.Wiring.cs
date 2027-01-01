#region
using System.Reflection;
using System.Runtime.InteropServices;
using Chaos.Client.Collections;
using Chaos.Client.Controls.Components;
using Chaos.Client.Controls.Generic;
using Chaos.Client.Controls.World.Hud;
using Chaos.Client.Controls.World.Hud.Panel;
using Chaos.Client.Controls.World.Hud.Panel.Slots;
using Chaos.Client.Controls.World.Popups.BugReport;
using Chaos.Client.Controls.World.Popups.GroupPanels;
using Chaos.Client.Controls.World.Popups.Options;
using Chaos.Client.Extensions;
using Chaos.Client.Networking.Definitions;
using Chaos.Client.Systems;
using Chaos.Client.Systems.KeyBinds;
using Chaos.Client.ViewModel;
using Chaos.DarkAges.Definitions;
using Chaos.Networking.Entities.Client;
using Chaos.Networking.Entities.Server;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
#endregion

namespace Chaos.Client.Screens;

public sealed partial class WorldScreen
{
    #region Server Event Wiring
    private void WireServerEvents()
    {
        //player identity
        Game.Connection.OnUserId += HandleUserId;

        //map assembly events
        Game.Connection.OnMapInfo += HandleMapInfo;
        Game.Connection.OnMapData += HandleMapData;
        Game.Connection.OnMapLoadComplete += HandleMapLoadComplete;
        Game.Connection.OnZoneDisplay += HandleZoneDisplay;
        Game.Connection.OnLocationChanged += HandleLocationChanged;

        //entity events
        //worldstate updates (entity add/remove/walk/turn) are wired in chaosgame so they
        //work during world entry before this screen exists. we subscribe here only for
        //screen-specific side effects (hud updates, cache cleanup).
        Game.Connection.OnDisplayAisling += HandleDisplayAisling;
        Game.Connection.OnRemoveEntity += HandleRemoveEntity;
        Game.Connection.OnClientWalkResponse += HandleClientWalkResponse;
        Game.Connection.OnWalkReject += HandleWalkReject;
        WorldState.OnGiantStep += HandleGiantStep;

        //hud data events
        Game.Connection.OnAttributes += HandleAttributes;

        //chat events
        Game.Connection.OnDisplayPublicMessage += HandleDisplayPublicMessage;
        Game.Connection.OnServerMessage += HandleServerMessage;
        Game.Connection.OnUserOptions += HandleUserOptions;

        //npc dialog/menu
        WorldState.NpcInteraction.DialogChanged += HandleDialogChanged;
        WorldState.NpcInteraction.MenuChanged += HandleMenuChanged;

        //refresh response
        Game.Connection.OnRefreshResponse += HandleRefreshResponse;

        WorldState.Exchange.AmountRequested += HandleExchangeAmountRequested;
        WorldState.Exchange.Closed += HandleExchangeClosed;

        //board — subscribe to state events
        WorldState.Board.PostListChanged += HandleBoardPostListChanged;
        WorldState.Board.PostViewed += HandleBoardPostViewed;
        WorldState.Board.BoardListReceived += HandleBoardListReceived;
        WorldState.Board.ResponseReceived += HandleBoardResponse;

        //group invite — subscribe to state event
        WorldState.GroupInvite.Received += HandleGroupInviteReceived;

        //profiles
        Game.Connection.OnEditableProfileRequest += HandleEditableProfileRequest;
        Game.Connection.OnSelfProfile += HandleSelfProfile;
        Game.Connection.OnOtherProfile += HandleOtherProfile;
        Game.Connection.OnPortraitPicture += HandlePortraitPicture;
        Game.Connection.OnPaintedPortraitDisplay += HandlePaintedPortraitDisplay;

        //animations / effects / sound
        Game.Connection.OnBodyAnimation += HandleBodyAnimation;
        Game.Connection.OnAnimation += HandleAnimation;
        Game.Connection.OnSound += HandleSound;
        Game.Connection.OnCancelCasting += CastingSystem.CancelChant;

        //map transitions
        Game.Connection.OnMapChangePending += HandleMapChangePending;

        //logout / disconnect
        Game.Connection.OnExitResponse += HandleExitResponse;
        Game.Connection.StateChanged += HandleStateChanged;
        Game.Connection.OnRedirectReceived += HandleRedirectReceived;

        //health bars
        Game.Connection.OnHealthBar += HandleHealthBar;
        Game.Connection.OnSetEntityBarrier += HandleSetEntityBarrier;

        //bard song state / call
        Game.Connection.OnSetSongState += HandleSetSongState;
        Game.Connection.OnSongCall += HandleSongCall;

        //class resources -- plague doctor ichor / berserker rage / warlord valor / assassin malice
        Game.Connection.OnSetIchorState += HandleSetIchorState;
        Game.Connection.OnSetRageState += HandleSetRageState;
        Game.Connection.OnSetValorState += HandleSetValorState;
        Game.Connection.OnSetMaliceState += HandleSetMaliceState;
        Game.Connection.OnSetOxygenState += HandleSetOxygenState;
        Game.Connection.OnSetBindState += HandleSetBindState;
        Game.Connection.OnSetMapEffects += HandleSetMapEffects;
        Game.Connection.OnSetGroupState += HandleSetGroupState;
        Game.Connection.OnSetGroupPositions += HandleSetGroupPositions;

        //status effects
        Game.Connection.OnEffect += HandleEffect;

        //light level
        Game.Connection.OnLightLevel += HandleLightLevel;

        //metadata sync — reload metadata consumers after server handshake completes
        Game.OnMetaDataSyncComplete += HandleMetaDataSyncComplete;

        //notepad popups
        Game.Connection.OnDisplayReadonlyNotepad += HandleDisplayReadonlyNotepad;
        Game.Connection.OnDisplayEditableNotepad += HandleDisplayEditableNotepad;

        //world map
        Game.Connection.OnWorldMap += HandleWorldMap;

        //doors
        Game.Connection.OnDoor += HandleDoor;

        //market display
        Game.Connection.OnMarketDisplay += HandleMarketDisplay;
    }
    #endregion

    #region Exchange Wiring
    // Exchange subscriptions are intentionally layered across ExchangeControl and WorldScreen:
    //   - ExchangeControl subscribes to Started/ItemAdded/GoldSet/OtherAccepted/Closed — updates its own UI
    //   - WorldScreen (WireServerEvents) subscribes to AmountRequested (spawn amount popup) + Closed (screen-level teardown)
    // Closed is intentionally double-subscribed: the control hides itself, the screen runs side effects.
    // Don't collapse them — they serve different layers.
    private void WireExchange()
    {
        Exchange.OnOk += () => Game.Connection.SendExchangeInteraction(ExchangeRequestType.Accept, Exchange.OtherUserId);

        //inline money field committed the amount (Enter) — server treats it as a set and echoes the confirmed value
        Exchange.OnSetGold += amount
            => Game.Connection.SendExchangeInteraction(ExchangeRequestType.SetGold, Exchange.OtherUserId, goldAmount: amount);

        Exchange.OnCancel += () =>
        {
            Game.Connection.SendExchangeInteraction(ExchangeRequestType.Cancel, Exchange.OtherUserId);
            WorldState.Exchange.Close();
        };

        Exchange.ItemPortraitHovered += HandleExchangePortraitHovered;
        Exchange.ItemPortraitUnhovered += HandleExchangePortraitUnhovered;
    }

    #endregion

    #region Bank Wiring
    private void WireBank()
    {
        Game.Connection.OnBankDisplay += HandleBankDisplay;

        Bank.SearchSubmitted += query => Game.Connection.SendBankSearch(query);

        Bank.CategorySelected += category =>
        {
            WorldState.Bank.SelectCategory(category);
            Game.Connection.SendBankRequestCategory(category);
        };

        Bank.WithdrawRequested += WithdrawBankItem;

        //the footer gold icon is the only channel for withdrawing gold; a click or a drag onto the inventory prompts
        Bank.GoldWithdrawRequested += PromptBankGoldWithdraw;

        //a gesture picks the item but not the amount — a stack still has to be prompted for
        Bank.WithdrawGestured += BeginBankWithdraw;

        //a prompt that acts on the bank cannot outlive the bank: Hide() clears BankState, so confirming afterwards
        //would act on a window that is gone
        Bank.Closed += HideBankPrompts;

        //the session is the server's, so it needs to be told the window is gone. Range and disconnect cover the rest.
        Bank.Closed += Game.Connection.SendBankClose;
    }
    #endregion

    #region Slots Wiring
    private void WireSlots()
    {
        Game.Connection.OnSlotMachineDisplay += HandleSlotMachineDisplay;

        Slots.SpinRequested += () => Game.Connection.SendSlotSpin();

        //mirrors Bank.Closed -> SendBankClose: the session is the server's, so it needs to be told the window is
        //gone whether the player clicked Close/Escape or the server itself pushed the Close display that led here.
        Slots.Closed += () => Game.Connection.SendSlotClose();
    }
    #endregion

    #region Spindle Wiring
    private void WireSpindle()
    {
        Game.Connection.OnWheelDisplay += HandleWheelDisplay;

        Spindle.SpinRequested += stakeIndex => Game.Connection.SendWheelSpin(stakeIndex);

        //mirrors Slots.Closed -> SendSlotClose: the session is the server's, so it needs to be told the window is
        //gone whether the player clicked Close/Escape or the server itself pushed the Close display that led here.
        Spindle.Closed += () => Game.Connection.SendWheelClose();
    }
    #endregion

    #region Lockpick Wiring
    private void WireLockpick()
    {
        Game.Connection.OnLockpickDisplay += HandleLockpickDisplay;

        LockpickWindow.TurnRequested += pickDegrees => Game.Connection.SendLockpickTurn(pickDegrees);

        //like the Spindle: the session is the server's, so it is told whenever the window goes away
        LockpickWindow.Closed += () => Game.Connection.SendLockpickClose();
    }
    #endregion

    #region Fishing Wiring
    private void WireFishing()
    {
        Game.Connection.OnFishingDisplay += HandleFishingDisplay;

        FishingWindow.HoldRequested += () => Game.Connection.SendFishingHold();
        FishingWindow.ReleaseRequested += () => Game.Connection.SendFishingRelease();

        //the attempt is the server's, so it is told whenever the window goes away
        FishingWindow.Closed += () => Game.Connection.SendFishingClose();
    }
    #endregion

    #region Rubbing Wiring
    private void WireRubbing() => Game.Connection.OnCarvingRubbingDisplay += HandleCarvingRubbingDisplay;

    private void HandleCarvingRubbingDisplay(CarvingRubbingDisplayArgs args)
    {
        //no client reply: the rubbing is the viewer's alone, so closing it tells the server nothing
        if (args.Type == CarvingRubbingDisplayType.Open)
            RubbingWindow.Show(args.SlotCount, args.Glyphs, args.SandSeed);
        else
            RubbingWindow.Hide();
    }
    #endregion

    #region Quest Log Wiring
    private void WireQuestLog()
    {
        Game.Connection.OnQuestLogDisplay += HandleQuestLogDisplay;
        Game.Connection.OnHotkeyHelpOpen += HandleHotkeyHelpOpen;

        QuestLogWindow.GiveUpRequested += key => Game.Connection.SendQuestLogGiveUp(key);

        QuestLogWindow.Closed += () =>
        {
            QuestLogOpenPending = false;
            Game.Connection.SendQuestLogClose();
        };

        QuestLogWindow.PinToggled += key =>
        {
            if (key == WorldState.QuestWatch.PinnedKey)
                WorldState.QuestWatch.Unpin();
            else
                WorldState.QuestWatch.Pin(key);

            SaveQuestWatchIfDirty();
        };

        QuestTracker.UnpinClicked += () =>
        {
            WorldState.QuestWatch.Unpin();
            SaveQuestWatchIfDirty();
        };

        QuestTracker.TitleClicked += () =>
        {
            if (!QuestLogWindow.Visible)
                ToggleQuestLog();
        };
    }

    /// <summary>The Q button: closes an open quest log, or asks the server for the list and shows it when it arrives.</summary>
    private void ToggleQuestLog()
    {
        if (QuestLogWindow.Visible)
        {
            QuestLogWindow.Close();

            return;
        }

        QuestLogOpenPending = true;
        Game.Connection.SendQuestLogOpen();
    }
    #endregion

    #region Poker Wiring
    private void WirePoker()
    {
        Game.Connection.OnPokerTableDisplay += HandlePokerTableDisplay;

        Poker.ActionRequested += action => Game.Connection.SendPokerAct(action);

        //the emote goes to the world like any other: everyone sees it over the player's head, and the
        //seated players see it on each other's portraits because the panel hides the world behind it.
        Poker.EmoteRequested += animation => { TrySendEmote(animation); };

        //ordinary public speech: the room hears it, and the bubble the world would have drawn is drawn on
        //the poker table too, because the panel is covering the floor it would have appeared on.
        Poker.ChatRequested += message => Game.Connection.SendPublicMessage(message);

        Poker.SitOutRequested += () => Game.Connection.SendPokerSitOut();
        Poker.SitInRequested += () => Game.Connection.SendPokerSitIn();

        //mirrors Slots.Closed -> SendSlotClose: the session is the server's, so it needs to be told the window is
        //gone whether the player clicked Close/Escape or the server itself pushed the Close display that led here.
        //On the server, PokerTableScript.HandleInteraction routes PokerInteractionType.Close into the same
        //ReleaseSeat as Leave, on purpose ("a seat that keeps being dealt in behind a closed panel is a gold
        //trap") -- so closing the panel DOES stand the player up and DOES forfeit anything already committed to
        //a live hand, exactly like Leave. Closed and LeaveRequested still stay wired to different sends here: they
        //are distinct interaction types, and the server converging their effect is the server's call to make, not
        //ours to pre-empt on the client. The resulting echo on a server-pushed Close is deliberate and harmless,
        //though not for the reason one might guess: by the time it arrives the server has already run Table.Leave,
        //so WorldServer.OnPokerTableInteraction finds no table seated by this player and answers Rejected(NotSeated),
        //which PokerTableControl.OnRejected drops because the panel is no longer visible. Do not "fix" this into a
        //conditional -- a Close the server never hears about is the gold trap above.
        Poker.Closed += () => Game.Connection.SendPokerClose();
    }
    #endregion

    #region Beauty Shop Wiring
    private void WireBeautyShop()
    {
        Game.Connection.OnBeautyShopDisplay += HandleBeautyShopDisplay;

        BeautyShop.ApplyRequested += () =>
        {
            var vm = WorldState.BeautyShop;

            Game.Connection.SendBeautyShopApply(
                vm.Gender,
                (ushort)vm.HairStyle,
                vm.HairColor,
                vm.BodyColor,
                (byte)vm.FaceSprite);
        };

        //nothing is escrowed, so Close is informational; the server holds no session for the mirror
        BeautyShop.Closed += () => Game.Connection.SendBeautyShopClose();
    }
    #endregion

    #region Fitting Room Wiring
    //the window sends nothing: closing it only hides it, and the server closes it when the player steps off the tile
    private void WireFittingRoom() => Game.Connection.OnFittingRoomDisplay += HandleFittingRoomDisplay;
    #endregion

    #region Dye Shop Wiring
    private void WireDyeShop()
    {
        Game.Connection.OnDyeShopDisplay += HandleDyeShopDisplay;
        DyeShop.ApplyRequested += (slot, uniqueId, color) => Game.Connection.SendDyeShopApply(slot, uniqueId, color);

        //raised only by the player's own close; the server's Close hides the panel without echoing one back
        DyeShop.Closed += () => Game.Connection.SendDyeShopClose();
    }
    #endregion

    #region Bug Report Wiring
    private static readonly string ClientBuild
        = typeof(ChaosGame).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    private void WireBugReport()
    {
        Game.Connection.OnBugReportOpen += HandleBugReportOpen;
        BugReport.SendRequested += SendBugReport;
        BugReport.Cancelled += reportId => Game.Connection.SendBugReportCancel(reportId);
    }

    /// <summary>
    ///     Sends the report, then the picture in parts. A picture over the server's limit is not sent. The submit still
    ///     carries its length, so the server writes the report and notes why the picture is missing.
    /// </summary>
    private void SendBugReport(BugReportSubmission submission)
    {
        //SendIfWorld drops silently outside the World state: keep the window open with the
        //player's text and say so, instead of losing the report
        if (Game.Connection.State != ConnectionState.World)
        {
            BugReport.Reopen(submission);
            WorldState.Chat.AddOrangeBarMessage("Could not send the bug report: not connected.");

            return;
        }

        var picture = submission.Picture;
        var bounds = Game.Window.ClientBounds;

        Game.Connection.SendBugReportSubmit(
            new BugReportInteractionArgs
            {
                Type = BugReportInteractionType.Submit,
                ReportId = submission.ReportId,
                Category = submission.Category,
                Title = submission.Title,
                Description = submission.Description,
                PictureLength = (uint)(picture?.Length ?? 0),
                ClientBuild = BugReportUpload.Clip(ClientBuild),
                OsDescription = BugReportUpload.Clip(RuntimeInformation.OSDescription),
                FramesPerSecond = (ushort)Math.Clamp(DebugOverlay.FramesPerSecond, 0, ushort.MaxValue),
                PingMs = (ushort)Math.Clamp(LatencyMonitor.LatencyMs ?? 0L, 0L, ushort.MaxValue),
                HudStyle = (byte)(WorldHud == LargeHud ? 1 : 0),
                WindowWidth = (ushort)Math.Clamp(bounds.Width, 0, ushort.MaxValue),
                WindowHeight = (ushort)Math.Clamp(bounds.Height, 0, ushort.MaxValue)
            });

        if ((picture is null) || (picture.Length > BugReportProtocol.MAX_PICTURE_BYTES))
            return;

        var parts = BugReportUpload.SplitPicture(picture);

        for (var i = 0; i < parts.Count; i++)
            Game.Connection.SendBugReportPicturePart(submission.ReportId, (byte)i, parts[i]);
    }
    #endregion

    #region NPC Session Wiring
    private void WireNpcSession()
    {
        NpcSession.OnClose += () =>
        {
            if (NpcSession is { SourceId: { } sourceId, IsDialogOpcode: true })
                Game.Connection.SendDialogResponse(
                    NpcSession.SourceEntityType,
                    sourceId,
                    NpcSession.PursuitId,
                    NpcSession.DialogId);
        };

        NpcSession.OnTop += () =>
        {
            if (NpcSession.SourceId is { } sourceId)
                Game.Connection.ClickEntity(sourceId);
        };

        NpcSession.OnNext += () =>
        {
            if (NpcSession.SourceId is { } sourceId)
                Game.Connection.SendDialogResponse(
                    NpcSession.SourceEntityType,
                    sourceId,
                    NpcSession.PursuitId,
                    (ushort)(NpcSession.DialogId + 1));
        };

        NpcSession.OnPrevious += () =>
        {
            if (NpcSession.SourceId is { } sourceId)
                Game.Connection.SendDialogResponse(
                    NpcSession.SourceEntityType,
                    sourceId,
                    NpcSession.PursuitId,
                    (ushort)(NpcSession.DialogId - 1));
        };

        NpcSession.OnOptionSelected += optionIndex =>
        {
            if (NpcSession.SourceId is not { } sourceId)
                return;

            if (NpcSession.IsDialogOpcode)
                Game.Connection.SendDialogResponse(
                    NpcSession.SourceEntityType,
                    sourceId,
                    NpcSession.PursuitId,
                    (ushort)(NpcSession.DialogId + 1),
                    DialogArgsType.MenuResponse,
                    (byte)(optionIndex + 1));
            else
            {
                var pursuitId = NpcSession.GetOptionPursuitId(optionIndex);

                if (NpcSession.MenuArgs is not null)
                    Game.Connection.SendMenuResponse(
                        NpcSession.SourceEntityType,
                        sourceId,
                        pursuitId,
                        args: [NpcSession.MenuArgs]);
                else
                    Game.Connection.SendMenuResponse(NpcSession.SourceEntityType, sourceId, pursuitId);
            }
        };

        NpcSession.OnTextSubmit += text =>
        {
            if (NpcSession.SourceId is not { } sourceId)
                return;

            if (NpcSession.IsDialogOpcode)
            {
                //speak: broadcast the combined prompt + input + epilog as a public say first
                if (NpcSession.CurrentDialogType is DialogType.Speak)
                {
                    var sayParts = new[]
                    {
                        NpcSession.SpeakPrompt,
                        text,
                        NpcSession.SpeakEpilog
                    };

                    var sayText = string.Join(" ", sayParts.Where(s => !string.IsNullOrEmpty(s)));

                    Game.Connection.SendPublicMessage(sayText);
                }

                Game.Connection.SendDialogResponse(
                    NpcSession.SourceEntityType,
                    sourceId,
                    NpcSession.PursuitId,
                    (ushort)(NpcSession.DialogId + 1),
                    DialogArgsType.TextResponse,
                    args: [text]);
            } else
            {
                //include previous args for textentrywithargs
                var prevArgs = NpcSession.GetMenuTextPreviousArgs();

                if (prevArgs is not null)
                    Game.Connection.SendMenuResponse(
                        NpcSession.SourceEntityType,
                        sourceId,
                        NpcSession.PursuitId,
                        args:
                        [
                            prevArgs,
                            text
                        ]);
                else
                    Game.Connection.SendMenuResponse(
                        NpcSession.SourceEntityType,
                        sourceId,
                        NpcSession.PursuitId,
                        args: [text]);
            }
        };

        NpcSession.OnProtectedSubmit += (id, password) =>
        {
            if (NpcSession.SourceId is not { } sourceId)
                return;

            Game.Connection.SendDialogResponse(
                NpcSession.SourceEntityType,
                sourceId,
                NpcSession.PursuitId,
                (ushort)(NpcSession.DialogId + 1),
                DialogArgsType.TextResponse,
                args:
                [
                    id,
                    password
                ]);
        };

        NpcSession.OnItemHoverEnter += name => ItemTooltip.Show(
            name,
            0,
            0,
            InputBuffer.MouseX,
            InputBuffer.MouseY);

        NpcSession.OnItemHoverExit += () => ItemTooltip.Hide();

        NpcSession.OnMerchantItemSelected += selectedIndex =>
        {
            if (NpcSession.SourceId is not { } sourceId)
                return;

            var name = NpcSession.GetMerchantEntryName(selectedIndex);

            if (name is not null)
                Game.Connection.SendMenuResponse(
                    NpcSession.SourceEntityType,
                    sourceId,
                    NpcSession.PursuitId,
                    args: [name]);
        };

        NpcSession.OnListItemSelected += selectedIndex =>
        {
            if (NpcSession.SourceId is not { } sourceId)
                return;

            var slot = NpcSession.GetListEntrySlot(selectedIndex);

            if (slot is null)
                return;

            if (NpcSession.CurrentMenuType is MenuType.ShowPlayerItems or MenuType.ShowPlayerSkills or MenuType.ShowPlayerSpells)
                Game.Connection.SendMenuResponse(
                    NpcSession.SourceEntityType,
                    sourceId,
                    NpcSession.PursuitId,
                    slot.Value);
            else
            {
                var name = NpcSession.GetListEntryName(selectedIndex);

                if (name is not null)
                    Game.Connection.SendMenuResponse(
                        NpcSession.SourceEntityType,
                        sourceId,
                        NpcSession.PursuitId,
                        args: [name]);
            }
        };
    }
    #endregion

    #region Board/Mail Wiring
    private void WireMailControls()
    {
        WireBoardListControl();
        WireArticleListControl();
        WireMailListControl();
        WireArticleReadControl();
        WireMailReadControl();
        WireArticleSendControl();
        WireMailSendControl();

        DeleteConfirm.OnOk += () =>
        {
            PendingDeleteAction?.Invoke();
            PendingDeleteAction = null;
            DeleteConfirm.Hide();
        };

        DeleteConfirm.OnCancel += () =>
        {
            PendingDeleteAction = null;
            DeleteConfirm.Hide();
        };

        WorldState.Board.SessionClosed += HideAllBoardControls;
    }

    private void ToggleSocialStatusPicker()
    {
        if (SocialStatusPicker.Visible)
        {
            SocialStatusPicker.Hide();

            WorldHud.EmoteButton?.IsSelected = false;

            return;
        }

        var emoteBtn = WorldHud.EmoteButton;
        var viewport = WorldHud.ViewportBounds;

        if (emoteBtn is not null)
        {
            SocialStatusPicker.X = emoteBtn.ScreenX - SocialStatusPicker.Width / 2 + emoteBtn.Width / 2;
            SocialStatusPicker.Y = emoteBtn.ScreenY - SocialStatusPicker.Height - 2 + 24;
        } else
        {
            //fallback positioning when no emote button exists
            SocialStatusPicker.CenterHorizontallyIn(viewport);
            SocialStatusPicker.Y = viewport.Y + viewport.Height - SocialStatusPicker.Height;
        }

        if (SocialStatusPicker.X < viewport.X)
            SocialStatusPicker.X = viewport.X;

        if ((SocialStatusPicker.X + SocialStatusPicker.Width) > (viewport.X + viewport.Width))
            SocialStatusPicker.X = viewport.X + viewport.Width - SocialStatusPicker.Width;

        emoteBtn?.IsSelected = true;

        SocialStatusPicker.Show();
    }

    /// <summary>What the shared town-map toggle does for its inputs, so the order of checks is unit-tested.</summary>
    internal enum TownMapToggle
    {
        Close,
        Open,
        Ignore
    }

    internal static TownMapToggle DecideTownMapToggle(bool townMapVisible, MapFlags mapFlags)
    {
        //an open map always closes first, even on a NoTownMap map: the flag may have arrived while it was open
        if (townMapVisible)
            return TownMapToggle.Close;

        return mapFlags.HasFlag(MapFlags.NoTownMap) ? TownMapToggle.Ignore : TownMapToggle.Open;
    }

    /// <summary>
    ///     Opens or closes the town map. Shared by the T key and the HUD map button, so the NoTownMap map flag holds for
    ///     both.
    /// </summary>
    private void ToggleTownMap()
    {
        switch (DecideTownMapToggle(TownMapControl.Visible, CurrentMapFlags))
        {
            case TownMapToggle.Close:
                TownMapControl.Hide();

                break;
            case TownMapToggle.Open:
                var player = WorldState.GetPlayerEntity();

                if (player is not null)
                    TownMapControl.Show(CurrentMapId, player.TileX, player.TileY);

                break;
            case TownMapToggle.Ignore:
                break;
        }
    }

    private bool IsAnyBoardPanelVisible() =>
        BoardList.Visible
        || ArticleList.Visible
        || ArticleRead.Visible
        || ArticleSend.Visible
        || MailList.Visible
        || MailRead.Visible
        || MailSend.Visible;

    /// <summary>
    ///     Closes all Q/W/E/R toggle panels except the one identified by <paramref name="except" />.
    ///     Slide panels animate out concurrently with the new panel sliding in. Button deselection
    ///     is handled by the OnClose/SessionClosed events that fire when slide-out completes.
    /// </summary>
    private void ForceCloseOtherTogglePanels(GameAction except)
    {
        if ((except != GameAction.Options) && MainOptions.Visible)
        {
            SettingsDialog.Hide();
            MacrosList.Hide();
            FriendsList.Hide();
            MainOptions.SlideClose();
        }

        if ((except != GameAction.Boards) && IsAnyBoardPanelVisible())
        {
            if (BoardList.Visible)
                BoardList.SlideClose();
            else
                WorldState.Board.CloseSession();
        }

        if ((except != GameAction.WorldList) && WorldList.Visible)
            WorldList.SlideClose();

        if ((except != GameAction.SocialStatus) && SocialStatusPicker.Visible)
        {
            SocialStatusPicker.Hide();

            WorldHud.EmoteButton?.IsSelected = false;
        }
    }

    private void HideAllBoardControls()
    {
        BoardList.Hide();
        ArticleList.Hide();
        ArticleRead.Hide();
        ArticleSend.Hide();
        MailList.Hide();
        MailRead.Hide();
        MailSend.Hide();
    }

    /// <summary>
    ///     UIPanel subclass that delegates root-level input events back to WorldScreen.
    ///     Used as the Root panel so the dispatcher's bubble-up terminates with WorldScreen's handlers.
    /// </summary>
    private sealed class WorldRootPanel : UIPanel
    {
        private readonly WorldScreen Screen;

        public WorldRootPanel(WorldScreen screen) => Screen = screen;

        public override void OnKeyDown(KeyDownEvent e) => Screen.OnRootKeyDown(e);
        public override void OnMouseDown(MouseDownEvent e) => Screen.OnRootMouseDown(e);
        public override void OnClick(ClickEvent e) => Screen.OnRootClick(e);
        public override void OnMouseScroll(MouseScrollEvent e) => Screen.OnRootMouseScroll(e);
        public override void OnDoubleClick(DoubleClickEvent e) => Screen.OnRootDoubleClick(e);
        public override void OnDragDrop(DragDropEvent e) => Screen.OnRootDragDrop(e);
    }

    private void WireBoardListControl()
    {
        BoardList.OnViewBoard += boardId =>
        {
            WorldState.Board.IsBoardListPending = true;
            WorldState.Board.WasOpenedFromBoardList = true;
            Game.Connection.SendBoardInteraction(BoardRequestType.ViewBoard, boardId, startPostId: short.MaxValue);
        };

        BoardList.OnClose += () => WorldState.Board.CloseSession();
    }

    private void WireArticleListControl()
    {
        ArticleList.OnViewPost += postId =>
        {
            Game.Connection.SendBoardInteraction(
                BoardRequestType.ViewPost,
                ArticleList.BoardId,
                postId,
                controls: BoardControls.RequestPost);
        };

        ArticleList.OnNewPost += () =>
        {
            ArticleList.Hide();
            ArticleSend.BoardId = ArticleList.BoardId;
            ArticleSend.ShowCompose(WorldHud.PlayerName);
        };

        ArticleList.OnDeletePost += postId =>
        {
            PendingDeleteAction = () =>
            {
                PendingBoardSuccessAction = () => ArticleList.RemoveEntry(postId);
                Game.Connection.SendBoardInteraction(BoardRequestType.Delete, ArticleList.BoardId, postId);
            };

            DeleteConfirm.Show("Delete this post?");
        };

        ArticleList.OnHighlight += postId =>
        {
            PendingBoardSuccessAction = () => ArticleList.ToggleHighlight(postId);
            Game.Connection.SendBoardInteraction(BoardRequestType.Highlight, ArticleList.BoardId, postId);
        };

        ArticleList.OnLoadMorePosts += lastPostId =>
        {
            LoadingMoreBoardPosts = true;
            Game.Connection.SendBoardInteraction(BoardRequestType.ViewBoard, ArticleList.BoardId, startPostId: lastPostId);
        };

        ArticleList.OnUp += () =>
        {
            ArticleList.Hide();

            if (WorldState.Board.WasOpenedFromBoardList && WorldState.Board.AvailableBoards is { Count: > 0 })
                BoardList.ShowBoards(
                    WorldState.Board
                              .AvailableBoards
                              .Select(b => (b.BoardId, b.Name))
                              .ToList(),
                    false);
            else
                WorldState.Board.CloseSession();
        };

        ArticleList.OnClose += () => WorldState.Board.CloseSession();
    }

    private void WireMailListControl()
    {
        MailList.OnViewPost += postId =>
        {
            Game.Connection.SendBoardInteraction(
                BoardRequestType.ViewPost,
                MailList.BoardId,
                postId,
                controls: BoardControls.RequestPost);
        };

        MailList.OnNewMail += () =>
        {
            MailList.Hide();
            MailSend.BoardId = MailList.BoardId;
            MailSend.ShowCompose();
        };

        MailList.OnDeletePost += postId =>
        {
            PendingDeleteAction = () =>
            {
                PendingBoardSuccessAction = () => MailList.RemoveEntry(postId);
                Game.Connection.SendBoardInteraction(BoardRequestType.Delete, MailList.BoardId, postId);
            };

            DeleteConfirm.Show("Delete this post?");
        };

        MailList.OnReplyPost += _ =>
        {
            MailSend.BoardId = MailList.BoardId;
            MailList.Hide();
            MailSend.ShowCompose(MailList.CurrentAuthor);
        };

        MailList.OnLoadMorePosts += lastPostId =>
        {
            LoadingMoreBoardPosts = true;
            Game.Connection.SendBoardInteraction(BoardRequestType.ViewBoard, MailList.BoardId, startPostId: lastPostId);
        };

        MailList.OnUp += () =>
        {
            MailList.Hide();

            if (WorldState.Board.WasOpenedFromBoardList && WorldState.Board.AvailableBoards is { Count: > 0 })
                BoardList.ShowBoards(
                    WorldState.Board
                              .AvailableBoards
                              .Select(b => (b.BoardId, b.Name))
                              .ToList(),
                    false);
            else
                WorldState.Board.CloseSession();
        };

        MailList.OnClose += () => WorldState.Board.CloseSession();
    }

    private void WireArticleReadControl()
    {
        ArticleRead.OnUp += () =>
        {
            ArticleRead.Hide();
            ArticleList.Show();
        };

        ArticleRead.OnClose += () => WorldState.Board.CloseSession();

        ArticleRead.OnPrev += () =>
        {
            var prevId = (short)Math.Min(ArticleRead.CurrentPostId + 1, short.MaxValue);

            Game.Connection.SendBoardInteraction(
                BoardRequestType.ViewPost,
                ArticleRead.BoardId,
                prevId,
                controls: BoardControls.PreviousPage);
        };

        ArticleRead.OnNext += () =>
        {
            var nextId = (short)Math.Max(ArticleRead.CurrentPostId - 1, 1);

            Game.Connection.SendBoardInteraction(
                BoardRequestType.ViewPost,
                ArticleRead.BoardId,
                nextId,
                controls: BoardControls.NextPage);
        };

        ArticleRead.OnDeletePost += postId =>
        {
            PendingDeleteAction = () =>
            {
                PendingBoardSuccessAction = () =>
                {
                    ArticleList.RemoveEntry(postId);
                    ArticleRead.Hide();
                    ArticleList.Show();
                };
                Game.Connection.SendBoardInteraction(BoardRequestType.Delete, ArticleRead.BoardId, postId);
            };

            DeleteConfirm.Show("Delete this post?");
        };

        ArticleRead.OnNewPost += () =>
        {
            ArticleRead.Hide();
            ArticleSend.BoardId = ArticleRead.BoardId;
            ArticleSend.ShowCompose(WorldHud.PlayerName);
        };
    }

    private void WireMailReadControl()
    {
        MailRead.OnUp += () =>
        {
            MailRead.Hide();
            MailList.Show();
        };

        MailRead.OnQuit += () => WorldState.Board.CloseSession();

        MailRead.OnPrev += () =>
        {
            var prevId = (short)Math.Min(MailRead.CurrentPostId + 1, short.MaxValue);

            Game.Connection.SendBoardInteraction(
                BoardRequestType.ViewPost,
                MailRead.BoardId,
                prevId,
                controls: BoardControls.PreviousPage);
        };

        MailRead.OnNext += () =>
        {
            var nextId = (short)Math.Max(MailRead.CurrentPostId - 1, 1);

            Game.Connection.SendBoardInteraction(
                BoardRequestType.ViewPost,
                MailRead.BoardId,
                nextId,
                controls: BoardControls.NextPage);
        };

        MailRead.OnReplyPost += _ =>
        {
            MailRead.Hide();
            MailSend.BoardId = MailRead.BoardId;
            MailSend.ShowCompose(MailRead.CurrentAuthor);
        };

        MailRead.OnDeletePost += postId =>
        {
            PendingDeleteAction = () =>
            {
                PendingBoardSuccessAction = () =>
                {
                    MailList.RemoveEntry(postId);
                    MailRead.Hide();
                    MailList.Show();
                };
                Game.Connection.SendBoardInteraction(BoardRequestType.Delete, MailRead.BoardId, postId);
            };

            DeleteConfirm.Show("Delete this post?");
        };

        MailRead.OnNewMail += () =>
        {
            MailRead.Hide();
            MailSend.BoardId = MailRead.BoardId;
            MailSend.ShowCompose();
        };
    }

    private void WireArticleSendControl()
    {
        ArticleSend.OnSend += (subject, body) =>
        {
            Game.Connection.SendBoardInteraction(
                BoardRequestType.NewPost,
                ArticleSend.BoardId,
                subject: subject,
                message: body);

            //re-request post list — compose stays visible until server responds
            WorldState.Board.IsBoardListPending = true;
            Game.Connection.SendBoardInteraction(BoardRequestType.ViewBoard, ArticleSend.BoardId, startPostId: short.MaxValue);
        };

        ArticleSend.OnCancel += () =>
        {
            ArticleSend.Hide();
            ArticleList.Show();
        };
    }

    private void WireMailSendControl()
    {
        MailSend.OnSend += (recipient, subject, body) =>
        {
            Game.Connection.SendBoardInteraction(
                BoardRequestType.SendMail,
                MailSend.BoardId,
                to: recipient,
                subject: subject,
                message: body);

            //re-request post list — compose stays visible until server responds
            WorldState.Board.IsBoardListPending = true;
            Game.Connection.SendBoardInteraction(BoardRequestType.ViewBoard, MailSend.BoardId, startPostId: short.MaxValue);
        };

        MailSend.OnCancel += () =>
        {
            MailSend.Hide();
            MailList.Show();
        };
    }
    #endregion

    #region HUD Panel Wiring
    private void WireHudPanels(IWorldHud hud)
    {
        //layout/expand
        if (hud.ChangeLayoutButton is not null)
            hud.ChangeLayoutButton.Clicked += SwapHudLayout;

        if (hud.ExpandButton is not null)
            hud.ExpandButton.Clicked += () => hud.ToggleExpand();

        //action buttons
        if (hud.OptionButton is not null)
        {
            hud.OptionButton.Clicked += () =>
            {
                hud.OptionButton!.IsSelected = true;
                MainOptions.Show();
            };

            MainOptions.OnClose += () => hud.OptionButton.IsSelected = false;
        }

        if (hud.QuestButton is not null)
            hud.QuestButton.Clicked += ToggleQuestLog;

        if (hud.SettingsButton is not null)
            hud.SettingsButton.Clicked += () =>
            {
                if (!MacrosList.Visible && !FriendsList.Visible)
                    SettingsDialog.Show();
            };

        if (hud.GroupButton is not null)
            hud.GroupButton.Clicked += () =>
            {
                GroupPanel.ShowMembers();
                Game.Connection.RequestSelfProfile();
            };

        if (hud.GroupIndicator is not null)
            hud.GroupIndicator.Clicked += () => Game.Connection.ToggleGroup();

        if (hud.UsersButton is not null)
        {
            hud.UsersButton.Clicked += () =>
            {
                if (WorldList.Visible)
                {
                    WorldList.Hide();

                    return;
                }

                hud.UsersButton!.IsSelected = true;
                Game.Connection.RequestWorldList();
            };

            WorldList.OnClose += () => hud.UsersButton.IsSelected = false;
        }

        WorldList.OnWhisperRequested += WhisperTo;

        //double-clicking your own world list row opens your profile on the Emblem tab
        WorldList.OnEmblemBookRequested += () =>
        {
            SelfProfileRequested = true;
            SelfProfileRequestedTab = StatusBookTab.Emblem;
            Game.Connection.RequestSelfProfile();
        };

        if (hud.BulletinButton is not null)
        {
            hud.BulletinButton.Clicked += () =>
            {
                hud.BulletinButton!.IsSelected = true;
                Game.Connection.SendBoardInteraction(BoardRequestType.BoardList);
            };

            WorldState.Board.SessionClosed += ResetBulletinButtonSelection;
        }

        hud.InventoryReactivated += () =>
        {
            SelfProfileRequested = true;
            SelfProfileRequestedTab = StatusBookTab.Equipment;
            Game.Connection.RequestSelfProfile();
        };

        if (hud.LegendButton is not null)
            hud.LegendButton.Clicked += () =>
            {
                SelfProfileRequested = true;
                SelfProfileRequestedTab = StatusBookTab.Legend;
                Game.Connection.RequestSelfProfile();
            };

        if (hud.TownMapButton is not null)
            hud.TownMapButton.Clicked += ToggleTownMap;

        if (hud.EmoteButton is not null)
            hud.EmoteButton.Clicked += ToggleSocialStatusPicker;

        if (hud.EmoteButton is not null)
            SocialStatusPicker.OnClosed += () => hud.EmoteButton.IsSelected = false;

        if (hud.CharScreenshotButton is not null)
            hud.CharScreenshotButton.Clicked += () => Game.RequestScreenshot();

        if (hud.MailButton is not null)
        {
            hud.MailButton.Clicked += () =>
            {
                hud.MailButton!.IsSelected = true;
                Game.Connection.SendBoardInteraction(BoardRequestType.BoardList);
            };

            WorldState.Board.SessionClosed += ResetMailButtonSelection;
        }

        //chat input events
        hud.ChatInput.MessageSent += msg => Game.Connection.SendPublicMessage(msg);
        hud.ChatInput.ShoutSent += msg => Game.Connection.SendShout(msg);
        hud.ChatInput.WhisperSent += (target, msg) => Game.Connection.SendWhisper(target, msg);
        hud.ChatInput.IgnoreAdded += name => Game.Connection.SendAddIgnore(name);
        hud.ChatInput.IgnoreRemoved += name => Game.Connection.SendRemoveIgnore(name);
        hud.ChatInput.IgnoreListRequested += () => Game.Connection.SendIgnoreRequest();

        //slot events
        hud.Inventory.OnSlotClicked += HandleInventorySlotClicked;
        hud.Inventory.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.Inventory, s, t);
        hud.Inventory.OnSlotDroppedOutside += HandleInventoryDropInViewport;
        hud.SkillBook.OnSlotClicked += HandleSkillSlotClicked;
        hud.SkillBook.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SkillBook, s, t);
        hud.SkillBookAlt.OnSlotClicked += HandleSkillSlotClicked;
        hud.SkillBookAlt.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SkillBook, s, t);
        hud.SpellBook.OnSlotClicked += HandleSpellSlotClicked;
        hud.SpellBook.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SpellBook, s, t);
        hud.SpellBook.OnSlotDroppedOutside += HandleSpellSlotDropped;
        hud.SpellBookAlt.OnSlotClicked += HandleSpellSlotClicked;
        hud.SpellBookAlt.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SpellBook, s, t);
        hud.SpellBookAlt.OnSlotDroppedOutside += HandleSpellSlotDropped;

        //tools (h tab) — page 3 world abilities
        hud.Tools.WorldSkills.OnSlotClicked += HandleSkillSlotClicked;
        hud.Tools.WorldSkills.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SkillBook, s, t);
        hud.Tools.WorldSpells.OnSlotClicked += HandleSpellSlotClicked;
        hud.Tools.WorldSpells.OnSlotSwapped += (s, t) => Game.Connection.SwapSlot(PanelType.SpellBook, s, t);
        hud.Tools.WorldSpells.OnSlotDroppedOutside += HandleSpellSlotDropped;

        WireAbilityRightClicks(hud.SkillBook);
        WireAbilityRightClicks(hud.SkillBookAlt);
        WireAbilityRightClicks(hud.SpellBook);
        WireAbilityRightClicks(hud.SpellBookAlt);
        WireAbilityRightClicks(hud.Tools.WorldSkills);
        WireAbilityRightClicks(hud.Tools.WorldSpells);

        hud.StatsPanel.OnRaiseStat += stat => Game.Connection.RaiseStat(stat);

        hud.StatsPanel.OnHoverEnter += count => WorldHud.SetDescription($"Level Up Point: {count}");
        hud.StatsPanel.OnHoverExit += () => WorldHud.SetDescription(null);

        hud.Inventory.OnSlotHoverEnter += HandleInventoryHoverEnter;
        hud.Inventory.OnSlotHoverExit += HandleInventoryHoverExit;

        foreach (var panel in new PanelBase[]
                 {
                     hud.Inventory,
                     hud.SkillBook,
                     hud.SkillBookAlt,
                     hud.SpellBook,
                     hud.SpellBookAlt,
                     hud.Tools.WorldSkills,
                     hud.Tools.WorldSpells
                 })
        {
            panel.OnSlotHoverEnter += slot => WorldHud.SetDescription(slot is AbilitySlotControl ability ? ability.HoverText : slot.SlotName);
            panel.OnSlotHoverExit += () => WorldHud.SetDescription(null);
        }

        //large hud: show a tooltip popup (matching the equipment tab's style) when hovering skill/spell slots so the
        //full ability name + level details are visible above the slot
        if (hud is LargeWorldHudControl largeHud)
            foreach (var panel in new PanelBase[]
                     {
                         hud.SkillBook,
                         hud.SkillBookAlt,
                         hud.SpellBook,
                         hud.SpellBookAlt,
                         hud.Tools.WorldSkills,
                         hud.Tools.WorldSpells
                     })
            {
                panel.OnSlotHoverEnter += largeHud.ShowSlotTooltip;
                panel.OnSlotHoverExit += largeHud.HideSlotTooltip;
            }
    }

    private void ResetBulletinButtonSelection() => WorldHud.BulletinButton?.IsSelected = false;

    private void ResetMailButtonSelection() => WorldHud.MailButton?.IsSelected = false;

    /// <summary>Re-anchors the pinned-quest tracker to the active viewport, clear of any bars docked on the right.</summary>
    private void AnchorQuestTracker()
    {
        var viewport = WorldHud.ViewportBounds;
        var rightReserved = GroupPanelStack.DEFAULT_LEFT_MARGIN;
        var gap = 0;

        foreach (var bar in HotbarBars)
            if ((bar is not null) && bar.IsShown && bar.IsDocked && (bar.Edge == HotbarDock.Right))
            {
                rightReserved += bar.Width + gap;
                gap = HOTBAR_STACK_GAP;
            }

        QuestTracker.Anchor(viewport, rightReserved);
    }

    private void SwapHudLayout()
    {
        LeaveSeatedUi();

        WorldHud.Inventory.ForceHoverExit();

        var activeTab = WorldHud.ActiveTab;

        ((UIPanel)WorldHud).Visible = false;
        WorldHud = WorldHud == SmallHud ? LargeHud : SmallHud;
        ((UIPanel)WorldHud).Visible = true;
        WorldHud.ChatInput.RegisterAsActiveChatInput();
        WorldHud.ShowTab(activeTab);
        WorldHud.SetQuestBadge(WorldState.QuestWatch.HasUnseen);
        AnchorQuestTracker();

        var viewport = WorldHud.ViewportBounds;
        Camera.Resize(viewport.Width, viewport.Height);
        UpdateCameraOffset(viewport);
        BattleworldMiniMap?.SetViewportBounds(viewport);
        BattleworldQueues?.SetViewportBounds(viewport);
        DockSystemMessages();
        WorldList.SetViewportBounds(viewport);
        BoardList.SetViewportBounds(viewport);
        ArticleList.SetViewportBounds(viewport);
        ArticleRead.SetViewportBounds(viewport);
        ArticleSend.SetViewportBounds(viewport);
        MailList.SetViewportBounds(viewport);
        MailRead.SetViewportBounds(viewport);
        MailSend.SetViewportBounds(viewport);
        VotePanel.SetViewportBounds(viewport);
        GroupVitals.SetViewportBounds(viewport);
        RaidVitals.SetViewportBounds(viewport);
        BattleworldScoreboard?.SetViewportBounds(viewport);
        BattleworldWinner?.SetViewportBounds(viewport);

        FollowPlayerCamera();

        //rebuild darkness texture immediately so this frame's draw uses the new viewport size —
        //DarknessRenderer.Update runs earlier in the frame (before ProcessInput), so without this
        //the first frame after the swap would draw the old-sized texture over the new viewport
        DarknessRenderer.Smooth = ClientSettings.ScrollLevel > 0;

        if (DarknessRenderer.IsActive)
        {
            Lighting.Gather(MapFile, CurrentMapFlags, Camera, SpotlightFrames);
            DarknessRenderer.Update(Camera, viewport, Lighting.Sources);
        }

        //weather uses fresh viewport each frame via WorldHud.ViewportBounds, but snow needs an
        //immediate respawn into the new bounds so particles don't clump at the old edges
        if (WeatherRenderer.IsActive)
            WeatherRenderer.Update(new GameTime(), viewport);
    }

    /// <summary>
    ///     Calls an action on all HUD instances so both stay in sync regardless of which is visible.
    /// </summary>
    private void UpdateHuds<T>(Action<IWorldHud, T> op, T arg)
    {
        op(SmallHud, arg);
        op(LargeHud, arg);
    }

    private void UpdateHuds<T1, T2>(Action<IWorldHud, T1, T2> op, T1 arg1, T2 arg2)
    {
        op(SmallHud, arg1, arg2);
        op(LargeHud, arg1, arg2);
    }

    private static class HudOps
    {
        public static readonly Action<IWorldHud, int, int> SetCoords =
            static (h, x, y) => h.SetCoords(x, y);

        public static readonly Action<IWorldHud, int> SetBarrier =
            static (h, remaining) => h.SetBarrier(remaining);

        public static readonly Action<IWorldHud, string> SetZoneName =
            static (h, name) => h.SetZoneName(name);

        public static readonly Action<IWorldHud, string> SetPlayerName =
            static (h, name) => h.SetPlayerName(name);

        public static readonly Action<IWorldHud, string> SetServerName =
            static (h, name) => h.SetServerName(name);

        public static readonly Action<IWorldHud, string> ShowPersistentMessage =
            static (h, msg) => h.ShowPersistentMessage(msg);

        public static readonly Action<IWorldHud, Texture2D> SetEmoteIcon = static (h, icon) =>
        {
            if (h.EmoteButton is null)
                return;

            h.EmoteButton.NormalTexture = icon;
            h.EmoteButton.SelectedTexture = icon;
        };

        public static readonly Action<IWorldHud, EffectArgs> SetEffect =
            static (h, args) => h.EffectBar.SetEffect(
                args.EffectIcon,
                args.EffectColor,
                args.StackCount,
                args.Name,
                args.RemainingSeconds);
    }
    #endregion

    #region Options Dialog Wiring
    private void WireOptionsDialog()
    {
        MainOptions.OnMacro += () => ToggleSubPanel(MacrosList, SettingsDialog, FriendsList);
        MainOptions.OnSettings += () => ToggleSubPanel(SettingsDialog, MacrosList, FriendsList);
        MainOptions.OnFriends += () => ToggleSubPanel(FriendsList, MacrosList, SettingsDialog);

        MainOptions.OnExit += () => Game.Connection.RequestExit();

        MainOptions.OnSoundVolumeChanged += volume =>
        {
            Game.SoundSystem.SetSoundVolume(volume);
            ClientSettings.SoundVolume = volume;
            ClientSettings.Save();
        };

        MainOptions.OnMusicVolumeChanged += volume =>
        {
            Game.SoundSystem.SetMusicVolume(volume);
            ClientSettings.MusicVolume = volume;
            ClientSettings.Save();
        };

        //the sliders show the install-wide values until the character's own file is read, but the mixer stays silent
        //until then. The server sends the map's music, and anything a map script plays on entry, before it sends the
        //player, and LoadCharacterSettings, which puts the character's own volume on the mixer, waits for the player.
        //Playing those at the install-wide volume (or the default 5, with no install-wide file) let a character with
        //sound turned off hear a burst of it on every login
        MainOptions.SetSoundVolume(ClientSettings.SoundVolume);
        MainOptions.SetMusicVolume(ClientSettings.MusicVolume);
        Game.SoundSystem.SetSoundVolume(0);
        Game.SoundSystem.SetMusicVolume(0);
    }

    private static void ToggleSubPanel(PrefabPanel panel, PrefabPanel sibling1, PrefabPanel sibling2)
    {
        if (panel.Visible)
            panel.Hide();
        else if (sibling1.Visible || sibling2.Visible)
            // ReSharper disable once RedundantJumpStatement
            return;
        else if (panel is MacrosListControl macro)
            macro.SlideIn();
        else if (panel is SettingsControl settings)
            settings.SlideIn();
        else if (panel is FriendsListControl friends)
            friends.SlideIn();
    }

    private void HandleUserOptionToggled(SettingKey key, bool newValue)
    {
        var def = SettingDefinitions.ByKey(key);

        switch (def.Category)
        {
            case SettingCategory.ServerOption:
                Game.Connection.SendSetUserOption(def.UserOption!.Value, newValue);

                break;
            case SettingCategory.ServerAuthoritativeLocal:
                def.OnServerToggle?.Invoke(Game.Connection);

                break;
        }
    }

    //dropdowns go out as the same explicit Set, byte-valued; the server echoes the value in UserOptionsArgs and
    //HandleUserOptions applies it.
    private void HandleUserOptionChoiceSelected(SettingKey key, int index)
    {
        var def = SettingDefinitions.ByKey(key);

        if ((def.Category == SettingCategory.ServerOption) && (def.UserOption is { } option))
            Game.Connection.SendSetUserOption(option, (byte)index);
    }

    //First-run dialog Continue: save the picked mode and flip the configured flag through the Task 6
    //explicit-Set path; the server echoes the pair in UserOptionsArgs and HandleUserOptions applies them.
    private void SendChatFilterChoice(int index)
    {
        var mode = SettingDefinitions.ByKey(SettingKey.ChatFilterMode);
        var flag = SettingDefinitions.ByKey(SettingKey.HasConfiguredChatFilter);

        if (mode.UserOption is { } modeOption)
            Game.Connection.SendSetUserOption(modeOption, (byte)index);

        if (flag.UserOption is { } flagOption)
            Game.Connection.SendSetUserOption(flagOption, true);
    }
    #endregion
}
