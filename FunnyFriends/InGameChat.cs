using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Platform;

namespace FunnyFriends;

public struct FunnyChatMessage : INetMessage, IPacketSerializable
{
    public string text;

    public bool ShouldBroadcast => true;

    public NetTransferMode Mode => NetTransferMode.Reliable;

    public LogLevel LogLevel => LogLevel.VeryDebug;

    public bool ShouldBuffer => true;

    public void Serialize(PacketWriter writer)
    {
        writer.WriteString(text ?? string.Empty);
    }

    public void Deserialize(PacketReader reader)
    {
        text = reader.ReadString();
    }
}

[HarmonyPatch(typeof(NRun), nameof(NRun._Ready))]
internal static class InGameChatAttachPatch
{
    private static void Postfix(NRun __instance)
    {
        InGameChat.Attach(__instance);
    }
}

[HarmonyPatch(typeof(NRun), nameof(NRun._Process))]
internal static class InGameChatProcessPatch
{
    private static void Postfix(NRun __instance, double delta)
    {
        InGameChat.Update(__instance, delta);
    }
}

[HarmonyPatch(typeof(NGame), nameof(NGame._Input))]
internal static class InGameChatInputPatch
{
    private static bool Prefix(NGame __instance, InputEvent inputEvent)
    {
        return !InGameChat.HandleInput(__instance, inputEvent);
    }
}

// Note: FunnyFriends.csproj does not run Godot.SourceGenerators, so we do NOT subclass Node
// and override _Ready/_Input/_Process (Godot 4 won't dispatch them). We drive a plain CanvasLayer
// from Harmony hooks on NRun and NGame plus native C# Godot events.
internal sealed class InGameChat
{
    private sealed class ChatEntry
    {
        public required Control Row { get; init; }
        public double Remaining { get; set; }
    }

    private const int MaxMessages = 50;
    private const int MaxMessageLength = 200;
    private const double MessageLifetimeSeconds = 8.0;
    private const double FadeDurationSeconds = 1.5;

    private const float ChatLeft = 24f;
    private const float ChatWidth = 440f;
    private const float InputBottomOffset = -120f;
    private const float InputHeight = 34f;
    private const float MessagesGap = 6f;
    private const float MessagesAreaHeight = 280f;

    private static readonly StyleBoxEmpty EmptyScrollStyle = new();
    private static readonly StyleBoxFlat OpenScrollStyle = new()
    {
        BgColor = new Color(0.03f, 0.03f, 0.05f, 0.42f),
        CornerRadiusTopLeft = 4,
        CornerRadiusTopRight = 4,
        CornerRadiusBottomLeft = 4,
        CornerRadiusBottomRight = 4,
        ContentMarginLeft = 4,
        ContentMarginRight = 4,
        ContentMarginTop = 4,
        ContentMarginBottom = 4
    };

    private static InGameChat? _active;

    private readonly NRun _run;
    private readonly CanvasLayer _layer;
    private readonly ScrollContainer _scroll;
    private readonly VBoxContainer _messagesBox;
    private readonly LineEdit _input;
    private readonly List<ChatEntry> _entries = [];
    private readonly Dictionary<ulong, NSpeechBubbleVfx> _speechBubbles = [];
    private INetGameService? _netService;
    private bool _isTyping;
    private bool _disposed;
    private int _pendingScrollFrames;

    public static void Attach(NRun run)
    {
        if (run.HasNode("FunnyFriendsChatOverlay"))
            return;

        _active?.Detach();
        _active = new InGameChat(run);
    }

    public static void Update(NRun run, double delta)
    {
        if (_active != null && ReferenceEquals(_active._run, run))
            _active.ProcessFrame(delta);
    }

    public static bool HandleInput(NGame game, InputEvent @event)
    {
        if (_active == null || _active._disposed || !GodotObject.IsInstanceValid(_active._layer))
            return false;

        return _active.OnInput(game.GetViewport(), @event);
    }

