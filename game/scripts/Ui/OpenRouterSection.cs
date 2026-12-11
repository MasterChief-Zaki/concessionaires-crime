using System;
using System.IO;
using System.Linq;
using System.Threading;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Settings;
using Concessionaire.Game.Core;
using Concessionaire.Llm;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The OpenRouter key in Options, in the panel's own type and rows: a crimson section heading, a
/// status line saying where the key comes from (shown only as an ellipsis and its last four
/// characters), "Remember on this computer" (Windows only, off by default), then Connect with
/// OpenRouter, Paste a key and Forget key. Connect opens the sign-in page in the browser and waits,
/// with Cancel, for up to five minutes; closing the panel cancels it too. Paste opens a hidden field
/// and Save key. Every failure is a translated line; the key is never shown or logged.
/// <para>
/// Debug builds only, for captures: <c>--openrouter=connect</c> starts Connect with a browser that
/// opens nothing (the sign-in waits, and no request is ever made); <c>--openrouter=paste</c> opens the
/// field; <c>--openrouter=paste:TEXT</c> saves TEXT as if pasted (with <c>--remember</c>, ticked): give it
/// only a made-up key, never a real one, as command lines show in process listings;
/// <c>--openrouter=forget</c> forgets the key.
/// </para>
/// </summary>
public partial class OpenRouterSection : VBoxContainer
{
    /// <summary>How long Connect waits for the browser before giving up.</summary>
    public static readonly TimeSpan ConnectWait = TimeSpan.FromMinutes(5);

    /// <summary>Longest key the field takes.</summary>
    public const int KeyLimit = 200;

    // The masked key is a left-to-right run inside Arabic (or any) text; see WithMask.
    private const char LeftToRightIsolate = '\u2066';
    private const char PopDirectionalIsolate = '\u2069';


    private Label _status = null!;
    private ToggleRow _remember = null!;
    private HFlowContainer _buttons = null!;
    private CardButton _connect = null!;
    private CardButton _cancel = null!;
    private CardButton _paste = null!;
    private CardButton _forget = null!;
    private Control _pasteRow = null!;
    private FieldRow _field = null!;
    private CardButton _save = null!;
    private CardButton _closePaste = null!;
    private Label _message = null!;
    private bool _messageIsError;
    private bool _rememberNext;
    private CancellationTokenSource? _connecting;
    private bool _debugBrowser;
    private bool _cancelledByPlayer;
    private bool _browserFailed;
    private LlmOptions? _keyOptions;
    private string? _shownLocale;

    public OpenRouterSection()
    {
        Name = "OpenRouterSection";
    }