    private InGameChat(NRun run)
    {
        _run = run;
        _layer = new CanvasLayer
        {
            Name = "FunnyFriendsChatOverlay",
            Layer = 90
        };

        var root = new Control
        {
            Name = "ChatRoot",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _layer.AddChild(root);

        _scroll = new ScrollContainer
        {
            Name = "MessagesScroll",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.ShowNever,
            FollowFocus = false,
            AnchorLeft = 0f,
            AnchorRight = 0f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = ChatLeft,
            OffsetRight = ChatLeft + ChatWidth,
            OffsetTop = InputBottomOffset - InputHeight - MessagesGap - MessagesAreaHeight,
            OffsetBottom = InputBottomOffset - InputHeight - MessagesGap
        };
        _scroll.AddThemeStyleboxOverride("panel", EmptyScrollStyle);
        root.AddChild(_scroll);

        _messagesBox = new VBoxContainer
        {
            Name = "Messages",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.End
        };
        _messagesBox.AddThemeConstantOverride("separation", 3);
        _scroll.AddChild(_messagesBox);

        _input = new LineEdit
        {
            Name = "ChatInput",
            Visible = false,
            MaxLength = MaxMessageLength,
            PlaceholderText = "输入消息，回车发送，Esc 取消",
            AnchorLeft = 0f,
            AnchorRight = 0f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = ChatLeft,
            OffsetRight = ChatLeft + ChatWidth,
            OffsetTop = InputBottomOffset - InputHeight,
            OffsetBottom = InputBottomOffset,
            CustomMinimumSize = new Vector2(ChatWidth, InputHeight)
        };
        var inputStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.06f, 0.08f, 0.88f),
            BorderColor = new Color(0.85f, 0.72f, 0.42f, 0.85f),
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 4,
            ContentMarginBottom = 4
        };
        _input.AddThemeStyleboxOverride("normal", inputStyle);
        _input.AddThemeStyleboxOverride("focus", inputStyle);
        _input.AddThemeFontSizeOverride("font_size", 16);
        _input.TextSubmitted += OnTextSubmitted;
        root.AddChild(_input);

        _layer.TreeExiting += Detach;
        run.AddChild(_layer);

        _netService = RunManager.Instance?.NetService;
        if (_netService != null)
            _netService.RegisterMessageHandler<FunnyChatMessage>(OnChatMessageReceived);

        Main.Log.Info($"InGameChat attached (netType={_netService?.Type}, netId={_netService?.NetId})");
    }

    private void Detach()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_netService != null)
        {
            _netService.UnregisterMessageHandler<FunnyChatMessage>(OnChatMessageReceived);
            _netService = null;
        }
        _speechBubbles.Clear();
        if (ReferenceEquals(_active, this))
            _active = null;
    }

    private bool OnInput(Viewport? viewport, InputEvent @event)
    {
        if (_isTyping)
        {
            if (@event is InputEventKey { Pressed: true, Echo: false } key)
            {
                if (key.Keycode == Key.Escape)
                {
                    CloseInput();
                    viewport?.SetInputAsHandled();
                    return true;
                }
                if (key.Keycode is Key.Enter or Key.KpEnter && !_input.HasFocus())
                {
                    _input.CallDeferred(Control.MethodName.GrabFocus);
                    viewport?.SetInputAsHandled();
                    return true;
                }
            }
            else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mouse)
            {
                // Allow clicking/dragging the scrollbar or message list without closing the chat.
                if (!_input.GetGlobalRect().HasPoint(mouse.Position)
                    && !_scroll.GetGlobalRect().HasPoint(mouse.Position))
                {
                    CloseInput();
                }
            }
            return false;
        }

        if (@event is InputEventKey { Pressed: true, Echo: false } openKey
            && openKey.Keycode is Key.Enter or Key.KpEnter)
        {
            var focused = viewport?.GuiGetFocusOwner();
            if (focused is LineEdit or TextEdit)
                return false;

            OpenInput();
            viewport?.SetInputAsHandled();
            return true;
        }

        return false;
    }

    private void ProcessFrame(double delta)
    {
        if (_disposed)
            return;

        if (_pendingScrollFrames > 0)
        {
            _pendingScrollFrames--;
            var vScroll = _scroll.GetVScrollBar();
            if (GodotObject.IsInstanceValid(vScroll))
                _scroll.ScrollVertical = (int)Math.Ceiling(vScroll.MaxValue);
        }

        if (_isTyping)
            return;

        foreach (var entry in _entries)
        {
            if (entry.Remaining <= 0)
                continue;

            entry.Remaining = Math.Max(0, entry.Remaining - delta);
            if (!GodotObject.IsInstanceValid(entry.Row))
                continue;

            if (entry.Remaining <= 0)
            {
                entry.Row.Visible = false;
            }
            else
            {
                float alpha = entry.Remaining < FadeDurationSeconds
                    ? (float)(entry.Remaining / FadeDurationSeconds)
                    : 1f;
                entry.Row.Modulate = new Color(1f, 1f, 1f, alpha);
            }
        }
    }

    private void OpenInput()
    {
        _isTyping = true;
        _input.Visible = true;
        _input.CallDeferred(Control.MethodName.GrabFocus);

        _scroll.VerticalScrollMode = ScrollContainer.ScrollMode.Auto;
        _scroll.MouseFilter = Control.MouseFilterEnum.Stop;
        _scroll.AddThemeStyleboxOverride("panel", OpenScrollStyle);
        _messagesBox.MouseFilter = Control.MouseFilterEnum.Ignore;

        foreach (var entry in _entries)
        {
            if (GodotObject.IsInstanceValid(entry.Row))
            {
                entry.Row.Visible = true;
                entry.Row.Modulate = Colors.White;
            }
        }
        _pendingScrollFrames = 2;
    }

    private void CloseInput()
    {
        if (!_isTyping && !_input.Visible)
            return;

        _isTyping = false;
        _input.Text = string.Empty;
        _input.Visible = false;
        if (_input.HasFocus())
            _input.ReleaseFocus();

        _scroll.VerticalScrollMode = ScrollContainer.ScrollMode.ShowNever;
        _scroll.MouseFilter = Control.MouseFilterEnum.Ignore;
        _scroll.AddThemeStyleboxOverride("panel", EmptyScrollStyle);

        foreach (var entry in _entries)
        {
            if (!GodotObject.IsInstanceValid(entry.Row))
                continue;

            if (entry.Remaining <= 0)
            {
                entry.Row.Visible = false;
            }
            else
            {
                entry.Row.Visible = true;
                float alpha = entry.Remaining < FadeDurationSeconds
                    ? (float)(entry.Remaining / FadeDurationSeconds)
                    : 1f;
                entry.Row.Modulate = new Color(1f, 1f, 1f, alpha);
            }
        }
        _pendingScrollFrames = 2;
    }

    private void OnTextSubmitted(string rawText)
    {
        string text = SanitizeText(rawText);
        CloseInput();
        if (text.Length == 0)
            return;

        ulong localId = _netService?.NetId ?? 0;
        AddMessage(GetDisplayName(localId), text);
        ShowSpeechBubble(localId, text);

        if (_netService is { IsConnected: true } && _netService.Type != NetGameType.Singleplayer)
            _netService.SendMessage(new FunnyChatMessage { text = text });
    }

    private void OnChatMessageReceived(FunnyChatMessage message, ulong senderId)
    {
        string text = SanitizeText(message.text);
        if (text.Length == 0)
            return;

        AddMessage(GetDisplayName(senderId), text);
        ShowSpeechBubble(senderId, text);
    }

    private void AddMessage(string sender, string text)
    {
        var panel = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.Fill
        };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.05f, 0.07f, 0.65f),
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 3,
            ContentMarginBottom = 3
        });

        var label = new Label
        {
            Text = $"{sender}: {text}",
            AutowrapMode = TextServer.AutowrapMode.Arbitrary,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", 16);
        label.AddThemeColorOverride("font_color", Colors.White);
        panel.AddChild(label);

        _messagesBox.AddChild(panel);
        _entries.Add(new ChatEntry { Row = panel, Remaining = MessageLifetimeSeconds });

        while (_entries.Count > MaxMessages)
        {
            var oldest = _entries[0].Row;
            _entries.RemoveAt(0);
            if (GodotObject.IsInstanceValid(oldest))
                oldest.QueueFree();
        }

        // Keep view pinned to newest message when closed or already near bottom while open.
        if (!_isTyping || IsNearBottom())
            _pendingScrollFrames = 2;
    }

    private bool IsNearBottom()
    {
        var vScroll = _scroll.GetVScrollBar();
        if (!GodotObject.IsInstanceValid(vScroll))
            return true;

        return vScroll.Value + vScroll.Page >= vScroll.MaxValue - 48.0;
    }

    private void ShowSpeechBubble(ulong senderId, string text)
    {
        var combatRoom = NCombatRoom.Instance;
        if (combatRoom == null || !GodotObject.IsInstanceValid(combatRoom))
            return;

        var players = RunManager.Instance?.DebugOnlyGetState()?.Players;
        if (players == null || players.Count == 0)
            return;

        Player? speaker = (_netService == null || _netService.Type == NetGameType.Singleplayer)
            ? players[0]
            : players.FirstOrDefault(p => p.NetId == senderId);
        if (speaker?.Creature == null)
            return;

        if (_speechBubbles.TryGetValue(speaker.NetId, out var previous)
            && GodotObject.IsInstanceValid(previous))
        {
            previous.QueueFreeSafely();
        }

        double duration = Math.Clamp(1.8 + text.Length * 0.08, 2.0, 5.0);
        var bubble = NSpeechBubbleVfx.Create(
            text.EscapeBbcodeTags(),
            speaker.Creature,
            duration,
            speaker.Character.SpeechBubbleColor);
        if (bubble == null)
            return;

        combatRoom.CombatVfxContainer.AddChildSafely(bubble);
        _speechBubbles[speaker.NetId] = bubble;
    }

    private string GetDisplayName(ulong netId)
    {
        if (_netService == null || _netService.Type == NetGameType.Singleplayer)
            return "你";

        try
        {
            string name = PlatformUtil.GetPlayerNameRaw(_netService.Platform, netId);
            if (!string.IsNullOrWhiteSpace(name))
                return name;
        }
        catch
        {
            // Fallback below if platform lookup fails.
        }

        return netId == _netService.NetId ? "你" : $"玩家{netId}";
    }

    private static string SanitizeText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        string singleLine = raw.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return singleLine.Length > MaxMessageLength
            ? singleLine[..MaxMessageLength]
            : singleLine;
    }
}