    /// <summary>True while Connect waits for the browser.</summary>
    public bool IsConnecting => _connecting is not null;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 0);
        MouseFilter = MouseFilterEnum.Ignore;

        AddChild(Spacer(8));
        AddChild(Indent(new Label { Name = "Heading", Text = "ui.options.openrouter", ThemeTypeVariation = "SectionLabel", MouseFilter = MouseFilterEnum.Ignore }));
        AddChild(Spacer(6));
        _status = new Label
        {
            Name = "Status",
            ThemeTypeVariation = "OptionLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(Indent(_status));
        AddChild(Spacer(4));

        _remember = new ToggleRow(
            "ui.options.openrouter.remember",
            "ui.options.openrouter.remember_off",
            "ui.options.openrouter.remember_on",
            () => HasKeyOfOurOwn() ? (PlayerKeys.HasStoredKey ? 1 : 0) : (_rememberNext ? 1 : 0),
            SetRemember);
        AddChild(_remember);

        // While pasting, the field takes the buttons' place above them, and the buttons become Save and Cancel.
        _field = new FieldRow("ui.options.openrouter.field", KeyLimit) { Name = "KeyField" };
        var pasteRow = new VBoxContainer { Name = "PasteRow", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        pasteRow.AddThemeConstantOverride("separation", 0);
        pasteRow.AddChild(Spacer(6));
        pasteRow.AddChild(Indent(_field));
        _pasteRow = pasteRow;
        AddChild(pasteRow);

        // The buttons sit where the panel's own do (2 px in, the brush overhanging), and wrap to a second
        // line when a language's words are long.
        _buttons = new HFlowContainer { Name = "Buttons", MouseFilter = MouseFilterEnum.Ignore };
        _buttons.AddThemeConstantOverride("h_separation", 40);
        _buttons.AddThemeConstantOverride("v_separation", 6);
        var buttonsMargin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        buttonsMargin.AddThemeConstantOverride("margin_left", 2);
        buttonsMargin.AddThemeConstantOverride("margin_right", 2);
        buttonsMargin.AddChild(_buttons);
        _connect = Button("ui.options.openrouter.connect", Connect);
        _cancel = Button("ui.options.openrouter.cancel", CancelConnect);
        _paste = Button("ui.options.openrouter.paste", OpenPaste);
        _forget = Button("ui.options.openrouter.forget", Forget);
        _save = Button("ui.options.openrouter.save", Save);
        _closePaste = Button("ui.options.openrouter.cancel", ClosePaste);
        AddChild(Spacer(10));
        AddChild(buttonsMargin);

        _message = new Label
        {
            Name = "Message",
            ThemeTypeVariation = "OptionLabel",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Visible = false,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(Spacer(4));
        AddChild(Indent(_message));

        // The field is built by now (the row entered the tree above): the key is drawn as dots.
        _field.Field.Secret = true;
        _field.Field.TextSubmitted += _ => Save();

        PlayerKeys.Changed += Refresh;
        SettingsService.Instance.Changed += OnSettingsChanged;
        UiTheme.Changed += Recolour;
        VisibilityChanged += OnVisibilityChanged;
        Refresh();
        Recolour();

        if (OS.IsDebugBuild())
        {
            Callable.From(RunDebugArgument).CallDeferred();
        }
    }

    public override void _ExitTree()
    {
        CancelConnect();
        PlayerKeys.Changed -= Refresh;
        SettingsService.Instance.Changed -= OnSettingsChanged;
        UiTheme.Changed -= Recolour;
    }

    private static Control Spacer(float height) => new() { CustomMinimumSize = new Vector2(0, height), MouseFilter = MouseFilterEnum.Ignore };

    private static MarginContainer Indent(Control child)
    {
        var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_left", 22);
        margin.AddThemeConstantOverride("margin_right", 22);
        margin.AddChild(child);
        return margin;
    }

    /// <summary>
    /// The options whose environment variable names the player's key: llm.json's when it is OpenRouter's.
    /// Read once per refresh (a refresh follows a key or language change), not on every lookup.
    /// </summary>
    private LlmOptions KeyOptions() => _keyOptions ??= AgentModels.LoadOptions() is { IsOpenRouter: true } options
        ? options
        : new LlmOptions { Provider = LlmProvider.OpenRouter, BaseUrl = OpenRouterPreset.BaseUrl, ApiKeyEnv = OpenRouterPreset.ApiKeyEnv };

    private bool HasKeyOfOurOwn() => PlayerKeys.Resolve(KeyOptions()) is { Source: not KeySource.Environment };

    private CardButton Button(string key, Action pressed)
    {
        var button = new CardButton(key);
        button.Pressed += pressed;
        _buttons.AddChild(button);
        return button;
    }

    private void OnSettingsChanged(GameSettings settings)
    {
        // Only the language changes what this section says; a volume slider's every step does not.
        if (settings.Locale != _shownLocale)
        {
            Refresh();
        }
    }

    private void OnVisibilityChanged()
    {
        // The panel was put away: a sign-in still waiting stops.
        if (!IsVisibleInTree())
        {
            CancelConnect();
        }
    }

    /// <summary>Shows where the key comes from and the buttons that apply to it.</summary>
    private void Refresh()
    {
        if (!IsInstanceValid(_status))
        {
            return;
        }

        _shownLocale = SettingsService.Instance.Current.Locale;
        _keyOptions = null;
        var key = PlayerKeys.Resolve(KeyOptions());

        // llm.json names another provider: no OpenRouter key is used, so there is nothing to connect.
        var otherProvider = AgentModels.ConfigUsesAnotherProvider();
        _status.Text = key switch
        {
            _ when otherProvider => Tr("ui.options.openrouter.status_other"),
            null => Tr("ui.options.openrouter.status_none"),
            { Source: KeySource.Environment } => Tr("ui.options.openrouter.status_env"),
            { Source: KeySource.Stored } stored => WithMask("ui.options.openrouter.status_saved", stored),
            _ => WithMask("ui.options.openrouter.status_session", key),
        };

        var fromEnvironment = key is { Source: KeySource.Environment };
        var connecting = IsConnecting;
        if (fromEnvironment || connecting || otherProvider)
        {
            _pasteRow.Visible = false;
        }

        var pasting = _pasteRow.Visible;
        var idle = !fromEnvironment && !connecting && !pasting && !otherProvider;

        // While pasting, the field's own prompt says what this is; the card stays within the screen.
        _status.GetParent<Control>().Visible = !pasting;
        _remember.Visible = PlayerKeys.CanRemember && !fromEnvironment && !otherProvider;
        _remember.Refresh();
        _connect.Visible = idle;
        _cancel.Visible = connecting;
        _paste.Visible = idle;
        // A saved key can be forgotten even while the environment's key is the one in use.
        _forget.Visible = !connecting && !pasting && ((key is not null && !fromEnvironment) || PlayerKeys.HasStoredKey);
        _save.Visible = pasting;
        _closePaste.Visible = pasting;

        if (_message.Visible)
        {
            _message.Text = Tr(_message.GetMeta("key", string.Empty).AsString());
        }

        KeepFocus();
    }

    /// <summary>
    /// The status with the masked key, "…" and its last four characters, as a left-to-right run in
    /// U+2066 … U+2069. Godot's label shaping drops those controls (and marks), so in a right-to-left
    /// language the ellipsis would land on the key's right; there it is written after the four
    /// characters, which the bidirectional algorithm then draws on their left, as in English.
    /// </summary>
    private string WithMask(string translationKey, ResolvedKey key)
    {
        var masked = ApiKeyStore.Mask(key.Value);
        if (SettingsService.Instance.CurrentLocale.IsRightToLeft && masked.Length > 1)
        {
            masked = masked[1..] + masked[0];
        }

        return Tr(translationKey).Replace("{0}", $"{LeftToRightIsolate}{masked}{PopDirectionalIsolate}", StringComparison.Ordinal);
    }

    /// <summary>A button that held focus and is now hidden hands it to one still shown.</summary>
    private void KeepFocus()
    {
        if (GetViewport()?.GuiGetFocusOwner() is not { } owner || owner.IsVisibleInTree() || !IsAncestorOf(owner))
        {
            return;
        }

        Control? next = new Control[] { _cancel, _connect, _paste, _save, _remember, _forget }.FirstOrDefault(c => c.IsVisibleInTree());
        next?.GrabFocus();
    }

    private void ShowMessage(string? key, bool error)
    {
        _messageIsError = error;
        _message.Visible = key is not null;
        _message.SetMeta("key", key ?? string.Empty);
        _message.Text = key is null ? string.Empty : Tr(key);
        Recolour();
    }

    private void Recolour()
    {
        var ink = UiTheme.Palette("ink");
        _status.AddThemeColorOverride("font_color", ink with { A = 0.78f });
        _message.AddThemeColorOverride("font_color", _messageIsError ? UiTheme.Palette("accent") : ink with { A = 0.78f });
    }

    private void SetRemember(int on)
    {
        var remember = on == 1;
        if (!HasKeyOfOurOwn())
        {
            // No key yet: the choice applies to the next one pasted or issued.
            _rememberNext = remember;
            _remember.Refresh();
            return;
        }

        try
        {
            PlayerKeys.SetRemember(remember);
            ShowMessage(null, false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            GD.PushWarning($"[openrouter] the key file could not be {(remember ? "written" : "deleted")}: {exception.GetType().Name}");
            ShowMessage("ui.options.openrouter.save_failed", true);
        }
    }

    private bool RememberChoice() => PlayerKeys.CanRemember && (HasKeyOfOurOwn() ? PlayerKeys.HasStoredKey : _rememberNext);

    private void OpenPaste()
    {
        ShowMessage(null, false);
        _pasteRow.Visible = true;
        _field.Field.Clear();
        Refresh();
        _field.Field.GrabFocus();
    }

    private void ClosePaste()
    {
        _field.Field.Clear();
        _pasteRow.Visible = false;
        Refresh();
        _paste.GrabFocus();
    }

    private void Save()
    {
        var text = _field.Field.Text;
        _field.Field.Clear();
        if (string.IsNullOrWhiteSpace(text))
        {
            ShowMessage("ui.options.openrouter.empty", true);
            _field.Field.GrabFocus();
            return;
        }

        if (!Use(text, RememberChoice(), "pasted"))
        {
            _field.Field.GrabFocus();
            return;
        }

        _pasteRow.Visible = false;
        Refresh();
        _paste.GrabFocus();
    }

    /// <summary>Takes a key (pasted or issued); false, with a translated line, when it is not one or cannot be kept.</summary>
    private bool Use(string key, bool remember, string how)
    {
        var (inUse, error) = Apply(key, remember, how);
        ShowMessage(error, error is not null);
        return inUse;
    }

    /// <summary>
    /// Hands the key to <see cref="PlayerKeys"/>, touching no control (the panel may be gone). Returns
    /// whether the key is now in use and the translated line for a failure: never the exception's own
    /// text, and never the key.
    /// </summary>
    private static (bool InUse, string? Error) Apply(string key, bool remember, string how)
    {
        try
        {
            PlayerKeys.Use(key, remember);
            GD.Print($"[openrouter] {how} key in use{(remember ? ", saved on this computer" : ", for this session")}");
            return (true, null);
        }
        catch (FormatException)
        {
            return (false, "ui.options.openrouter.invalid");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            GD.PushWarning($"[openrouter] the key file could not be written: {exception.GetType().Name}");
            return (true, "ui.options.openrouter.save_failed");
        }
    }

    private void Forget()
    {
        try
        {
            PlayerKeys.Forget();
            GD.Print("[openrouter] key forgotten");
            ShowMessage(null, false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[openrouter] the key file could not be deleted: {exception.GetType().Name}");
            ShowMessage("ui.options.openrouter.save_failed", true);
        }

        _paste.GrabFocus();
    }

    private async void Connect()
    {
        if (_connecting is not null)
        {
            return;
        }

        var cancel = _connecting = new CancellationTokenSource();
        cancel.CancelAfter(ConnectWait);
        _browserFailed = false;
        _pasteRow.Visible = false;
        ShowMessage("ui.options.openrouter.waiting", false);
        Refresh();
        _cancel.GrabFocus();
        GD.Print("[openrouter] waiting for the browser sign-in");

        string? failure = null;
        ResolvedKey? key = null;
        try
        {
            // The browser opens here, on the main thread; the wait and the exchange run off it.
            key = await OpenRouterOAuth.ConnectAsync(AgentModels.SharedHttp, OpenBrowser, cancel.Token);
        }
        catch (OperationCanceledException)
        {
            // Cancelled by the player or the panel closing: back to idle. The five minutes running out: say so.
            failure = _cancelledByPlayer ? null : ModelFailureText.SignInTimedOut;
        }
        catch (ChatModelException exception)
        {
            var browserFailed = exception.Kind == ChatErrorKind.Network && _browserFailed;
            GD.Print($"[openrouter] sign-in failed: {exception.Kind}{(browserFailed ? " (no browser)" : string.Empty)}");
            failure = ModelFailureText.SignInKeyFor(exception.Kind, browserFailed);
        }
        finally
        {
            if (_connecting == cancel)
            {
                _connecting = null;
            }

            _cancelledByPlayer = false;
            cancel.Dispose();
        }

        // An issued key is kept even when the panel closed while it arrived. Remember is read now, not when
        // Connect was pressed: the player may have changed it while waiting.
        var inUse = false;
        if (key is not null)
        {
            (inUse, failure) = Apply(key.Value, RememberChoice(), "issued");
        }

        if (!IsInstanceValid(this) || !IsInsideTree())
        {
            return;
        }

        if (inUse)
        {
            ShowMessage(failure, failure is not null);
            _connect.GrabFocus();
            Refresh();
            return;
        }

        ShowMessage(failure, failure is not null);
        Refresh();
        if (_connect.Visible)
        {
            _connect.GrabFocus();
        }
    }

    private void CancelConnect()
    {
        if (_connecting is { } connecting)
        {
            _cancelledByPlayer = true;
            connecting.Cancel();
        }
    }

    private void OpenBrowser(Uri page)
    {
        if (_debugBrowser)
        {
            // TEST TOOL: a browser that opens nothing, so the waiting state can be seen with no sign-in.
            GD.Print("[openrouter] test browser: the sign-in page is not opened");
            return;
        }

        var error = OS.ShellOpen(page.AbsoluteUri);
        if (error != Error.Ok)
        {
            // Said here, where it is known, rather than read back from the exception's type.
            _browserFailed = true;
            throw new InvalidOperationException($"The browser could not be opened ({error}).");
        }
    }

    /// <summary>
    /// TEST TOOL (debug builds only): <c>--openrouter=connect|paste|paste:TEXT|forget</c>, see the class summary.
    /// <c>paste:TEXT</c> takes a made-up key for captures and must never be given a real key: the command
    /// line, key included, shows in process listings and shell history.
    /// </summary>
    private void RunDebugArgument()
    {
        const string prefix = "--openrouter=";
        var args = OS.GetCmdlineUserArgs();
        if (args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal)) is not { } arg)
        {
            return;
        }

        var value = arg[prefix.Length..];
        if (args.Contains("--remember"))
        {
            _rememberNext = true;
        }

        if (value == "connect")
        {
            _debugBrowser = true;
            Connect();
        }
        else if (value == "paste")
        {
            OpenPaste();
        }
        else if (value.StartsWith("paste:", StringComparison.Ordinal))
        {
            OpenPaste();
            _field.Field.Text = value["paste:".Length..];
            Save();
        }
        else if (value == "forget")
        {
            Forget();
        }
    }
}
