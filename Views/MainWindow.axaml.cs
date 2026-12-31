using System;
using System.Linq;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Diagnostics;

using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using System.Threading;
using System.Threading.Tasks;
using System.IO;
using System.Collections.Specialized;

using Zer0Talk.Models;
using Models = Zer0Talk.Models;
using Zer0Talk.Services;
using Zer0Talk.Utilities;
using Zer0Talk.ViewModels;
using Zer0Talk.Views.Controls;

using RelayCommand = Zer0Talk.ViewModels.RelayCommand;


namespace Zer0Talk.Views;

public partial class MainWindow : Window, INotifyPropertyChanged, IDisposable
{
    // Commands exposed for XAML bindings (avoid XAML Click handler errors)
    public System.Windows.Input.ICommand OpenProfileSettingsCommand { get; }
    public System.Windows.Input.ICommand CopyUidCommand { get; }
    public System.Windows.Input.ICommand SetStatusOnlineCommand { get; }
    public System.Windows.Input.ICommand SetStatusAwayCommand { get; }
    public System.Windows.Input.ICommand SetStatusDndCommand { get; }
    public System.Windows.Input.ICommand SetStatusOfflineCommand { get; }
    public System.Windows.Input.ICommand StatusDurationCommand { get; }
    private const double ChatInputDefaultMinHeight = 56d;
    private const double ChatInputDefaultMaxHeight = 200d;
    private const double CompactContactsColumnWidth = 248d;
    private const double CompactWindowWidth = 312d;
    private const double CompactWindowMinHeight = 460d;
    // Geometry is persisted via lightweight LayoutCache sidecar JSON, not settings.p2e.
    // [LAYOUT] Remember last non-nav width of the left panel (contacts area) within the session
    private double? _leftPanelLastWidth;
    // [LAYOUT] Capture original MinWidth of the left panel container to restore after expand
    private double? _leftPanelOriginalMinWidth;
#if DEBUG
    // DEBUG controls and flags
    private ToggleSwitch? _toggleVerified;
    private ToggleSwitch? _toggleTrusted;
    private bool _updatingToggles;
    private bool _syncingDebugSwitches;
#endif
    // Settings overlay
    private ViewModels.SettingsViewModel? _settingsVm;
    private ViewModels.SettingsViewModel SettingsProxy
    {
        get
        {
            if (_settingsVm == null)
            {
                _settingsVm = new ViewModels.SettingsViewModel();
            }

            return _settingsVm;
        }
    }
    private readonly Dictionary<string, CompactConversationWindow> _compactConversationWindows = new(StringComparer.OrdinalIgnoreCase);
    private WindowLayoutAutosave? _layoutAutosave;
    private Window? _debugToolbarWindow;
    // Regression toast
    private CancellationTokenSource? _rgToastCts;
    private Window? _inviteToastWindow;
    private Border? _inviteToastBorder;
    private TextBlock? _inviteToastTitle;
    private TextBlock? _inviteToastBody;
    private Button? _inviteToastViewBtn;
    private Button? _inviteToastDismissBtn;
    private bool _inviteToastEventsHooked;
    // Verification popup state
    private Window? _verifyReqPopup;
    private string? _verifyReqUid;
    // Theme Editor window state
    private ThemeEditorWindow? _themeEditorWindow;
    // Notification bell flashing
    private Avalonia.Threading.DispatcherTimer? _bellFlashTimer;
    private Avalonia.Threading.DispatcherTimer? _bellFlashStopTimer;
    private int _lastNotificationCount;
    private bool _isBellFlashing;
    private Action? _updateTagNoticesChangedHandler;
    private Action? _updateTagLanguageChangedHandler;
    private bool _simulatedUpdateBadgeVisible;
    private EventHandler? _themeAppliedHandler;
    private bool _titleVisualBaselineCaptured;
    private double _titleIconBaseWidth;
    private double _titleIconBaseHeight;
    private double _titleTextBaseSize;
    private double _minButtonBaseWidth;
    private double _minButtonBaseHeight;
    private double _maxButtonBaseWidth;
    private double _maxButtonBaseHeight;
    private double _closeButtonBaseWidth;
    private double _closeButtonBaseHeight;
    private Guid? _lastAutoScrolledSearchMessageId;
    private Guid? _pendingChatMessageJumpId;
    private Control? _lastReactionPickerAnchor;

    public MainWindow()
    {
        InitializeComponent();
        _layoutAutosave = new WindowLayoutAutosave(this, GetMainWindowLayoutCacheKey);
        this.PositionChanged += (_, __) => _layoutAutosave?.ScheduleSave();
        try { UpdateMaximizeRestoreButtonVisual(); } catch { }
#if DEBUG
        // Show/hide Logs button based on logging enabled state (initial load)
        try
        {
            var logsButton = this.FindControl<Button>("LogsButton");
            if (logsButton != null)
            {
                logsButton.IsVisible = Zer0Talk.Utilities.LoggingPaths.Enabled;
            }
        }
        catch { }
#endif
        // Notification drop panel: attach popup placement to bell button after layout.
        try
        {
            UpdateNotificationBellPlacement();
            UpdatePowerButtonPlacement();
            var popup = this.FindControl<Popup>("NotificationDropPopup");
        }
        catch { }
        try
        {
            _updateTagNoticesChangedHandler = () =>
            {
                try { Dispatcher.UIThread.Post(RefreshUpdateTagUi, DispatcherPriority.Background); } catch { }
            };
            AppServices.Notifications.NoticesChanged += _updateTagNoticesChangedHandler;

            _updateTagLanguageChangedHandler = () =>
            {
                try { Dispatcher.UIThread.Post(RefreshUpdateTagUi, DispatcherPriority.Background); } catch { }
            };
            AppServices.Localization.LanguageChanged += _updateTagLanguageChangedHandler;
        }
        catch { }
        // Initialize trackers that depend on 'this'
        try
        {
            _focusFlip = new FlipFlopTracker(this, "[Flicker][FocusFlip]", 180, "Got", "Lost");
            _visibleFlip = new FlipFlopTracker(this, "[Flicker][VisibleFlip]", 160, "Show", "Hide");
        }
        catch { }
        // Global focus/pointer diagnostics to UI.log (fine-grained focus change tracing)
        try
        {
            this.AddHandler(InputElement.GotFocusEvent, OnAnyGotFocus, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            this.AddHandler(InputElement.LostFocusEvent, OnAnyLostFocus, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            this.AddHandler(InputElement.PointerEnteredEvent, OnAnyPointerEnter, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            this.AddHandler(InputElement.PointerExitedEvent, OnAnyPointerLeave, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            this.AddHandler(Control.ContextRequestedEvent, OnAnyContextRequested, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            this.AddHandler(InputElement.PointerPressedEvent, OnAnyPointerPressed, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            this.AddHandler(InputElement.PointerReleasedEvent, OnAnyPointerReleased, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            this.AddHandler(InputElement.PointerWheelChangedEvent, OnAnyPointerWheel, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            this.AddHandler(InputElement.KeyDownEvent, OnAnyKeyDown, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            this.AddHandler(InputElement.KeyUpEvent, OnAnyKeyUp, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            this.AddHandler(InputElement.TextInputEvent, OnAnyTextInput, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        }
        catch { }
        try
        {
            this.Opened += (_, __) => AttachFlickerWatchers();
            this.Opened += (_, __) => InitializeMessageInputSizing();
            this.Opened += (_, __) => InitializeNotificationBellFlash();
            this.Activated += (_, __) =>
            {
                WriteUiCategory("[Window]", "Activated");
                _ = FlushSelectedConversationReadStateAfterActivationAsync();
            };
            this.Deactivated += (_, __) => WriteUiCategory("[Window]", "Deactivated");
        }
        catch { }
        try
        {
            _themeAppliedHandler = (_, __) =>
            {
                try
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        try { UpdateRightPanelHeaderAndControls(); } catch { }
                        try { RenderInvitesPanel(); } catch { }
                        try { RenderMessagesPanel(); } catch { }
                        try { RenderAlertsPanel(); } catch { }
                    }, DispatcherPriority.Background);
                }
                catch { }
            };
            ThemeEngine.ThemeApplied += _themeAppliedHandler;
        }
        catch { }
    // Regression Guard: ensure window stays resizable even if future style/theme sets it off
    try { if (!CanResize) { CanResize = true; InteractionLogger.Log("[RegressionGuard] MainWindow.CanResize was false at init; corrected to true."); } } catch { }
    // Additional guard: ensure system decorations/border remain so user can resize
    try { if (SystemDecorations == SystemDecorations.None) { SystemDecorations = SystemDecorations.BorderOnly; InteractionLogger.Log("[RegressionGuard] SystemDecorations restored to BorderOnly."); } } catch { }
        // Initialize commands
        OpenProfileSettingsCommand = new RelayCommand(_ => ShowSettingsOverlay("Profile"));
        CopyUidCommand = new RelayCommand(_ =>
        {
            try { CopyUid_Click(this, new RoutedEventArgs()); } catch { }
        });
        SetStatusOnlineCommand = new RelayCommand(_ =>
        {
            // Online should apply immediately and cancel any timers
            _presenceCts?.Cancel();
            _presenceRestoreTarget = null;
            SetPresence(true, false, false, false);
            try { InteractionLogger.Log("[AvatarMenu] Online applied with no timer"); } catch { }
        });
        SetStatusAwayCommand = new RelayCommand(_ =>
        {
            // Manual change should cancel any pending auto-restore timer
            _presenceCts?.Cancel();
            _presenceRestoreTarget = null;
            SetPresence(false, true, false, false);
            try { InteractionLogger.Log("[AvatarMenu] Idle applied (manual); timers canceled"); } catch { }
        });
        SetStatusDndCommand = new RelayCommand(_ =>
        {
            _presenceCts?.Cancel();
            _presenceRestoreTarget = null;
            SetPresence(false, false, true, false);
            try { InteractionLogger.Log("[AvatarMenu] Do Not Disturb applied (manual); timers canceled"); } catch { }
        });
        SetStatusOfflineCommand = new RelayCommand(_ =>
        {
            _presenceCts?.Cancel();
            _presenceRestoreTarget = null;
            SetPresence(false, false, false, true);
            try { InteractionLogger.Log("[AvatarMenu] Invisible applied (manual); timers canceled"); } catch { }
        });
        StatusDurationCommand = new RelayCommand(p =>
        {
            try
            {
                var s = p as string;
                if (string.IsNullOrWhiteSpace(s)) return;
                var parts = s.Split('|');
                if (parts.Length != 2) return;
                var statusStr = parts[0].Trim();
                var durStr = parts[1].Trim();
                var status = statusStr switch
                {
                    "Online" => Models.PresenceStatus.Online,
                    "Idle" => Models.PresenceStatus.Idle,
                    "Do Not Disturb" => Models.PresenceStatus.DoNotDisturb,
                    "Invisible" => Models.PresenceStatus.Invisible,
                    _ => Models.PresenceStatus.Online
                };
                // If Online slips through, apply immediately and ignore timing
                if (status == Models.PresenceStatus.Online)
                {
                    _presenceCts?.Cancel();
                    _presenceRestoreTarget = null;
                    ApplyPresence(status);
                    try { InteractionLogger.Log("[AvatarMenu] Online selected via duration path; timers ignored"); } catch { }
                    return;
                }
                ApplyPresence(status);
                if (durStr.Equals("Forever", StringComparison.OrdinalIgnoreCase))
                {
                    _presenceCts?.Cancel();
                    _presenceRestoreTarget = null;
                    try { InteractionLogger.Log($"[AvatarMenu] Presence {status} for Forever"); } catch { }
                    return;
                }
                if (!TimeSpan.TryParse(durStr, out var duration)) return;
                _presenceCts?.Cancel();
                _presenceCts = new System.Threading.CancellationTokenSource();
                var token = _presenceCts.Token;
                _presenceRestoreTarget = Models.PresenceStatus.Online;
                try { InteractionLogger.Log($"[AvatarMenu] Presence {status} for {duration}"); } catch { }
                _ = System.Threading.Tasks.Task.Run(async () =>
                {
                    try
                    {
                        await System.Threading.Tasks.Task.Delay(duration, token);
                        if (!token.IsCancellationRequested && _presenceRestoreTarget is Models.PresenceStatus target)
                        {
                            await Dispatcher.UIThread.InvokeAsync(() => ApplyPresence(target));
                            try { InteractionLogger.Log($"[AvatarMenu] Presence auto-restored to {target}"); } catch { }
                        }
                    }
                    catch { }
                }, token);
            }
            catch { }
        });
        // Trace restoration intent for audit
        try { Zer0Talk.Utilities.ErrorLogger.LogException(new InvalidOperationException("[Restore] MainWindow: applying LKG layout/selection defaults"), source: "Restore.MainWindow"); } catch { }
        try { WriteSettingsLog("[Restore] MainWindow: applying LKG layout/selection defaults"); } catch { }
        try { Zer0Talk.Utilities.ErrorLogger.LogException(new InvalidOperationException("[Theme] Restore: disable Windows11 focus adorner for Contacts (no template override)"), source: "Theme.Restore"); } catch { }
        try { WriteThemeLog("[Restore] Theme: Disabled FocusAdorner for ContactsList items and contact-card border (template restored)"); } catch { }
        // Log sovereign UI restorations
        try { WriteThemeLog("[Restore] Theme: Reinforced Win11 selection/highlight override for Contacts scope"); } catch { }
        try { WriteThemeLog("[Restore] Theme: Added presence dot overlay to user avatar and increased avatar size vs contacts"); } catch { }
        try { Zer0Talk.Utilities.ErrorLogger.LogException(new InvalidOperationException("[Theme] Restore: presence dot + avatar sizing applied"), source: "Theme.Restore"); } catch { }
        if (AppServices.Settings.Settings.MainWindow is { } s)
        {
            // Restore window layout from sidecar cache (fallback to previous settings values if cache missing)
            this.Opened += (_, _) => RestoreLayoutFromCacheOrSettings(s);
            // Save geometry only once on close
            this.Closing += OnMainWindowClosing;
        }

        // Apply privacy: block screen capture on Windows based on setting
        this.Opened += (_, __) =>
        {
            try
            {
                var enabled = AppServices.Settings?.Settings?.BlockScreenCapture ?? true;
                Zer0Talk.Services.ScreenCaptureProtection.SetExcludeFromCapture(this, enabled);
            }
            catch { }
        };

        // Hook tunneling KeyDown on message input to intercept Enter
        var input = this.FindControl<TextBox>("MessageInput");
        if (input is not null)
        {
            input.AddHandler(InputElement.KeyDownEvent, OnMessageInputKeyDown, RoutingStrategies.Tunnel);
        }

        // Global lock hotkey: Use HotkeyManager for centralized hotkey handling
        RegisterLockHotkey();
        this.AddHandler(InputElement.KeyDownEvent, OnGlobalKeyDown, RoutingStrategies.Tunnel);

    // After open, stick chat to bottom initially using one-shot follow
    this.Opened += (_, __) =>
    {
        // Let one-shot decide based on actual layout; don't preset baseline height.
        Dispatcher.UIThread.Post(ScrollChatToBottomOneShot);
    };

        // Manual verification: subscribe to inbound request/cancel and toast a small popup to act
        try
        {
            AppServices.ContactRequests.VerifyRequestReceived += uid => Dispatcher.UIThread.Post(() => ShowVerificationRequestPopup(uid));
            AppServices.ContactRequests.VerifyRequestCancelled += uid => Dispatcher.UIThread.Post(() => DismissVerificationRequestPopup(uid));
        }
        catch { }

        // Apply saved widths (0 hides panel)
        this.Opened += (_, __) => ApplyInitialPanelVisibility();
        this.Opened += (_, __) => ApplyCompactModeLayout();
        this.Opened += (_, __) => UpdateDebugToolbarWindow();
    this.Opened += (_, __) => ConfigureInviteToastWindow();
        this.Opened += (_, __) =>
        {
            try { RefreshUpdateTagUi(); } catch { }
        };

        // Initialize presence flags from settings
        this.Opened += (_, __) =>
        {
            try
            {
                var s = AppServices.Settings.Settings.Status;
                SetPresence(s == Models.PresenceStatus.Online, s == Models.PresenceStatus.Idle, s == Models.PresenceStatus.DoNotDisturb, s == Models.PresenceStatus.Invisible);
            }
            catch { }
        };

        // Attach deep diagnostics and robust selection/context handling for the contacts list
        this.Opened += (_, __) => HookContactsDiagnostics();
        this.Opened += (_, __) =>
        {
            try
            {
                // Delay to ensure visual tree contains popup roots
                Dispatcher.UIThread.Post(() => AttachHoverBarStabilityHandlers());
            }
            catch { }
        };
        // Close Full Profile overlay via Esc from the window scope
        this.AddHandler(InputElement.KeyDownEvent, OnWindowKeyDownForOverlays, RoutingStrategies.Tunnel);
        // Set the window/taskbar icon and the custom title-bar image from the shared app artwork.
        this.Opened += (_, __) =>
        {
            try
            {
                var img = this.FindControl<Image>("TitleAppIcon");
                var iconsDirectory = Path.Combine(AppContext.BaseDirectory, "Assets", "Icons");
                var icoPath = Path.Combine(iconsDirectory, "Icon.ico");
                if (File.Exists(icoPath))
                {
                    try { Icon = new WindowIcon(icoPath); }
                    catch (Exception ex) { Zer0Talk.Utilities.Logger.Warning($"Could not load app window icon: {ex.Message}", source: nameof(MainWindow)); }
                }

                if (img is null) return;
                var pngPath = Path.Combine(iconsDirectory, "Icon.png");
                if (File.Exists(pngPath))
                {
                    using var stream = File.OpenRead(pngPath);
                    img.Source = new Avalonia.Media.Imaging.Bitmap(stream);
                    return;
                }

                using var resourceStream = AssetLoader.Open(new Uri("avares://Zer0Talk/Assets/Icons/Icon.png"));
                img.Source = new Avalonia.Media.Imaging.Bitmap(resourceStream);
            }
            catch (Exception ex) { Zer0Talk.Utilities.Logger.Warning($"Could not load app title-bar icon: {ex.Message}", source: nameof(MainWindow)); }
        };
        // Log that the avatar mini-menu is restored
        try { InteractionLogger.Log("[AvatarMenu] Initialized mini-menu on avatar"); } catch { }
        // Log correction of Online timer behavior
        try { InteractionLogger.Log("[AvatarMenu] Correction: Online has no timer submenu and cancels timers"); } catch { }
        this.Opened += (_, __) =>
        {
            try
            {
                // Hook messages collection changes to manage scrolling
                if (DataContext is MainWindowViewModel vm)
                {
                    _messagesChangedHandler ??= (_, args) => OnMessagesCollectionChanged(args);
                    vm.Messages.CollectionChanged += _messagesChangedHandler;
                    AttachMessageHandlers(vm.Messages);
                }
            }
            catch { }
        };

        // Removed runtime geometry persistence hooks to prevent frequent writes.

        // Mini-profile removed: no popup wiring

        // Subscribe to regression notifications for a lightweight developer toast
        try { AppServices.Events.RegressionDetected += OnRegressionDetected; } catch { }

#if DEBUG
        try
        {
            // DEBUG-ONLY: Inject tiny ToggleSwitch controls for visual testing of shields on the
            // Simulated Contact profile card. These do NOT appear in Release builds.
            var panel = this.FindControl<StackPanel>("DebugSimulatedProfilePanel");
            if (panel != null)
            {
                panel.IsVisible = true;
                panel.Children.Clear();

                // Use compact ToggleSwitches; only one can be ON at a time (mutually exclusive)
                _toggleVerified = new ToggleSwitch
                {
                    Content = "Verified",
                    FontSize = 11,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                };
                _toggleTrusted = new ToggleSwitch
                {
                    Content = "Trusted",
                    FontSize = 11,
                };
                _toggleVerified.IsCheckedChanged += (_, __) => OnVerifiedSwitchChanged(_toggleVerified.IsChecked == true);
                _toggleTrusted.IsCheckedChanged += (_, __) => OnTrustedSwitchChanged(_toggleTrusted.IsChecked == true);
                panel.Children.Add(_toggleVerified);
                panel.Children.Add(_toggleTrusted);

                // Presence quick toggles (debug-only, simulated contacts)
                var btnOnline = new Button { Content = "Online", FontSize = 11, Margin = new Thickness(6,0,0,0) };
                var btnOffline = new Button { Content = "Offline", FontSize = 11 };
                var btnIdle = new Button { Content = "Idle", FontSize = 11 };
                var btnDnd = new Button { Content = "DND", FontSize = 11 };
                btnOnline.Click += (_, __) => SetSimulatedPresence(Models.PresenceStatus.Online);
                btnOffline.Click += (_, __) => SetSimulatedPresence(Models.PresenceStatus.Offline);
                btnIdle.Click += (_, __) => SetSimulatedPresence(Models.PresenceStatus.Idle);
                btnDnd.Click += (_, __) => SetSimulatedPresence(Models.PresenceStatus.DoNotDisturb);
                panel.Children.Add(btnOnline);
                panel.Children.Add(btnOffline);
                panel.Children.Add(btnIdle);
                panel.Children.Add(btnDnd);

                // Initialize switch state from current selection
                SyncDebugSwitchesFromSelection();
                // Keep switches in sync when selection changes
                try
                {
                    if (DataContext is MainWindowViewModel vm)
                        vm.PropertyChanged += OnVmPropertyChangedForDebugSwitches;
                }
                catch { }
            }
        }
        catch { }
#endif
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        try
        {
            if (change.Property == WindowStateProperty)
                UpdateMaximizeRestoreButtonVisual();

            if (change.Property == BoundsProperty || change.Property == WindowStateProperty)
            {
                _layoutAutosave?.ScheduleSave();
            }
        }
        catch { }
    }

    private void UpdateMaximizeRestoreButtonVisual()
    {
        try
        {
            var maximizeIcon = this.FindControl<TextBlock>("MaximizeRestoreIcon");
            var maximizeButton = this.FindControl<Button>("MaximizeRestoreButton");
            if (maximizeIcon == null || maximizeButton == null) return;

            bool isMaximized = WindowState == WindowState.Maximized;
            maximizeIcon.Text = isMaximized ? "\uE923" : "\uE922";

            var tip = isMaximized
                ? AppServices.Localization.GetString("MainWindow.Restore", "Restore")
                : AppServices.Localization.GetString("MainWindow.Maximize", "Maximize");
            ToolTip.SetTip(maximizeButton, tip);
        }
        catch { }
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private bool _stickToBottom = true;
    private static readonly TimeSpan AutoFollowGuardWindow = TimeSpan.FromMilliseconds(1800);
    private const double AutoFollowGuardGapTolerance = 720.0;
    private DateTime _autoFollowGuardUntilUtc;
    private double _lastViewportHeight;
    private double _lastExtentHeight;
    private bool _suppressNextAutoScroll;
    private int _unreadSinceLastBottom;
    private DateTime _lastScrollActivityUtc;
    private bool _followChat = true; // Discord-like follow mode: true only when at bottom
    private bool _bringIntoViewPosted; // coalesce render-phase auto-scroll
    private DateTime _lastBringIntoViewAtUtc; // suppress bursts at startup/add storms
    private double _lastAutoScrollExtentHeight; // guard: only auto-scroll when extent grows
    private ScrollAnimator? _chatScrollAnimator;
    private const double JumpButtonShowGapThreshold = 28.0;
    private const double UnreadCountGapThreshold = 120.0;
    private readonly HashSet<Message> _trackedMessages = new();
    private NotifyCollectionChangedEventHandler? _messagesChangedHandler;

    private void SafeUiLog(string message)
    {
        try
        {
            var line = $"{DateTime.Now:O} [UI] {message}{Environment.NewLine}";
            if (Zer0Talk.Utilities.LoggingPaths.Enabled)
                Zer0Talk.Utilities.LoggingPaths.TryWrite(Zer0Talk.Utilities.LoggingPaths.UI, line);
        }
        catch { }
    }

    // header container configuration now handled by XAML styles

    private static string DescribeElement(object? o)
    {
        try
        {
            if (o is null) return "<null>";
            if (o is Control c)
            {
                var name = string.IsNullOrWhiteSpace(c.Name) ? "<no-name>" : c.Name;
                string? dc = null;
                try { var dt = c.DataContext?.GetType(); if (dt != null) dc = dt.Name; } catch { }
                return dc is null ? $"{c.GetType().Name}#{name}" : $"{c.GetType().Name}#{name} dc={dc}";
            }
            return o.GetType().Name;
        }
        catch { return "<desc-error>"; }
    }

    private static void WriteUiCategory(string category, string message)
    {
        try
        {
            if (!Zer0Talk.Utilities.LoggingPaths.Enabled) return;
            var text = $"{DateTime.Now:O} {category} {message}{Environment.NewLine}";
            Zer0Talk.Utilities.LoggingPaths.TryWrite(Zer0Talk.Utilities.LoggingPaths.UI, text);
        }
        catch { }
    }

    private void OnAnyGotFocus(object? sender, RoutedEventArgs e)
    {
        try
        {
            var src = DescribeElement(e.Source);
            var snd = DescribeElement(sender);
            string cur = "";
            try { cur = DescribeElement(this.FocusManager?.GetFocusedElement()); } catch { }
            WriteUiCategory("[Focus]", $"GotFocus src={src} sender={snd} current={cur}");
            try { _focusTracker.Note("Got", e.Source); _focusFlip?.Note("Got", e.Source); } catch { }
            _focusNullSince = null;
            try
            {
                // Remember if the last focus was inside the contacts list to avoid stealing focus later
                var lb = this.FindControl<ListBox>("ContactsList");
                var wasInContacts = false;
                if (lb != null)
                {
                    if (e.Source is Avalonia.Visual v)
                    {
                        var container = v.FindAncestorOfType<ListBoxItem>();
                        if (container != null && ReferenceEquals(container.FindAncestorOfType<ListBox>(), lb))
                            wasInContacts = true;
                        else if (ReferenceEquals(v.FindAncestorOfType<ListBox>(), lb))
                            wasInContacts = true;
                    }
                }
                _lastFocusWasContactsList = wasInContacts;
            }
            catch { }
        }
        catch { }
    }

    private void OnAnyLostFocus(object? sender, RoutedEventArgs e)
    {
        try
        {
            var src = DescribeElement(e.Source);
            var snd = DescribeElement(sender);
            string cur = "";
            try { cur = DescribeElement(this.FocusManager?.GetFocusedElement()); } catch { }
            WriteUiCategory("[Focus]", $"LostFocus src={src} sender={snd} current={cur}");
            try
            {
                _focusTracker.Note("Lost", e.Source);
                _focusFlip?.Note("Lost", e.Source);
            }
            catch { }
            try
            {
                var isNullNow = this.FocusManager?.GetFocusedElement() is null;
                if (isNullNow)
                {
                    WriteUiCategory("[Focus][Null]", $"Focus became null after LostFocus; src={src}");
                    _focusDropMicro.Note("Drop", e.Source);
                    if (_focusNullSince is null)
                    {
                        _focusNullSince = DateTime.UtcNow;
                        Avalonia.Threading.DispatcherTimer.RunOnce(() =>
                        {
                            try
                            {
                                if (_focusNullSince is DateTime start && this.FocusManager?.GetFocusedElement() is null)
                                {
                                    var dt = DateTime.UtcNow - start;
                                    WriteUiCategory("[Focus][NullGap]", $"Still null after {dt.TotalMilliseconds:0}ms; lastSrc={src}");
                                }
                            }
                            catch { }
                        }, TimeSpan.FromMilliseconds(100));
                    }
                }
            }
            catch { }
        }
        catch { }
    }

    private Control? _lastHoverControl;
    private void OnAnyPointerEnter(object? sender, PointerEventArgs e)
    {
        try
        {
            Control? ctrl = null;
            if (e.Source is Control c) ctrl = c; else if (e.Source is Avalonia.Visual v) ctrl = v.FindAncestorOfType<Control>();
            if (ctrl == null) return;
            if (!ReferenceEquals(_lastHoverControl, ctrl))
            {
                _lastHoverControl = ctrl;
                Avalonia.Point p = default;
                try { p = e.GetPosition(ctrl); } catch { }
                WriteUiCategory("[Pointer]", $"Enter {DescribeElement(ctrl)} at ({p.X:0.0},{p.Y:0.0})");
                try { _hoverTracker.Note("Enter", ctrl); } catch { }
            }
        }
        catch { }
    }

    private void OnAnyPointerLeave(object? sender, PointerEventArgs e)
    {
        try
        {
            Control? ctrl = null;
            if (e.Source is Control c) ctrl = c; else if (e.Source is Avalonia.Visual v) ctrl = v.FindAncestorOfType<Control>();
            if (ctrl == null) return;
            Avalonia.Point p = default;
            try { p = e.GetPosition(ctrl); } catch { }
            WriteUiCategory("[Pointer]", $"Leave {DescribeElement(ctrl)} at ({p.X:0.0},{p.Y:0.0})");
            if (ReferenceEquals(_lastHoverControl, ctrl)) _lastHoverControl = null;
            try { _hoverTracker.Note("Leave", ctrl); } catch { }
        }
        catch { }
    }

    internal sealed class MicroChurnTracker
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> _last = new();
        private readonly TimeSpan _threshold;
        private readonly string _category;
        public MicroChurnTracker(string category, int milliseconds)
        {
            _category = category;
            _threshold = TimeSpan.FromMilliseconds(milliseconds);
        }
        public void Note(string action, object? element)
        {
            try
            {
                var key = DescribeElement(element) + ":" + action;
                var now = DateTime.UtcNow;
                if (_last.TryGetValue(key, out var prev))
                {
                    var dt = now - prev;
                    if (dt <= _threshold)
                    {
                        WriteUiCategory(_category, $"micro {action} dt={dt.TotalMilliseconds:0}ms on {DescribeElement(element)}");
                    }
                }
                _last[key] = now;
            }
            catch { }
        }
    }

    internal sealed class FlipFlopTracker
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string action, DateTime at)> _last = new();
        private readonly TimeSpan _threshold;
        private readonly string _category;
        private readonly string _a;
        private readonly string _b;
        private readonly MainWindow _owner;
        public FlipFlopTracker(MainWindow owner, string category, int milliseconds, string actionA, string actionB)
        {
            _owner = owner;
            _category = category;
            _threshold = TimeSpan.FromMilliseconds(milliseconds);
            _a = actionA;
            _b = actionB;
        }
        public void Note(string action, object? element)
        {
            try
            {
                var key = DescribeElement(element) ?? "<null>";
                var now = DateTime.UtcNow;
                if (_last.TryGetValue(key, out var prev))
                {
                    bool isFlip = (prev.action == _a && action == _b) || (prev.action == _b && action == _a);
                    if (isFlip)
                    {
                        var dt = now - prev.at;
                        if (dt <= _threshold)
                        {
                            WriteUiCategory(_category, $"flip {prev.action}->{action} dt={dt.TotalMilliseconds:0}ms on {key}");
                            try { _owner._lastFocusFlipAtUtc = now; } catch { }
                        }
                    }
                }
                _last[key] = (action, now);
            }
            catch { }
        }
    }

    private readonly MicroChurnTracker _focusTracker = new("[Flicker][Focus]", 180);
    private readonly MicroChurnTracker _hoverTracker = new("[Flicker][Pointer]", 120);
    private readonly MicroChurnTracker _focusDropMicro = new("[Flicker][FocusDrop]", 250);
    private readonly FlipFlopTracker? _focusFlip;

    private void AttachFlickerWatchers()
    {
        try
        {
            WatchControlByName("LeftPanelRoot");
            WatchControlByName("RightPanelRoot");
            WatchControlByName("ContactsList");
            WatchControlByName("ChatScroll");
            WatchControlByName("SettingsOverlay");
            WatchControlByName("InlineSettingsHost");
            WatchControlByName("BodyGrid");
        }
        catch { }
    }

    private void WatchControlByName(string name)
    {
        try
        {
            var c = this.FindControl<Control>(name);
            if (c != null) AttachWatchers(c);
        }
        catch { }
    }

    private void AttachWatchers(Control c)
    {
        try
        {
            c.AttachedToVisualTree += (_, __) => WriteUiCategory("[Tree]", $"Attach {DescribeElement(c)}");
            c.DetachedFromVisualTree += (_, __) => WriteUiCategory("[Tree]", $"Detach {DescribeElement(c)}");
            c.PropertyChanged += OnWatchedControlPropertyChanged;
        }
        catch { }
    }

    private void OnWatchedControlPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        try
        {
            if (sender is not Control c) return;
            if (e.Property == Visual.IsVisibleProperty)
            {
                var visible = c.IsVisible;
                WriteUiCategory("[Visible]", $"{(visible ? "Shown" : "Hidden")} {DescribeElement(c)}");
                try { var act = visible ? "Show" : "Hide"; _visMicro.Note(act, c); _visibleFlip?.Note(act, c); } catch { }
            }
            else if (e.Property == Visual.BoundsProperty)
            {
                var b = c.Bounds;
                WriteUiCategory("[Bounds]", $"{DescribeElement(c)} -> ({b.X:0},{b.Y:0},{b.Width:0},{b.Height:0})");
            }
            else if (e.Property == Visual.OpacityProperty)
            {
                var o = c.Opacity;
                WriteUiCategory("[Opacity]", $"{DescribeElement(c)} -> {o:0.00}");
                try { _opacityMicro.Note("Opacity", c); } catch { }
            }
        }
        catch { }
    }

    private readonly MicroChurnTracker _visMicro = new("[Flicker][Visible]", 160);
    private readonly MicroChurnTracker _opacityMicro = new("[Flicker][Opacity]", 100);
    private readonly FlipFlopTracker? _visibleFlip;

    private DateTime? _focusNullSince;

    private void OnAnyContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        try
        {
            var src = DescribeElement(e.Source);
            var snd = DescribeElement(sender);
            // De-dupe repeated ContextRequested bursts by routing stage/Handled flag
            if (e.Handled) return;
            string device = e.TryGetPosition(this, out var p) ? $"Pointer({p.X:0.0},{p.Y:0.0})" : "Keyboard";
            WriteUiCategory("[Context]", $"Requested src={src} sender={snd} via={device}");
            _lastContextRequestedAtUtc = DateTime.UtcNow;
            // Begin selection freeze while context menu lifecycle is active
            if (DataContext is MainWindowViewModel vm) vm.BeginSelectionFreeze();
            // Schedule quiet-hold release after menus/hover go idle
            TryReleaseSelectionFreezeSoon();
        }
        catch { }
    }

    private void ChatScroll_ScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        try
        {
            var sv = sender as ScrollViewer;
            if (sv == null) return;
            _lastScrollActivityUtc = DateTime.UtcNow;
            _lastViewportHeight = sv.Viewport.Height;
            _lastExtentHeight = sv.Extent.Height;
            var bottomGap = GetBottomGap(sv);
            var atBottom = IsAtBottom(sv);
            var guardActive = DateTime.UtcNow < _autoFollowGuardUntilUtc;
            if (!atBottom && guardActive)
            {
                if (bottomGap <= AutoFollowGuardGapTolerance)
                {
                    if (!_stickToBottom)
                    {
                        SafeUiLog($"[AutoScroll][Guard] preserving follow (gap={bottomGap:F1})");
                    }
                    atBottom = true;
                }
                else
                {
                    guardActive = false;
                    _autoFollowGuardUntilUtc = DateTime.MinValue;
                }
            }
            _followChat = atBottom;
            _stickToBottom = atBottom; // keep legacy flag in sync for other helpers
            // Discord-like behavior: when at bottom, clear unread counter; otherwise keep/show jump button
            if (_followChat)
            {
                _unreadSinceLastBottom = 0;
            }
            UpdateJumpToBottomUi();
            SafeUiLog($"ScrollChanged: offsetY={sv.Offset.Y:F1}, extentH={sv.Extent.Height:F1}, viewportH={sv.Viewport.Height:F1}, bottomGap={bottomGap:F1}, stick={_stickToBottom}, guard={(guardActive ? "Y" : "N")}");
        }
        catch { }
    }

    private void ChatScroll_SizeChanged(object? sender, SizeChangedEventArgs e)
    {
        try
        {
            if (sender is not ScrollViewer sv) return;
            _lastViewportHeight = sv.Viewport.Height;
            var viewportWidth = sv.Viewport.Width;
            if (viewportWidth > 0 && DataContext is MainWindowViewModel vm)
            {
                vm.ChatViewportWidth = viewportWidth;
            }
            if ((e.PreviousSize.Width <= 0 && e.PreviousSize.Height <= 0) || (Math.Abs(e.PreviousSize.Height - e.NewSize.Height) < 0.5 && Math.Abs(e.PreviousSize.Width - e.NewSize.Width) < 0.5))
                return;

            var guardActive = DateTime.UtcNow < _autoFollowGuardUntilUtc;
            if (!_stickToBottom && !guardActive) return;

            CancelChatScrollAnimation();

            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var stillGuard = DateTime.UtcNow < _autoFollowGuardUntilUtc;
                    if (_stickToBottom || stillGuard)
                    {
                        var force = !_stickToBottom && stillGuard;
                        TryScrollChatToBottom(force);
                    }
                }
                catch { }
            }, DispatcherPriority.Background);
        }
        catch { }
    }

    private void OnAnyPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            var src = DescribeElement(e.Source);
            var p = e.GetPosition(this);
            var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
            WriteUiCategory("[Pointer]", $"Pressed src={src} at ({p.X:0.0},{p.Y:0.0}) kind={kind}");
            CancelChatScrollAnimation();
            if (IsSourceWithinChatScrollBar(e.Source, out var el))
            {
                _stickToBottom = false;
                _autoFollowGuardUntilUtc = DateTime.MinValue;
                _scrollbarPressedActive = true;
                _scrollbarInteractionUntilUtc = DateTime.UtcNow.AddMilliseconds(1500);
                WriteUiCategory("[AutoScroll]", $"Holdoff: ChatScroll {el} press (user drag)");
            }
        }
        catch { }
    }

    private void OnAnyPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        try
        {
            var src = DescribeElement(e.Source);
            var p = e.GetPosition(this);
            WriteUiCategory("[Pointer]", $"Released src={src} at ({p.X:0.0},{p.Y:0.0}) button={e.InitialPressMouseButton}");
            if (_scrollbarPressedActive && IsSourceWithinChatScrollBar(e.Source, out var el))
            {
                _scrollbarPressedActive = false;
                _scrollbarInteractionUntilUtc = DateTime.UtcNow.AddMilliseconds(500);
                WriteUiCategory("[AutoScroll]", $"Holdoff: ChatScroll {el} release (settle)");
            }
            // Try to release selection freeze once interactions quiet down
            TryReleaseSelectionFreezeSoon();
        }
        catch { }
    }

    private void OnAnyPointerWheel(object? sender, PointerWheelEventArgs e)
    {
        try
        {
            var src = DescribeElement(e.Source);
            WriteUiCategory("[Pointer]", $"Wheel src={src} delta=({e.Delta.X:0.00},{e.Delta.Y:0.00})");
            CancelChatScrollAnimation();
            // If the wheel occurs over ChatScroll, assume user is navigating; hold off auto-scroll briefly.
            if (e.Source is Visual v)
            {
                var sv = v.FindAncestorOfType<ScrollViewer>();
                if (sv?.Name == "ChatScroll")
                {
                    var now = DateTime.UtcNow;
                    var absDeltaY = Math.Abs(e.Delta.Y);
                    if (absDeltaY > 0.0001)
                    {
                        if (IsSmoothScrollingEnabled())
                        {
                            // Acceleration-based wheel scrolling preserves inertia/flywheel behavior
                            // while still feeling smooth on standard mice.
                            var elapsedMs = (now - _lastWheelEventAtUtc).TotalMilliseconds;
                            if (elapsedMs > 0 && elapsedMs <= 95)
                            {
                                _wheelAccelerationFactor = Math.Min(2.25, _wheelAccelerationFactor + 0.18);
                            }
                            else if (elapsedMs > 240)
                            {
                                _wheelAccelerationFactor = 0;
                            }
                            else
                            {
                                _wheelAccelerationFactor = Math.Max(0, _wheelAccelerationFactor * 0.72);
                            }

                            var speedBoost = 1.0 + Math.Min(1.1, absDeltaY * 0.42) + _wheelAccelerationFactor;
                            var deltaPixels = e.Delta.Y * WheelBasePixels * speedBoost;

                            sv.UpdateLayout();
                            var maxY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                            var currentY = sv.Offset.Y;
                            var targetY = Math.Clamp(currentY - deltaPixels, 0, maxY);
                            if (IsSmoothScrollingEnabled())
                            {
                                var animator = EnsureChatScrollAnimator(sv);
                                if (animator == null || !animator.MoveTo(targetY))
                                    sv.Offset = new Vector(sv.Offset.X, targetY);
                            }
                            else
                            {
                                sv.Offset = new Vector(sv.Offset.X, targetY);
                            }
                            e.Handled = true;
                        }

                        _userScrollHoldoffUntilUtc = now.AddMilliseconds(450);
                        _lastWheelEventAtUtc = now;
                    }

                    // Only unstick on upward scroll attempts (Delta.Y > 0)
                    if (e.Delta.Y > 0.0001)
                    {
                        _stickToBottom = false;
                        _followChat = false;
                        _autoFollowGuardUntilUtc = DateTime.MinValue;
                        bool wasInactive = now >= _userScrollHoldoffUntilUtc;
                        _userScrollHoldoffUntilUtc = now.AddMilliseconds(700);
                        UpdateJumpToBottomUi();
                        // Log on activation or after cooldown to avoid spam
                        if (wasInactive || (now - _lastWheelHoldoffLogAtUtc) > TimeSpan.FromMilliseconds(400))
                        {
                            _lastWheelHoldoffLogAtUtc = now;
                            WriteUiCategory("[AutoScroll]", "Holdoff due to user wheel on ChatScroll");
                        }
                    }
                }
            }
        }
        catch { }
    }

    private void OnAnyKeyDown(object? sender, KeyEventArgs e)
    {
        try
        {
            var src = DescribeElement(e.Source);
            WriteUiCategory("[Key]", $"Down src={src} key={e.Key} mods={e.KeyModifiers}");
        }
        catch { }
    }

    private void OnAnyKeyUp(object? sender, KeyEventArgs e)
    {
        try
        {
            var src = DescribeElement(e.Source);
            WriteUiCategory("[Key]", $"Up src={src} key={e.Key} mods={e.KeyModifiers}");
            // Key-ups that close menus should allow releasing the freeze shortly after
            TryReleaseSelectionFreezeSoon();
        }
        catch { }
    }

    private void OnAnyTextInput(object? sender, TextInputEventArgs e)
    {
        try
        {
            var src = DescribeElement(e.Source);
            WriteUiCategory("[Key]", $"Text src={src} len={e.Text?.Length ?? 0}");
        }
        catch { }
    }

    private void AttachMessageHandlers(System.Collections.IEnumerable? items)
    {
        try
        {
            if (items == null) return;
            foreach (var item in items)
            {
                if (item is Message msg && _trackedMessages.Add(msg))
                {
                    msg.PropertyChanged += OnMessagePropertyChanged;
                }
            }
        }
        catch { }
    }

    private void DetachMessageHandlers(System.Collections.IEnumerable? items)
    {
        try
        {
            if (items == null) return;
            foreach (var item in items)
            {
                if (item is Message msg && _trackedMessages.Remove(msg))
                {
                    msg.PropertyChanged -= OnMessagePropertyChanged;
                }
            }
        }
        catch { }
    }

    private void ClearMessageHandlers()
    {
        try
        {
            foreach (var msg in _trackedMessages.ToArray())
            {
                try { msg.PropertyChanged -= OnMessagePropertyChanged; } catch { }
            }
            _trackedMessages.Clear();
        }
        catch { }
    }

    private void OnMessagesCollectionChanged(System.Collections.Specialized.NotifyCollectionChangedEventArgs args)
    {
        try
        {
            switch (args.Action)
            {
                case System.Collections.Specialized.NotifyCollectionChangedAction.Add:
                    AttachMessageHandlers(args.NewItems);
                    break;
                case System.Collections.Specialized.NotifyCollectionChangedAction.Remove:
                    DetachMessageHandlers(args.OldItems);
                    break;
                case System.Collections.Specialized.NotifyCollectionChangedAction.Replace:
                    DetachMessageHandlers(args.OldItems);
                    AttachMessageHandlers(args.NewItems);
                    break;
                case System.Collections.Specialized.NotifyCollectionChangedAction.Reset:
                    ClearMessageHandlers();
                    break;
            }

            if (_suppressNextAutoScroll) { _suppressNextAutoScroll = false; return; }

            var wasFollowing = _stickToBottom;
            // Ignore replace/move for autoscroll and unread purposes
            if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Replace ||
                args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Move)
            {
                SafeUiLog($"MessagesChanged: {args.Action}; no autoscroll/unread change");
                return;
            }
            // Reset (e.g., switching conversations): keep bottom if we were at bottom and clear unread
            if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
            {
                var sv0 = this.FindControl<ScrollViewer>("ChatScroll");
                var atBottomBefore = sv0 != null && IsAtBottom(sv0);
                BeginRehydrationBatch(atBottomBefore);
                return;
            }
            // Additions at end: follow only if at bottom (follow mode); otherwise count unread and show jump
            if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add)
            {
                var addCount = args.NewItems?.Count ?? 1;
                var sv = this.FindControl<ScrollViewer>("ChatScroll");
                bool appendedAtEnd = false;
                try
                {
                    if (DataContext is MainWindowViewModel vm && args.NewStartingIndex >= 0)
                    {
                        var total = vm.Messages.Count;
                        // New items appended at end if starting index places the block as the last items
                        appendedAtEnd = (args.NewStartingIndex + addCount) == total;
                    }
                }
                catch { }
                // If in rehydration batch, just extend the batch window and skip unread/autoscroll
                if (_rehydrating)
                {
                    ExtendRehydrationWindow();
                    return;
                }
                // Re-evaluate bottom state using actual scroll metrics to avoid stale _followChat
                bool atBottomNow = sv != null && IsAtBottom(sv);
                // More aggressive autoscroll - follow if we were following OR if we're near the bottom
                bool nearBottom = sv != null && GetBottomGap(sv) <= 100.0; // within 100px of bottom
                bool shouldFollow = appendedAtEnd && (wasFollowing || atBottomNow || nearBottom);
                if (shouldFollow)
                {
                    _followChat = true;
                    _stickToBottom = true;
                    ForceScrollToBottom(wasFollowing ? "Add while following" : "Add while newly at bottom");
                }
                else if (appendedAtEnd && !atBottomNow)
                {
                    _followChat = atBottomNow;
                    _stickToBottom = atBottomNow;
                    if (ShouldTrackUnreadCounter(sv))
                    {
                        _unreadSinceLastBottom += addCount;
                    }
                    UpdateJumpToBottomUi();
                }
                else
                {
                    _followChat = atBottomNow;
                    _stickToBottom = atBottomNow;
                    // Insertions not at end (e.g., history load) should not affect unread or autoscroll
                    SafeUiLog($"MessagesChanged: Non-end Add (idx={args.NewStartingIndex}, count={addCount}); no unread change");
                }
            }
            // Removals: preserve visual anchor by maintaining offset from bottom when not sticking
            if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Remove && !_followChat)
            {
                var sv = this.FindControl<ScrollViewer>("ChatScroll");
                if (sv != null)
                {
                    var bottomGap = GetBottomGap(sv);
                    SafeUiLog($"MessagesChanged: Remove detected; preserving bottomGap={bottomGap:F1}");
                    Dispatcher.UIThread.Post(() =>
                    {
                        try
                        {
                            sv.UpdateLayout();
                            var targetY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height - bottomGap);
                            SafeUiLog($"PreserveOnRemove: set offsetY -> {targetY:F1} (extentH={sv.Extent.Height:F1}, viewportH={sv.Viewport.Height:F1})");
                            sv.Offset = new Vector(sv.Offset.X, targetY);
                        }
                        catch { }
                    });
                }
            }
        }
        catch { }
    }

    private bool _rehydrating;
    private DateTime _rehydrateUntilUtc;
    private bool _rehydrateWasAtBottom;
    private int _rehydrateTicket;

    private void BeginRehydrationBatch(bool wasAtBottom)
    {
        try
        {
            _rehydrating = true;
            _rehydrateWasAtBottom = wasAtBottom;
            _rehydrateUntilUtc = DateTime.UtcNow.AddMilliseconds(250);
            var my = ++_rehydrateTicket;
            Dispatcher.UIThread.Post(() => CheckRehydrationComplete(my), DispatcherPriority.Background);
        }
        catch { }
    }

    private void ExtendRehydrationWindow()
    {
        try { _rehydrateUntilUtc = DateTime.UtcNow.AddMilliseconds(250); } catch { }
    }

    private void CheckRehydrationComplete(int ticket)
    {
        try
        {
            if (ticket != _rehydrateTicket) return;
            if (DateTime.UtcNow < _rehydrateUntilUtc)
            {
                // Not done yet; re-check later
                Dispatcher.UIThread.Post(() => CheckRehydrationComplete(ticket), DispatcherPriority.Background);
                return;
            }
            _rehydrating = false;
            if (_rehydrateWasAtBottom)
            {
                // After reload is quiet, stick to bottom once
                ForceScrollToBottom("Rehydration complete (was at bottom)");
            }
        }
        catch { }
    }

    private void ScrollChatToBottomOneShot()
    {
        try
        {
            if (!this.IsActive) return;
            if (!IsSafeToAutoScroll()) return;
            if (_bringIntoViewPosted) return;
            _bringIntoViewPosted = true;
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    _bringIntoViewPosted = false;
                    var now = DateTime.UtcNow;
                    if ((now - _lastBringIntoViewAtUtc) <= TimeSpan.FromMilliseconds(60))
                        return; // coalesce rapid repeats

                    var sv = this.FindControl<ScrollViewer>("ChatScroll");
                    if (sv == null) return;

                    // Only act if there's actually somewhere to scroll (prevents no-op BringIntoView spam)
                    if (!ShouldScrollToBottom(sv))
                        return;

                    // Suppress if extent hasn't grown since our last auto-scroll
                    if (sv.Extent.Height <= _lastAutoScrollExtentHeight + 0.1)
                        return;

                    var targetY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                    if (BringChatEndIntoView())
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            try
                            {
                                var sv2 = this.FindControl<ScrollViewer>("ChatScroll");
                                if (sv2 == null) return;
                                sv2.UpdateLayout();
                                var finalTarget = Math.Max(0, sv2.Extent.Height - sv2.Viewport.Height);
                                var usedAnimation = SmoothScrollToOffset(sv2, finalTarget);
                                if (!usedAnimation && Math.Abs(sv2.Offset.Y - finalTarget) > 0.5)
                                {
                                    try { sv2.ScrollToEnd(); }
                                    catch { sv2.Offset = new Vector(sv2.Offset.X, finalTarget); }
                                }
                            }
                            catch { }
                        }, DispatcherPriority.Background);
                    }
                    else
                    {
                        var usedAnimation = SmoothScrollToOffset(sv, targetY);
                        if (!usedAnimation && Math.Abs(sv.Offset.Y - targetY) > 0.5)
                        {
                            try { sv.ScrollToEnd(); }
                            catch { sv.Offset = new Vector(sv.Offset.X, targetY); }
                        }
                    }
                    _lastAutoScrollExtentHeight = sv.Extent.Height;
                    _lastBringIntoViewAtUtc = now;
                }
                catch { }
            }, DispatcherPriority.Render);
        }
        catch { }
    }

    private void JumpToBottom_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            _followChat = true;
            _stickToBottom = true;
            _unreadSinceLastBottom = 0;
            UpdateJumpToBottomUi();
            // User intent must override any holdoffs: force scroll now
            ForceScrollToBottom("JumpToPresent click", bypassUserScrollHoldoff: true);
        }
        catch { }
    }

    private void UpdateJumpToBottomUi()
    {
        try
        {
            var btn = this.FindControl<Button>("JumpToBottomButton");
            var badge = this.FindControl<Border>("JumpToBottomCountBadge");
            var badgeText = this.FindControl<TextBlock>("JumpToBottomCountText");
            var sv = this.FindControl<ScrollViewer>("ChatScroll");
            var shouldShowButton = ShouldShowJumpToBottomButton(sv);
            // When committed to following (at bottom or scrolling to bottom), always hide
            if (shouldShowButton && (_followChat || _stickToBottom))
                shouldShowButton = false;
            if (btn != null)
            {
                btn.IsVisible = shouldShowButton;
                var jumpToLatestText = AppServices.Localization.GetString("MainWindow.JumpToLatest", "Jump to latest message");
                ToolTip.SetTip(btn, _unreadSinceLastBottom > 0 ? $"{jumpToLatestText} ({_unreadSinceLastBottom})" : jumpToLatestText);
                SafeUiLog($"JumpUI: visible={btn.IsVisible}, unread={_unreadSinceLastBottom}");
            }
            if (badge != null)
            {
                badge.IsVisible = shouldShowButton && _unreadSinceLastBottom > 0;
            }
            if (badgeText != null)
            {
                badgeText.Text = _unreadSinceLastBottom > 0 ? _unreadSinceLastBottom.ToString(CultureInfo.CurrentCulture) : "0";
            }
        }
        catch { }
    }

#if DEBUG
    private void AddIncomingTestMessage(string content)
    {
        try
        {
            if (DataContext is not MainWindowViewModel vm) return;
            var contact = vm.SelectedContact ?? vm.Contacts.FirstOrDefault();
            if (contact == null) return;
            var self = Zer0Talk.Services.AppServices.Identity.UID ?? string.Empty;
            var msg = new Message
            {
                Id = Guid.NewGuid(),
                SenderUID = contact.UID,
                RecipientUID = self,
                Content = content,
                Timestamp = DateTime.UtcNow,
                ReceivedUtc = DateTime.UtcNow
            };
            vm.Messages.Add(msg);
            SafeUiLog($"[Test] Injected incoming message for {contact.UID}: {content}");
        }
        catch { }
    }
#endif

    // Removed old auto-scroll scheduler in favor of one-shot follow

    private void TryScrollChatToBottom(bool force)
    {
        try
        {
            var sv = this.FindControl<ScrollViewer>("ChatScroll");
            if (sv == null) return;
            if (!force && !_stickToBottom) return;
            if (!IsSafeToAutoScroll())
            {
                WriteUiCategory("[AutoScroll]", $"Skipped TryScrollToBottom(force={force}) due to unsafe state");
                return;
            }
            if (!this.IsActive) return; // avoid background window churn
            var canScroll = ShouldScrollToBottom(sv);
            if (!canScroll)
            {
                // No-op when already at bottom
            }
            else
            {
                var fromY = sv.Offset.Y;
                var targetY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                var delta = Math.Abs(targetY - fromY);
                var guardActivated = false;
                if (BringChatEndIntoView())
                {
                    guardActivated = true;
                    Dispatcher.UIThread.Post(() =>
                    {
                        try
                        {
                            var sv2 = this.FindControl<ScrollViewer>("ChatScroll");
                            if (sv2 == null) return;
                            sv2.UpdateLayout();
                            var startY = sv2.Offset.Y;
                            var finalTarget = Math.Max(0, sv2.Extent.Height - sv2.Viewport.Height);
                            var usedAnimation = SmoothScrollToOffset(sv2, finalTarget);
                            if (!usedAnimation && Math.Abs(sv2.Offset.Y - finalTarget) > 0.5)
                            {
                                try { sv2.ScrollToEnd(); }
                                catch { sv2.Offset = new Vector(sv2.Offset.X, finalTarget); }
                            }
                            SafeUiLog($"TryScrollToBottom(force={force}): fromY={startY:F1} -> targetY={finalTarget:F1} (mode={(usedAnimation ? "anim" : "snap")}, extentH={sv2.Extent.Height:F1}, viewportH={sv2.Viewport.Height:F1})");
                        }
                        catch { }
                    }, DispatcherPriority.Background);
                }
                else
                {
                    var usedAnimation = SmoothScrollToOffset(sv, targetY);
                    if (!usedAnimation && Math.Abs(sv.Offset.Y - targetY) > 0.5)
                    {
                        try { sv.ScrollToEnd(); }
                        catch { sv.Offset = new Vector(sv.Offset.X, targetY); }
                    }
                    if (delta > 0.5)
                    {
                        guardActivated = true;
                    }
                    SafeUiLog($"TryScrollToBottom(force={force}): fromY={fromY:F1} -> targetY={targetY:F1} (mode={(usedAnimation ? "anim" : "snap")}, extentH={sv.Extent.Height:F1}, viewportH={sv.Viewport.Height:F1})");
                }
                if (guardActivated)
                {
                    _autoFollowGuardUntilUtc = DateTime.UtcNow.Add(AutoFollowGuardWindow);
                }
            }
        }
        catch { }
    }

    private bool BringChatEndIntoView()
    {
        try
        {
            var anchor = this.FindControl<Border>("ChatEndAnchor");
            if (anchor == null) return false;
            anchor.BringIntoView();
            WriteUiCategory("[AutoScroll][BringIntoView]", $"Requested for {DescribeElement(anchor)}");
            return true;
        }
        catch { return false; }
    }

    private ScrollAnimator? EnsureChatScrollAnimator(ScrollViewer sv)
    {
        try
        {
            if (_chatScrollAnimator is { } existing && existing.IsFor(sv))
            {
                return existing;
            }

            _chatScrollAnimator?.Dispose();
            _chatScrollAnimator = new ScrollAnimator(sv);
            return _chatScrollAnimator;
        }
        catch { return null; }
    }

    private void CancelChatScrollAnimation()
    {
        try { _chatScrollAnimator?.Cancel(); }
        catch { }
    }

    private bool SmoothScrollToOffset(ScrollViewer sv, double targetY, bool bypassUserScrollHoldoff = false)
    {
        try
        {
            sv.UpdateLayout();
            targetY = Math.Max(0, targetY);
            if (!bypassUserScrollHoldoff && DateTime.UtcNow < _userScrollHoldoffUntilUtc)
            {
                var currentDuringHoldoff = sv.Offset;
                sv.Offset = new Vector(currentDuringHoldoff.X, targetY);
                return false;
            }
            if (!IsSmoothScrollingEnabled())
            {
                var current = sv.Offset;
                sv.Offset = new Vector(current.X, targetY);
                return false;
            }

            var animator = EnsureChatScrollAnimator(sv);
            if (animator != null)
            {
                return animator.MoveTo(targetY);
            }
        }
        catch { }

        try
        {
            var current = sv.Offset;
            sv.Offset = new Vector(current.X, targetY);
        }
        catch { }
        return false;
    }

    private static double GetBottomGap(ScrollViewer sv)
    {
        try
        {
            return Math.Max(0, sv.Extent.Height - sv.Offset.Y - sv.Viewport.Height);
        }
        catch { return 0; }
    }

    private static bool IsAtBottom(ScrollViewer sv)
    {
        try
        {
            const double threshold = 12.0; // px: treat near-bottom as bottom to avoid jump button flicker
            return GetBottomGap(sv) <= threshold;
        }
        catch { return false; }
    }

    private static bool ShouldShowJumpToBottomButton(ScrollViewer? sv)
    {
        if (sv == null) return false;
        return GetBottomGap(sv) > JumpButtonShowGapThreshold;
    }

    private static bool ShouldTrackUnreadCounter(ScrollViewer? sv)
    {
        if (sv == null) return false;
        return GetBottomGap(sv) >= UnreadCountGapThreshold;
    }

    private void ForceScrollToBottom(string reason, bool bypassUserScrollHoldoff = false)
    {
        try
        {
            var sv = this.FindControl<ScrollViewer>("ChatScroll");
            if (sv == null) return;
            _autoFollowGuardUntilUtc = DateTime.UtcNow.Add(AutoFollowGuardWindow);
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    sv.UpdateLayout();
                    var targetY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height);
                    var fromY = sv.Offset.Y;
                    var usedAnimation = SmoothScrollToOffset(sv, targetY, bypassUserScrollHoldoff);
                    if (!usedAnimation && Math.Abs(sv.Offset.Y - targetY) > 0.5)
                    {
                        try { sv.ScrollToEnd(); }
                        catch { sv.Offset = new Vector(sv.Offset.X, targetY); }
                    }
                    _lastAutoScrollExtentHeight = sv.Extent.Height;
                    _lastBringIntoViewAtUtc = DateTime.UtcNow;
                    _followChat = true;
                    _stickToBottom = true;
                    _autoFollowGuardUntilUtc = DateTime.UtcNow.Add(AutoFollowGuardWindow);
                    _unreadSinceLastBottom = 0;
                    UpdateJumpToBottomUi();
                    SafeUiLog($"[AutoScroll][Force] {reason}: fromY={fromY:F1} -> {targetY:F1} (mode={(usedAnimation ? "anim" : "snap")}, extentH={sv.Extent.Height:F1}, viewportH={sv.Viewport.Height:F1})");
                }
                catch { }
            }, DispatcherPriority.Render);
        }
        catch { }
    }

    private static bool ShouldScrollToBottom(ScrollViewer sv)
    {
        try
        {
            // If nothing to scroll or already at bottom within epsilon, skip.
            var extent = sv.Extent.Height;
            var view = sv.Viewport.Height;
            var offsetY = sv.Offset.Y;
            if (extent <= 0 || view <= 0) return false;
            var targetY = Math.Max(0, extent - view);
            const double eps = 0.5; // sub-pixel threshold
            return Math.Abs(offsetY - targetY) > eps;
        }
        catch { return false; }
    }

    private static bool IsSmoothScrollingEnabled()
    {
        try
        {
            return AppServices.Settings.Settings.EnableSmoothScrolling;
        }
        catch
        {
            return true;
        }
    }

    private void MessageContent_SizeChanged(object? sender, SizeChangedEventArgs e)
    {
        try
        {
            var guardActive = DateTime.UtcNow < _autoFollowGuardUntilUtc;
            if (!_stickToBottom && !guardActive) return;
            if (e.PreviousSize.Width <= 0 && e.PreviousSize.Height <= 0) return;
            if (Math.Abs(e.NewSize.Height - e.PreviousSize.Height) < 0.5) return;

            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var guardNow = DateTime.UtcNow < _autoFollowGuardUntilUtc;
                    var forceFollow = !_stickToBottom && guardNow;
                    TryScrollChatToBottom(force: forceFollow);
                }
                catch { }
            }, DispatcherPriority.Background);
        }
        catch { }
    }

    private void OnMessagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        try
        {
            if (sender is not Message message) return;
            if (e.PropertyName is not (nameof(Message.LinkPreview) or nameof(Message.HasLinkPreview))) return;

            var preview = message.LinkPreview;
            var hasPreview = preview != null && !preview.IsEmpty;
            SafeUiLog($"[AutoScroll][Preview] property={e.PropertyName} message={message.Id} hasPreview={hasPreview} stick={_stickToBottom}");
            if (!hasPreview) return;

            var messageId = message.Id;
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var sv = this.FindControl<ScrollViewer>("ChatScroll");
                    if (sv == null) return;
                    var bottomGap = GetBottomGap(sv);
                    var atBottom = bottomGap <= 2.0;
                    var guardActive = DateTime.UtcNow < _autoFollowGuardUntilUtc;
                    SafeUiLog($"[AutoScroll][Preview] followCheck message={messageId} stick={_stickToBottom} bottomBefore={atBottom}, gap={bottomGap:F1}, guard={(guardActive ? "Y" : "N")}");
                    if (!_stickToBottom && !atBottom)
                    {
                        if (!(guardActive && bottomGap <= AutoFollowGuardGapTolerance)) return;
                        SafeUiLog($"[AutoScroll][Preview] guard-follow message={messageId} gap={bottomGap:F1}");
                    }
                    ForceScrollToBottom("Link preview materialized");
                }
                catch { }
            }, DispatcherPriority.Background);
        }
        catch { }
    }

    private bool IsSafeToAutoScroll()
    {
        try
        {
            // Defer during focus flip windows (recent flip within 50ms)
            if (IsFocusUnstable()) return false;
            // Defer immediately after a context request to avoid racing menu open
            if ((DateTime.UtcNow - _lastContextRequestedAtUtc) <= TimeSpan.FromMilliseconds(400)) return false;
            // Defer while user is interacting with the chat scrollbar or during wheel holdoff
            if (DateTime.UtcNow < _userScrollHoldoffUntilUtc) return false;
            if (IsChatScrollInteractionActive()) return false;
            if (IsAnyPopupOpen()) return false;
            if (IsHoverBarRecentlyActive()) return false; // let hover bar interactions settle
            // Decouple Contacts list: if focus or pointer is within ContactsList, skip autoscroll
            try
            {
                var contacts = this.FindControl<ListBox>("ContactsList");
                if (contacts != null)
                {
                    if (contacts.IsPointerOver) return false;
                    var focused = this.FocusManager?.GetFocusedElement();
                    if (focused is Visual fv && fv.FindAncestorOfType<ListBox>()?.Name == "ContactsList") return false;
                }
            }
            catch { }
            var fe = this.FocusManager?.GetFocusedElement();
            if (fe is null) return true;
            if (fe is MenuItem) return false;
            if (fe is Button) return false; // do not disturb message/action buttons
            if (fe is IInputElement ie && IsPopupElement(ie)) return false;
            return true;
        }
        catch { return true; }
    }

    private DateTime _lastFocusFlipAtUtc;
    private bool IsFocusUnstable()
    {
        try
        {
            // Called from FocusFlip tracker via Note; when flips happen we update this timestamp
            var dt = DateTime.UtcNow - _lastFocusFlipAtUtc;
            return dt <= TimeSpan.FromMilliseconds(50);
        }
        catch { return false; }
    }

    private bool IsPopupElement(IInputElement element)
    {
        try
        {
            if (element is Visual v)
            {
                    var pr = v.FindAncestorOfType<PopupRoot>();
                    if (pr == null) return false;
                    // Ignore transient hover action popups (MsgActionsHost) for gating decisions
                    if (IsHoverActionsPopup(pr)) return false;
                    return true;
            }
        }
        catch { }
        return false;
    }

    private bool IsAnyPopupOpen()
    {
        try
        {
            foreach (var pr in this.GetVisualDescendants().OfType<PopupRoot>())
            {
                if (!pr.IsEffectivelyVisible) continue;
                if (IsHoverActionsPopup(pr)) continue;
                return true;
            }
        }
        catch { }
        return false;
    }

    private static bool IsHoverActionsPopup(PopupRoot pr)
    {
        try
        {
            foreach (var b in pr.GetVisualDescendants().OfType<Border>())
            {
                if (string.Equals(b.Name, "MsgActionsHost", StringComparison.Ordinal))
                    return true;
            }
        }
        catch { }
        return false;
    }

    private bool _hoverBarPointerInside;
    private DateTime _hoverBarLastExitUtc;

    private void AttachHoverBarStabilityHandlers()
    {
        try
        {
            foreach (var pr in this.GetVisualDescendants().OfType<PopupRoot>())
            {
                if (!IsHoverActionsPopup(pr)) continue;
                pr.PointerEntered -= HoverPopup_PointerEntered;
                pr.PointerExited  -= HoverPopup_PointerExited;
                pr.PointerEntered += HoverPopup_PointerEntered;
                pr.PointerExited  += HoverPopup_PointerExited;
            }
        }
        catch { }
    }

    private void HoverPopup_PointerEntered(object? sender, PointerEventArgs e)
    {
        _hoverBarPointerInside = true;
            try
            {
                if (DataContext is MainWindowViewModel vm) vm.BeginSelectionFreeze();
            }
            catch { }
    }

    private void HoverPopup_PointerExited(object? sender, PointerEventArgs e)
    {
        _hoverBarPointerInside = false;
        _hoverBarLastExitUtc = DateTime.UtcNow;
            TryReleaseSelectionFreezeSoon();
    }

    private bool IsHoverBarRecentlyActive()
    {
        if (_hoverBarPointerInside) return true;
        return (DateTime.UtcNow - _hoverBarLastExitUtc) <= TimeSpan.FromMilliseconds(150);
    }

    private DateTime _lastContextRequestedAtUtc;
    private DateTime _lastContextMenuOpenedAtUtc;

    private bool IsAnyContextMenuOpen()
    {
        try
        {
            foreach (var cm in this.GetVisualDescendants().OfType<ContextMenu>())
            {
                if (cm.IsOpen) return true;
            }
        }
        catch { }
        return false;
    }

    private DateTime _freezeQuietStartUtc;
    private CancellationTokenSource? _freezePollCts;
    private static readonly TimeSpan FreezeQuietHold = TimeSpan.FromMilliseconds(180);

    private void TryReleaseSelectionFreezeSoon()
    {
        try
        {
            _freezePollCts?.Cancel();
        }
        catch { }
    _freezePollCts = new System.Threading.CancellationTokenSource();
    var token = _freezePollCts!.Token;
        _freezeQuietStartUtc = DateTime.UtcNow;
        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    // Keep waiting while context menu is open or hover is active/recent
                    var anyContext = false;
                    var hoverActive = false;
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        anyContext = IsAnyContextMenuOpen();
                        hoverActive = IsHoverBarRecentlyActive();
                    });
                    if (anyContext || hoverActive)
                    {
                        _freezeQuietStartUtc = DateTime.UtcNow; // reset quiet window
                    }
                    if ((DateTime.UtcNow - _freezeQuietStartUtc) >= FreezeQuietHold)
                    {
                        await Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            if (DataContext is MainWindowViewModel vm) vm.EndSelectionFreeze();
                        });
                        return;
                    }
                    await System.Threading.Tasks.Task.Delay(50, token);
                }
            }
            catch { }
        }, token);
    }
    private DateTime _userScrollHoldoffUntilUtc;
    private bool _scrollbarPressedActive;
    private DateTime _scrollbarInteractionUntilUtc;
    private DateTime _lastWheelHoldoffLogAtUtc;
    private DateTime _lastWheelEventAtUtc;
    private double _wheelAccelerationFactor;
    private const double WheelBasePixels = 58.0;

    private bool IsChatScrollInteractionActive()
    {
        try
        {
            var sv = this.FindControl<ScrollViewer>("ChatScroll");
            if (sv == null) return false;
            if (_scrollbarPressedActive || DateTime.UtcNow < _scrollbarInteractionUntilUtc) return true;
            var anyThumbHot = sv.GetVisualDescendants().OfType<Thumb>().Any(t => t.IsPointerOver);
            if (anyThumbHot) return true;
            var anyBarHot = sv.GetVisualDescendants().OfType<ScrollBar>().Any(sb => sb.IsPointerOver);
            return anyBarHot;
        }
        catch { return false; }
    }

    private bool IsSourceWithinChatScrollBar(object? source, out string element)
    {
        element = "unknown";
        try
        {
            if (source is Visual v)
            {
                var sv = v.FindAncestorOfType<ScrollViewer>();
                if (sv?.Name == "ChatScroll")
                {
                    if (v.FindAncestorOfType<Thumb>() != null) { element = "Thumb"; return true; }
                    if (v.FindAncestorOfType<ScrollBar>() != null) { element = "ScrollBar"; return true; }
                }
            }
        }
        catch { }
        return false;
    }

    // Called from ViewModel before removing an item to preserve scroll position when not stuck to bottom
    public void PreserveScrollOnRemoval()
    {
        try
        {
            var sv = this.FindControl<ScrollViewer>("ChatScroll");
            if (sv == null) return;
            if (_stickToBottom) return;
            CancelChatScrollAnimation();
            var bottomGap = Math.Max(0, sv.Extent.Height - sv.Offset.Y - sv.Viewport.Height);
            SafeUiLog($"PreserveScrollOnRemoval: bottomGap snapshot={bottomGap:F1}");
            _ = Dispatcher.UIThread.InvokeAsync(() =>
            {
                try
                {
                    sv.UpdateLayout();
                    var targetY = Math.Max(0, sv.Extent.Height - sv.Viewport.Height - bottomGap);
                    SafeUiLog($"PreserveScrollOnRemoval: set offsetY -> {targetY:F1} (extentH={sv.Extent.Height:F1}, viewportH={sv.Viewport.Height:F1})");
                    sv.Offset = new Vector(sv.Offset.X, targetY);
                }
                catch { }
            });
        }
        catch { }
    }

    // Allow dragging the window by the custom drag bar at the top
    private void DragBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            if (WindowDragHelper.TryBeginMoveDrag(this, e))
            {
                e.Handled = true;
                return;
            }
        }
        catch { }
    }

    // Toggle visibility/width of the Left panel (contacts). Nav rail is a separate column and always visible.
    private void ToggleLeftPanel_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var s2 = AppServices.Settings.Settings;
            var grid = this.FindControl<Grid>("BodyGrid");
            var leftRoot = this.FindControl<Grid>("LeftPanelRoot");
            var dividerContactsChat = grid?.ColumnDefinitions.Count >= 3 ? grid.ColumnDefinitions[2] : null;
            if (grid?.ColumnDefinitions is { Count: >= 4 })
            {
                var contactsCol = grid.ColumnDefinitions[1];
                if (_leftColumnOriginalMinWidthDefinition is null)
                    _leftColumnOriginalMinWidthDefinition = contactsCol.MinWidth;
                double current = contactsCol.Width.Value;
                bool willCollapse = current > 0.1;
                double target = willCollapse ? 0.0 : Math.Max(_leftPanelLastWidth ?? (s2.MainLeftWidth ?? 280.0), 200.0);
                if (willCollapse) _leftPanelLastWidth = current;

                var anim = AnimateColumnWidth(contactsCol, target);
                if (dividerContactsChat != null)
                    dividerContactsChat.Width = (target <= 0.1) ? new GridLength(0) : new GridLength(1);
                if (target <= 0.1)
                {
                    contactsCol.MinWidth = 0;
                    grid.ColumnDefinitions[3].Width = new GridLength(1, GridUnitType.Star);
                }
                else
                {
                    contactsCol.MinWidth = _leftColumnOriginalMinWidthDefinition ?? contactsCol.MinWidth;
                }
                if (leftRoot != null)
                {
                    if (_leftPanelOriginalMinWidth is null) _leftPanelOriginalMinWidth = leftRoot.MinWidth;
                    leftRoot.IsVisible = target > 0.0;
                    leftRoot.MinWidth = (target <= 0.1) ? 0.0 : (_leftPanelOriginalMinWidth ?? leftRoot.MinWidth);
                }
                s2.MainLeftWidth = (target > 0.1) ? target : s2.MainLeftWidth; // don't override stored width with 0
                grid.InvalidateMeasure();
                grid.InvalidateArrange();
                _ = anim.ContinueWith(_ => Dispatcher.UIThread.Post(NormalizeCentralLayout));
            }
            _ = System.Threading.Tasks.Task.Run(() => AppServices.Settings.Save(AppServices.Passphrase));
        }
        catch { }
    }

    // Open the avatar context menu on click
    private void UserAvatar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            var props = e.GetCurrentPoint(this).Properties;
            if (props.IsRightButtonPressed || props.IsLeftButtonPressed)
            {
                if (sender is Border b && b.ContextMenu is ContextMenu cm)
                {
                    cm.PlacementTarget = b;
                    cm.Open(b);
                    e.Handled = true;
                    try { InteractionLogger.Log("[AvatarMenu] Opened"); } catch { }
                }
                if (props.IsRightButtonPressed)
                    try { InteractionLogger.Log("[AvatarMenu] Open requested (right-click)"); } catch { }
                else
                    try { InteractionLogger.Log("[AvatarMenu] Open requested (left-click)"); } catch { }
            }
        }
        catch { }
    }

    // Presence flags used by the avatar menu checks
    public bool IsOnline { get; private set; } = true;
    public bool IsAway { get; private set; }
    public bool IsDnd { get; private set; }
    public bool IsOffline { get; private set; }
    public string CurrentPresenceText
        => IsOnline ? "Online" : IsAway ? "Idle" : IsDnd ? "Do Not Disturb" : "Invisible";

    private void SetPresence(bool online, bool away, bool dnd, bool offline)
    {
        try
        {
            IsOnline = online; IsAway = away; IsDnd = dnd; IsOffline = offline;
            // Notify bindings
            RaisePropChanged(nameof(IsOnline));
            RaisePropChanged(nameof(IsAway));
            RaisePropChanged(nameof(IsDnd));
            RaisePropChanged(nameof(IsOffline));
            RaisePropChanged(nameof(CurrentPresenceText));
            // Persist to settings and broadcast to peers
            try
            {
                var status = online ? Models.PresenceStatus.Online : away ? Models.PresenceStatus.Idle : dnd ? Models.PresenceStatus.DoNotDisturb : Models.PresenceStatus.Invisible;
                if (AppServices.Settings.Settings.Status != status)
                {
                    AppServices.Settings.Settings.Status = status;
                    AppServices.Settings.Save(AppServices.Passphrase);
                }
                Utilities.Logger.Log($"Presence set to {status}");
                try { InteractionLogger.Log($"[AvatarMenu] Presence set to {status}"); } catch { }
                BroadcastPresence(status);
            }
            catch { }
        }
        catch { }
    }

    private void SetStatusOnline_Click(object? sender, RoutedEventArgs e) => SetStatusOnlineCommand.Execute(null);
    private void SetStatusAway_Click(object? sender, RoutedEventArgs e) => SetStatusAwayCommand.Execute(null);
    private void SetStatusDnd_Click(object? sender, RoutedEventArgs e) => SetStatusDndCommand.Execute(null);
    private void SetStatusOffline_Click(object? sender, RoutedEventArgs e) => SetStatusOfflineCommand.Execute(null);

    private static void BroadcastPresence(Models.PresenceStatus status)
    {
        try
        {
            // Use fast path to active sessions only
            Zer0Talk.Services.AppServices.Network.BroadcastPresenceToActiveSessions(status);
        }
        catch { }
    }

    // Presence duration support
    private System.Threading.CancellationTokenSource? _presenceCts;
    private Models.PresenceStatus? _presenceRestoreTarget;
    // Original MinWidth values for side columns so we can restore after collapse
    private double? _leftColumnOriginalMinWidthDefinition;
    private bool _compactWindowBoundsCaptured;
    private double? _preCompactWindowWidth;
    private double _preCompactMinWidth;
    private double _preCompactMinHeight;
    private double _preCompactMaxWidth;

    private void StatusDuration_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is not MenuItem mi) return;
            var parentMi = mi.GetVisualAncestors().OfType<MenuItem>().Skip(1).FirstOrDefault();
            var statusLabel = (parentMi?.Header as string) ?? "Online";
            var tag = (mi.Tag as string) ?? string.Empty;
            var parameter = string.IsNullOrWhiteSpace(tag) ? null : $"{statusLabel}|{tag}";
            if (parameter != null) StatusDurationCommand.Execute(parameter);
        }
        catch { }
    }

    private void ApplyPresence(Models.PresenceStatus status)
    {
        switch (status)
        {
            case Models.PresenceStatus.Online: SetPresence(true, false, false, false); break;
            case Models.PresenceStatus.Idle: SetPresence(false, true, false, false); break;
            case Models.PresenceStatus.DoNotDisturb: SetPresence(false, false, true, false); break;
            case Models.PresenceStatus.Invisible: SetPresence(false, false, false, true); break;
            default: SetPresence(true, false, false, false); break;
        }
    }

    private async void CopyUid_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var uid = Zer0Talk.Services.AppServices.Identity.UID ?? string.Empty;
            if (string.IsNullOrWhiteSpace(uid)) return;
            var cb = this.Clipboard;
            if (cb != null)
            {
                await cb.SetTextAsync(uid);
                try { InteractionLogger.Log("[AvatarMenu] Copied UID"); } catch { }
            }
        }
        catch { }
    }

    private async void CopyContactUid_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var uid = (sender as MenuItem)?.CommandParameter as string;
            if (string.IsNullOrWhiteSpace(uid)) return;

            var lifetime = Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            var clipboard = lifetime?.MainWindow?.Clipboard ?? this.Clipboard;
            if (clipboard != null)
            {
                await clipboard.SetTextAsync(uid);
                try { InteractionLogger.Log("[Contacts] Copied UID"); } catch { }
            }
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, sender);
        }
    }

    private async void CopySelectedContactKey_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (DataContext is not MainWindowViewModel vm) return;
            var c = vm.SelectedContact;
            if (c == null) return;
            // Prefer observed peer pubkey via PeerManager; fallback to expected key on contact
            string? hex = null;
            try
            {
                var peer = AppServices.Peers.Peers.FirstOrDefault(x => string.Equals(x.UID, c.UID, StringComparison.OrdinalIgnoreCase));
                hex = peer?.PublicKeyHex;
            }
            catch { }
            if (string.IsNullOrWhiteSpace(hex)) hex = c.ExpectedPublicKeyHex;
            if (string.IsNullOrWhiteSpace(hex)) return;
            var lifetime = Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
            if (lifetime?.MainWindow?.Clipboard != null)
                await lifetime.MainWindow.Clipboard.SetTextAsync(hex);
            try { InteractionLogger.Log("[FullProfile] Copied public key"); } catch { }
        }
        catch { }
    }



    public new event PropertyChangedEventHandler? PropertyChanged;
    private void RaisePropChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    // [LAYOUT] Restore geometry using lightweight cache; fallback to previous settings values; ensure visible on current monitors.
    private void RestoreLayoutFromCacheOrSettings(WindowStateSettings s)
    {
        _layoutAutosave?.BeginRestore();
        double w = Width, h = Height;
        var pos = Position;
        try
        {
            var compactMode = IsCompactModeEnabled();
            if (compactMode)
            {
                MinWidth = CompactWindowWidth;
                MinHeight = CompactWindowMinHeight;
            }

            var cached = LayoutCache.Load(GetMainWindowLayoutCacheKey());
            if (cached is not null)
            {
                if (cached.Width is double cw && cw > 0) w = cw;
                if (cached.Height is double ch && ch > 0) h = ch;
                if (cached.X is double cx && cached.Y is double cy) pos = new PixelPoint((int)cx, (int)cy);
                if (cached.State is int cst) WindowState = (WindowState)cst;
            }
            else if (compactMode)
            {
                w = CompactWindowWidth;
            }
            else
            {
                // One-time migration path: use previous settings values if present
                if (s.Width is double sw && sw > 0) w = sw;
                if (s.Height is double sh && sh > 0) h = sh;
                if (s.X is double sx && s.Y is double sy) pos = new PixelPoint((int)sx, (int)sy);
                if (s.State is int st) WindowState = (WindowState)st;
            }
        }
        catch { }
        WindowBoundsHelper.EnsureVisible(this, ref w, ref h, ref pos);
        Width = w; Height = h; Position = pos;
        _layoutAutosave?.EndRestore();
    }
    // [LAYOUT] Save current geometry to cache on close only; keep panel widths persisted via settings separately.
    private void SaveLayoutAndPanels(WindowStateSettings s)
    {
        try
        {
            // Save geometry to cache file (not settings.p2e)
            _layoutAutosave?.SaveNow();
        }
        catch { }
        // Persist panel widths (this is not window geometry and remains in settings)
        try
        {
            var grid = this.FindControl<Grid>("BodyGrid");
            if (grid?.ColumnDefinitions is { Count: >= 4 })
            {
                var currentLeft = grid.ColumnDefinitions[1].Width.Value; // contacts
                // Persist left width only when expanded
                if (currentLeft > 0.1)
                {
                    AppServices.Settings.Settings.MainLeftWidth = currentLeft;
                }
                // Right panel is a popup now; no column width to persist.
            }
            _ = System.Threading.Tasks.Task.Run(() => AppServices.Settings.Save(AppServices.Passphrase));
        }
        catch { }
    }

    private async Task FlushSelectedConversationReadStateAfterActivationAsync()
    {
        try
        {
            // Let the native taskbar restore/activation complete before doing synchronous read-state I/O.
            await Task.Delay(250).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (!IsVisible || !IsActive || WindowState == WindowState.Minimized) return;
                    if (DataContext is MainWindowViewModel vm)
                    {
                        vm.FlushSelectedConversationReadState();
                    }
                }
                catch { }
            }, DispatcherPriority.Background);
        }
        catch { }
    }

    private void FlushConversationReadStateForTransition()
    {
        try
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.FlushSelectedConversationReadState();
            }
        }
        catch { }
    }

    private void OnMainWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        try
        {
            // Always save layout first, regardless of minimize to tray behavior
            if (AppServices.Settings.Settings.MainWindow is { } s)
            {
                // Save geometry to cache and persist panel widths to settings
                SaveLayoutAndPanels(s);
            }
            
            // Consume shutdown request as a one-shot so normal close-to-tray behavior
            // still works for subsequent user-initiated close actions.
            var shutdownRequested = AppServices.IsShutdownRequested;
            if (shutdownRequested)
            {
                AppServices.IsShutdownRequested = false;
            }

            // Check if minimize to tray is enabled
            var settings = AppServices.Settings.Settings;
            if (!shutdownRequested && settings.MinimizeToTray && settings.ShowInSystemTray)
            {
                // Cancel the close event and hide window instead
                e.Cancel = true;
                this.Hide();
                
                // Change shutdown mode to prevent app from exiting when main window is hidden
                try
                {
                    if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
                    {
                        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    }
                }
                catch { }
                
                // Log the action for debugging
                try 
                { 
                    Utilities.Logger.Log("MainWindow: Minimized to tray instead of closing");
                    InteractionLogger.Log("[MainWindow] Minimized to tray instead of closing");
                } 
                catch { }
                
                return; // Don't perform shutdown - app continues running in tray
            }

            FlushConversationReadStateForTransition();
            // Stop producers before waiting for queued contact writes, so no new save is queued afterward.
            try { AppServices.Shutdown(); } catch { }
            if (!AppServices.Contacts.FlushPendingSaves())
            {
                Logger.Warning("One or more queued contact saves failed during shutdown.", source: nameof(MainWindow), categoryOverride: "contacts");
            }
        }
        catch { }
        finally
        {
            try { AppServices.ContactRequests.RequestReceived -= OnInviteRequestReceived; } catch { }
            try { AppServices.ContactRequests.PendingChanged -= OnInvitePendingChangedForToast; } catch { }
            _inviteToastEventsHooked = false;
            try
            {
                _inviteToastWindow?.Close();
            }
            catch { }
            finally
            {
                _inviteToastWindow = null;
                _inviteToastBorder = null;
                _inviteToastTitle = null;
                _inviteToastBody = null;
                _inviteToastViewBtn = null;
                _inviteToastDismissBtn = null;
            }
        }
    }

    
    private void Settings_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        // Open inline settings overlay instead of separate window
        ShowSettingsOverlay();
    }

    private void SettingsMenu_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            if (sender is Button b && b.ContextMenu != null)
            {
                b.ContextMenu.PlacementTarget = b;
                b.ContextMenu.Open(b);
                e.Handled = true;
            }
        }
        catch { }
    }

    private void SettingsMenu_AllSettings_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ShowSettingsOverlay();
    }

    private async void SwitchProfile_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var switcher = new ProfileSwitcherWindow { Topmost = true };
        await switcher.ShowDialog(this);
    }

    private void SettingsMenu_Monitoring_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Monitoring_Click(sender, e);
    }

    private void SettingsMenu_DiscoveredPeers_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Network_Click(sender, e);
    }

    private void SettingsMenu_ThemeEditor_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ThemeEditor_Click(sender, e);
    }

    private void ThemeEditor_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            // If Theme Editor is already open, bring it to focus
            if (_themeEditorWindow != null)
            {
                Logger.Log("[Theme Editor] Theme Editor already open, bringing to focus...", LogLevel.Info, categoryOverride: "ui");
                _themeEditorWindow.Activate();
                _themeEditorWindow.Focus();
                return;
            }

            Logger.Log("[Theme Editor] Opening Theme Editor window...", LogLevel.Info, categoryOverride: "ui");
            // Open Theme Editor in a separate window
            _themeEditorWindow = new ThemeEditorWindow();
            _themeEditorWindow.Closed += (s, ev) =>
            {
                Logger.Log("[Theme Editor] Theme Editor window closed", LogLevel.Info, categoryOverride: "ui");
                _themeEditorWindow = null;
            };
            _themeEditorWindow.Show(this);
            Logger.Log("[Theme Editor] Theme Editor window opened successfully", LogLevel.Info, categoryOverride: "ui");
        }
        catch (Exception ex)
        {
            Logger.Log($"[Theme Editor] Failed to open Theme Editor: {ex.Message}", LogLevel.Error, categoryOverride: "ui");
            ErrorLogger.LogException(ex, source: "ThemeEditor.Open");
            _themeEditorWindow = null;
        }
    }

    private void Monitoring_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Zer0Talk.Services.WindowManager.ShowSingleton<MonitoringWindow>();
    }

    private void DiscoveredPeers_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Zer0Talk.Services.WindowManager.ShowSingleton<DiscoveredPeersWindow>();
    }

    private void Logs_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Zer0Talk.Services.WindowManager.ShowSingleton<LogViewerWindow>();
    }

    private void OpenLogs_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try { Zer0Talk.Services.WindowManager.ShowSingleton<NetworkWindow>()?.SwitchToTab("Logging"); } catch { }
    }

    private void Home_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try { ErrorLogger.LogException(new InvalidOperationException("[Restore] Home_Click invoked"), source: "Restore.MainWindow"); } catch { }
        // For now, Home focuses the chat center; extend to switch views if needed
        try { this.Focus(); } catch { }
    }

    // Opens the Network window (Peers/Network settings). Bound to multiple Buttons via Click in XAML.
    private void Network_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        try
        {
            Zer0Talk.Services.WindowManager.ShowSingleton<DiscoveredPeersWindow>()?.Activate();
        }
        catch (Exception ex)
        {
            try { Logger.Log($"Network_Click failed: {ex.Message}"); } catch { }
        }
    }

    private void AddContact_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var w = new AddContactWindow();
        w.Show(this);
    }

    // Ensure right-clicking a contact doesn't crash; log detailed info to error.txt and select item under cursor.
    private void ContactsList_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        try
        {
            // Trace entry
            SafeLogContextTrace("ContactsList_ContextRequested: enter", e.Source);
            if (IsAnyContextMenuOpen()) { e.Handled = true; return; }
            if ((DateTime.UtcNow - _lastContextMenuOpenedAtUtc) <= TimeSpan.FromMilliseconds(250)) { e.Handled = true; return; }
            var lb = this.FindControl<ListBox>("ContactsList");
            if (lb is null) return;

            // Determine the item under mouse and select it so context menu acts on the correct contact.
            if (e.Source is Avalonia.Visual visual)
            {
                var container = visual.FindAncestorOfType<ListBoxItem>();
                if (container?.DataContext is Contact contact)
                {
                    lb.SelectedItem = contact;
                    SafeLogContextTrace($"ContactsList_ContextRequested: selected {contact.UID}", e.Source);
                }
            }

            // Try to open the item's own ContextMenu if present in the template.
            // Our template places the ContextMenu on the inner Border.contact-card, so search upward for a Border with a ContextMenu.
            try
            {
                if (e.Source is Avalonia.Visual src)
                {
                    var borderWithMenu = (e.Source as Border) ?? src.FindAncestorOfType<Border>();
                    if (borderWithMenu?.ContextMenu != null)
                    {
                        try { if (DataContext is MainWindowViewModel vm) vm.BeginSelectionFreeze(); } catch { }
                        void OnClosed(object? _, EventArgs __)
                        {
                            try { if (DataContext is MainWindowViewModel vm2) vm2.EndSelectionFreeze(); } catch { }
                            try { if (borderWithMenu.ContextMenu != null) borderWithMenu.ContextMenu.Closed -= OnClosed; } catch { }
                        }
                        try { borderWithMenu.ContextMenu.Closed += OnClosed; } catch { }
                        borderWithMenu.ContextMenu.PlacementTarget = borderWithMenu;
                        borderWithMenu.ContextMenu.Open(borderWithMenu);
                        _lastContextMenuOpenedAtUtc = DateTime.UtcNow;
                        e.Handled = true;
                        SafeLogContextTrace("ContactsList_ContextRequested: opened ContextMenu", e.Source);
                        return;
                    }
                }
            }
            catch (Exception inner)
            {
                // Log but do not block context action
                SafeLogContextError(inner, e.Source);
            }
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, e.Source);
        }
    }

    // Handles context requests directly on the contact card border. Ensures selection and opens the menu.
    private void ContactCard_ContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        try
        {
            SafeLogContextTrace("ContactCard_ContextRequested: enter", sender);
            if (IsAnyContextMenuOpen()) { e.Handled = true; return; }
            if ((DateTime.UtcNow - _lastContextMenuOpenedAtUtc) <= TimeSpan.FromMilliseconds(250)) { e.Handled = true; return; }
            var lb = this.FindControl<ListBox>("ContactsList");
            if (lb is null) return;
            if (sender is not Border card) return;

            // Find the ListBoxItem and ensure selection
            var item = card.FindAncestorOfType<ListBoxItem>();
            if (item?.DataContext is Contact contact)
            {
                lb.SelectedItem = contact;
                SafeLogContextTrace($"ContactCard_ContextRequested: selected {contact.UID}", sender);
                
                // Open the ListBoxItem's context menu
                var menu = item?.ContextMenu ?? card.ContextMenu;
                if (menu != null)
                {
                    try { if (DataContext is MainWindowViewModel vm) vm.BeginSelectionFreeze(); } catch { }
                    void OnClosed(object? _, EventArgs __)
                    {
                        try { if (DataContext is MainWindowViewModel vm2) vm2.EndSelectionFreeze(); } catch { }
                        try { menu.Closed -= OnClosed; } catch { }
                    }
                    try { menu.Closed += OnClosed; } catch { }
                    menu.PlacementTarget = menu == item?.ContextMenu ? item : card;
                    menu.Open(menu.PlacementTarget);
                    _lastContextMenuOpenedAtUtc = DateTime.UtcNow;
                    e.Handled = true;
                    SafeLogContextTrace("ContactCard_ContextRequested: opened ContextMenu", sender);
                }
            }
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, sender);
        }
    }

    // Pointer-level hook: on right-button press, select the item under cursor and open its context menu.
    private void ContactsList_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            var props = e.GetCurrentPoint(this).Properties;
            var isRight = props.IsRightButtonPressed;
            var isLeft = props.IsLeftButtonPressed;
            if (!isRight && !isLeft) return;
            if (isRight) SafeLogContextTrace("ContactsList_PointerPressed: right button", e.Source);

            if (IsAnyContextMenuOpen()) { e.Handled = true; return; }
            if ((DateTime.UtcNow - _lastContextMenuOpenedAtUtc) <= TimeSpan.FromMilliseconds(250)) { e.Handled = true; return; }

            var lb = this.FindControl<ListBox>("ContactsList");
            if (lb is null) return;

            // Resolve contact from event source
            Contact? contact = null;
            Border? anchor = null;
            if (e.Source is Avalonia.Visual v)
            {
                (contact, anchor) = ResolveContactFromSource(v);
            }

            SafeLogContextTrace($"ContactsList_PointerPressed: resolve={(contact?.UID ?? "<null>")}", e.Source);

            // No group headers remain

            if (contact != null)
            {
                // Prevent further default processing that might be crashing; perform selection/menu open deferred.
                e.Handled = true;
                Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        var lb2 = this.FindControl<ListBox>("ContactsList") ?? lb;
                        if (lb2 != null)
                        {
                            var wasAlreadySelected = ReferenceEquals(lb2.SelectedItem, contact);
                            lb2.SelectedItem = contact;
                            SafeLogContextTrace($"ContactsList_PointerPressed: selected {contact.UID}", e.Source);

                            // SelectionChanged does not run when the active contact is clicked again.
                            if (isLeft && wasAlreadySelected && !IsCompactModeEnabled() && IsActive && DataContext is MainWindowViewModel vm)
                            {
                                vm.FlushSelectedConversationReadState();
                            }

                            if (isLeft && IsCompactModeEnabled())
                            {
                                OpenOrFocusCompactConversationWindow(contact.UID, contact.DisplayName);
                                SafeLogContextTrace("ContactsList_PointerPressed: opened compact conversation window", e.Source);
                            }
                        }
                        if (isRight)
                        {
                            var target = anchor ?? (lb2?.SelectedItem is not null ? (lb2.ContainerFromItem(lb2.SelectedItem) as ListBoxItem)?.FindDescendantOfType<Border>() : null);
                            if (target?.ContextMenu != null)
                            {
                                try { if (DataContext is MainWindowViewModel vm) vm.BeginSelectionFreeze(); } catch { }
                                void OnClosed(object? _, EventArgs __)
                                {
                                    try { if (DataContext is MainWindowViewModel vm2) vm2.EndSelectionFreeze(); } catch { }
                                    try { target.ContextMenu.Closed -= OnClosed; } catch { }
                                }
                                try { target.ContextMenu.Closed += OnClosed; } catch { }
                                target.ContextMenu.PlacementTarget = target;
                                target.ContextMenu.Open(target);
                                _lastContextMenuOpenedAtUtc = DateTime.UtcNow;
                                SafeLogContextTrace("ContactsList_PointerPressed: opened ContextMenu", e.Source);
                            }
                        }
                    }
                    catch (Exception ex2)
                    {
                        SafeLogContextError(ex2, e.Source);
                    }
                });
            }
            else { SafeLogContextTrace("ContactsList_PointerPressed: failed to resolve contact", e.Source); }
            // Post a deferred trace to capture the selection index after the press is processed
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var lb2 = this.FindControl<ListBox>("ContactsList");
                    string suid = "", sname = "";
                    if (lb2?.SelectedItem is Contact sc) { suid = sc.UID; sname = sc.DisplayName; }
                    SafeLogContextTrace($"ContactsList_PointerPressed[Deferred]: SelIndex={lb2?.SelectedIndex} uid={suid} name={sname}", sender);
                }
                catch (Exception ex2) { SafeLogContextError(ex2, sender); }
            });
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, e.Source);
        }
    }

    // Trace helper to force-create error.txt in AppData and log right-click flow (non-exceptional).
    private static void SafeLogContextTrace(string message, object? source)
    {
        try
        {
            string sourceType = source?.GetType().FullName ?? "<null>";
            int selectedIndex = -1, itemsCount = -1;
            try
            {
                var app = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime);
                var main = app?.MainWindow as MainWindow;
                var list = main?.FindControl<ListBox>("ContactsList");
                if (list != null)
                {
                    selectedIndex = list.SelectedIndex;
                    itemsCount = (list.Items as System.Collections.ICollection)?.Count ?? -1;
                }
            }
            catch { }

            var now = DateTime.Now.ToString("O");
            var line = $"TRACE {message} | Source={sourceType} | SelIndex={selectedIndex} Items={itemsCount} @ {now}";
            try { Zer0Talk.Utilities.ErrorLogger.LogException(new InvalidOperationException(line), source: "Trace"); } catch { }
        }
        catch { }
    }

    // Error logger: writes exception details near the executable (error.txt) and mirrors to Logger/ErrorLogger.
    private static void SafeLogContextError(Exception ex, object? source)
    {
        try
        {
            string sourceType = source?.GetType().FullName ?? "<null>";
            int selectedIndex = -1, itemsCount = -1;
            string selUid = string.Empty, selName = string.Empty;
            try
            {
                var app = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime);
                var main = app?.MainWindow as MainWindow;
                var list = main?.FindControl<ListBox>("ContactsList");
                if (list != null)
                {
                    selectedIndex = list.SelectedIndex;
                    itemsCount = (list.Items as System.Collections.ICollection)?.Count ?? -1;
                    if (list.SelectedItem is Contact sc) { selUid = sc.UID; selName = sc.DisplayName; }
                }
            }
            catch { }

            var now = DateTime.Now.ToString("O");
            try { Zer0Talk.Utilities.ErrorLogger.LogException(ex, source: $"UI.Context {sourceType} [{now}] Sel={selectedIndex}/{itemsCount} uid={selUid} name={selName}"); } catch { }
            try { Logger.Log($"ERROR: {ex.Message}"); } catch { }
            try { ErrorLogger.LogException(ex, source: sourceType); } catch { }
        }
        catch { /* never throw from logger */ }
    }

    // Try to resolve the Contact and a reasonable anchor Border from an event source visual.
    private static (Contact? contact, Border? anchor) ResolveContactFromSource(Avalonia.Visual v)
    {
        Contact? contact = null;
        Border? anchor = null;
        try
        {
            if (v is Control ctrl && ctrl.DataContext is Contact dc)
            {
                contact = dc;
            }
            // Only contacts are present in the list
            if (contact is null)
            {
                var item = v.FindAncestorOfType<ListBoxItem>();
                if (item?.DataContext is Contact c2) contact = c2;
                anchor = item?.FindDescendantOfType<Border>();
            }
            if (anchor is null)
            {
                anchor = (v as Border) ?? v.FindAncestorOfType<Border>();
            }
        }
        catch { }
        return (contact, anchor);
    }

    // Wire tunneling/bubbling handlers for robust diagnostics even if templates change
    private void HookContactsDiagnostics()
    {
        try
        {
            var lb = this.FindControl<ListBox>("ContactsList");
            if (lb is null) return;
            // Prevent double-wiring if Opened fires multiple times
            lb.AddHandler(InputElement.PointerPressedEvent, ContactsList_PointerPressedTrace, RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
            lb.AddHandler(ContextRequestedEvent, ContactsList_ContextRequestedTrace, RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
            // Ensure main selection/open handler runs once at Bubble stage (even if inner elements handled it)
            lb.AddHandler(InputElement.PointerPressedEvent, ContactsList_PointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
            lb.AddHandler(ContextRequestedEvent, ContactsList_ContextRequested, RoutingStrategies.Bubble, handledEventsToo: true);
            // Extra: stage-specific traces to understand selection timing
            lb.AddHandler(InputElement.PointerPressedEvent, ContactsList_PointerPressedTunnel, RoutingStrategies.Tunnel, handledEventsToo: true);
            lb.AddHandler(InputElement.PointerPressedEvent, ContactsList_PointerPressedBubble, RoutingStrategies.Bubble, handledEventsToo: true);
            lb.AddHandler(InputElement.PointerReleasedEvent, ContactsList_PointerReleasedBubble, RoutingStrategies.Bubble, handledEventsToo: true);
            lb.SelectionChanged += ContactsList_SelectionChangedTrace;
            SafeLogContextTrace("HookContactsDiagnostics: attached handlers", lb);
            try { WriteSettingsLog("[Restore] MainWindow: reattached full Contacts diagnostics and handlers"); } catch { }
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, this);
        }
    }

    // Stage-specific pointer diagnostics
    private void ContactsList_PointerPressedTunnel(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            var lb = this.FindControl<ListBox>("ContactsList");
            var pos = lb is null ? default : e.GetPosition(lb);
            var props = e.GetCurrentPoint(this).Properties;
            var btn = props.IsRightButtonPressed ? "Right" : props.IsLeftButtonPressed ? "Left" : props.IsMiddleButtonPressed ? "Middle" : "Other";
            string uid = "", name = "";
            if (e.Source is Avalonia.Visual v)
            {
                var item = v.FindAncestorOfType<ListBoxItem>();
                if (item?.DataContext is Contact c) { uid = c.UID; name = c.DisplayName; }
            }
            SafeLogContextTrace($"ContactsList_PointerPressed[Tunnel]: {btn} at ({pos.X:0.0},{pos.Y:0.0}) uid={uid} name={name}", e.Source);
        }
        catch (Exception ex) { SafeLogContextError(ex, e.Source); }
    }

    private void ContactsList_PointerPressedBubble(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            var lb = this.FindControl<ListBox>("ContactsList");
            var pos = lb is null ? default : e.GetPosition(lb);
            var props = e.GetCurrentPoint(this).Properties;
            var btn = props.IsRightButtonPressed ? "Right" : props.IsLeftButtonPressed ? "Left" : props.IsMiddleButtonPressed ? "Middle" : "Other";
            string uid = "", name = "";
            if (e.Source is Avalonia.Visual v)
            {
                var item = v.FindAncestorOfType<ListBoxItem>();
                if (item?.DataContext is Contact c) { uid = c.UID; name = c.DisplayName; }
            }
            SafeLogContextTrace($"ContactsList_PointerPressed[Bubble]: {btn} at ({pos.X:0.0},{pos.Y:0.0}) uid={uid} name={name}", e.Source);
        }
        catch (Exception ex) { SafeLogContextError(ex, e.Source); }
    }

    private void ContactsList_PointerReleasedBubble(object? sender, PointerReleasedEventArgs e)
    {
        try
        {
            var lb = this.FindControl<ListBox>("ContactsList");
            var pos = lb is null ? default : e.GetPosition(lb);
            string uid = "", name = "";
            if (e.Source is Avalonia.Visual v)
            {
                var item = v.FindAncestorOfType<ListBoxItem>();
                if (item?.DataContext is Contact c) { uid = c.UID; name = c.DisplayName; }
            }
            SafeLogContextTrace($"ContactsList_PointerReleased[Bubble]: at ({pos.X:0.0},{pos.Y:0.0}) uid={uid} name={name}", e.Source);
            // Also post a deferred trace to capture selection after the event completes
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var lb2 = this.FindControl<ListBox>("ContactsList");
                    string suid = "", sname = "";
                    if (lb2?.SelectedItem is Contact sc) { suid = sc.UID; sname = sc.DisplayName; }
                    SafeLogContextTrace($"ContactsList_PointerReleased[Deferred]: SelIndex={lb2?.SelectedIndex} uid={suid} name={sname}", sender);
                }
                catch (Exception ex2) { SafeLogContextError(ex2, sender); }
            });
        }
        catch (Exception ex) { SafeLogContextError(ex, e.Source); }
    }

    // Trace any pointer press on contacts list (left/right/middle) with coordinates and contact under cursor
    private void ContactsList_PointerPressedTrace(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            var lb = this.FindControl<ListBox>("ContactsList");
            var pos = lb is null ? default : e.GetPosition(lb);
            var props = e.GetCurrentPoint(this).Properties;
            var btn = props.IsRightButtonPressed ? "Right" : props.IsLeftButtonPressed ? "Left" : props.IsMiddleButtonPressed ? "Middle" : "Other";
            string uid = "", name = "";
            if (e.Source is Avalonia.Visual v)
            {
                var item = v.FindAncestorOfType<ListBoxItem>();
                if (item?.DataContext is Contact c)
                { uid = c.UID; name = c.DisplayName; }
            }
            SafeLogContextTrace($"ContactsList_PointerPressedTrace: {btn} at ({pos.X:0.0},{pos.Y:0.0}) uid={uid} name={name}", e.Source);
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, e.Source);
        }
    }

    // Trace context menu requests regardless of Border hookup
    private void ContactsList_ContextRequestedTrace(object? sender, ContextRequestedEventArgs e)
    {
        try { SafeLogContextTrace("ContactsList_ContextRequestedTrace: enter", e.Source); }
        catch (Exception ex) { SafeLogContextError(ex, e.Source); }
    }

    // Trace selection changes with new UID/index
    private void ContactsList_SelectionChangedTrace(object? sender, SelectionChangedEventArgs e)
    {
        try
        {
            var lb = this.FindControl<ListBox>("ContactsList");
            string uid = "", name = "";
            if (lb?.SelectedItem is Contact c) { uid = c.UID; name = c.DisplayName; }
            SafeLogContextTrace($"ContactsList_SelectionChangedTrace: index={lb?.SelectedIndex} uid={uid} name={name}", sender);
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, sender);
        }
    }

    // Open full profile on double-tap for simulated contacts only
    private void ContactCard_DoubleTapped(object? sender, TappedEventArgs e)
    {
        try
        {
            var lb = this.FindControl<ListBox>("ContactsList");
            if (lb?.SelectedItem is not Contact c) return;

            if (IsCompactModeEnabled())
            {
                OpenOrFocusCompactConversationWindow(c.UID, c.DisplayName);
                SafeLogContextTrace("ContactCard_DoubleTapped: opened compact conversation window", sender);
                return;
            }

            if (c.IsSimulated)
            {
                if (DataContext is MainWindowViewModel vm)
                {
                    vm.ShowFullProfileCommand?.Execute(c.UID);
                    SafeLogContextTrace("ContactCard_DoubleTapped: opened profile for simulated", sender);
                }
            }
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, sender);
        }
    }

    private static string NormalizeUidKey(string uid)
    {
        if (string.IsNullOrWhiteSpace(uid)) return string.Empty;
        var trimmed = uid.Trim();
        const string prefix = "usr-";
        return trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? trimmed[prefix.Length..]
            : trimmed;
    }

    private void OpenOrFocusCompactConversationWindow(string uid, string? displayName)
    {
        try
        {
            var key = NormalizeUidKey(uid);
            if (string.IsNullOrWhiteSpace(key)) return;

            if (_compactConversationWindows.TryGetValue(key, out var existing))
            {
                try
                {
                    existing.WindowState = WindowState.Normal;
                    existing.Activate();
                    existing.Focus();
                    return;
                }
                catch
                {
                    _compactConversationWindows.Remove(key);
                }
            }

            var window = new CompactConversationWindow(key, displayName);
            window.Closed += (_, __) => _compactConversationWindows.Remove(key);
            _compactConversationWindows[key] = window;
            window.Show();
            window.Activate();
        }
        catch { }
    }

    private async void Lock_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        // Accident-proofing: show confirmation dialog when clicking the button
        // (hotkey usage bypasses this confirmation)
        try
        {
            var confirmed = await AppServices.Dialogs.ConfirmWarningWithAlternateActionAsync(
                "Lock & Log Out",
                "Are you sure you want to lock and log out?\n\nYou'll need to re-enter your passphrase to unlock.",
                "Lock & Log Out",
                "Cancel",
                "Just Shutdown",
                "Shuts down Zer0Talk without logging you out",
                () =>
                {
                    AppServices.IsShutdownRequested = true;
                    if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
                    {
                        lifetime.Shutdown();
                    }
                    else
                    {
                        AppServices.Shutdown();
                    }
                });
            
            if (confirmed)
            {
                FlushConversationReadStateForTransition();
                try { new Zer0Talk.Services.LockService().Lock(clearStoredCredentials: true); } catch { }
            }
        }
        catch
        {
            // If dialog fails, don't lock
        }
    }

    private TextBox? GetMessageInput()
    {
        try { return this.FindControl<TextBox>("MessageInput"); } catch { return null; }
    }

    private void InitializeMessageInputSizing()
    {
        try
        {
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var input = GetMessageInput();
                    if (input != null)
                    {
                        AdjustMessageInputHeight(input);
                        if (!_messageInputMarkdownHooksAttached)
                        {
                            input.PropertyChanged += MessageInput_PropertyChanged;
                            _messageInputMarkdownHooksAttached = true;
                        }
                    }
                }
                catch { }
            }, DispatcherPriority.Background);
        }
        catch { }
    }

    private System.Threading.CancellationTokenSource? _inputResizeCts;
    private DateTime _lastInputResize = DateTime.MinValue;
    private bool _messageInputMarkdownHooksAttached;

    private void MessageInputSelection_Changed(object? sender, EventArgs e)
    {
        try
        {
            if (sender is not TextBox input) return;
            SyncHybridMarkdownState(input);
        }
        catch { }
    }

    private void MessageInput_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        try
        {
            if (sender is not TextBox input) return;
            if (e.Property == TextBox.SelectionStartProperty || e.Property == TextBox.SelectionEndProperty)
            {
                SyncHybridMarkdownState(input);
            }
        }
        catch { }
    }


    private void MessageInput_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox input)
        {
            return;
        }

        SyncHybridMarkdownState(input);

        // Skip resize during active text selection to prevent freezing
        if (input.SelectionStart != input.SelectionEnd)
        {
            return;
        }

        try
        {
            // Throttle resize operations to prevent spam during typing
            var now = DateTime.UtcNow;
            if ((now - _lastInputResize).TotalMilliseconds < 50)
            {
                _inputResizeCts?.Cancel();
                _inputResizeCts = new System.Threading.CancellationTokenSource();
                var token = _inputResizeCts.Token;
                
                _ = System.Threading.Tasks.Task.Delay(50, token).ContinueWith(t =>
                {
                    if (!t.IsCanceled)
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            try
                            {
                                if (!token.IsCancellationRequested)
                                {
                                    AdjustMessageInputHeight(input);
                                    _lastInputResize = DateTime.UtcNow;
                                }
                            }
                            catch { }
                        }, DispatcherPriority.Background);
                    }
                }, token);
            }
            else
            {
                Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        AdjustMessageInputHeight(input);
                        _lastInputResize = DateTime.UtcNow;
                    }
                    catch { }
                }, DispatcherPriority.Background);
            }
        }
        catch { }
    }

    private void AdjustMessageInputHeight(TextBox input)
    {
        try
        {
            var maintainFollow = false;
            ScrollViewer? chatScroll = null;
            try
            {
                chatScroll = this.FindControl<ScrollViewer>("ChatScroll");
                if (chatScroll != null)
                {
                    maintainFollow = _stickToBottom || _followChat || IsAtBottom(chatScroll);
                }
                else
                {
                    maintainFollow = _stickToBottom || _followChat;
                }
            }
            catch
            {
                maintainFollow = _stickToBottom || _followChat;
            }

            var min = input.MinHeight > 0 ? input.MinHeight : ChatInputDefaultMinHeight;
            var max = input.MaxHeight > 0 && double.IsFinite(input.MaxHeight) ? input.MaxHeight : ChatInputDefaultMaxHeight;

            var previous = input.Height;
            // Only remeasure if we actually need to
            var width = input.Bounds.Width;
            if (width <= 0 && input.Parent is Control parent)
            {
                width = parent.Bounds.Width;
            }
            if (width <= 0)
            {
                width = 400; // fallback reasonable width
            }

            // Estimate height based on line count to avoid expensive measure
            var text = input.Text ?? string.Empty;
            var lineCount = Math.Max(1, text.Split('\n').Length);
            var estimatedHeight = lineCount * 20 + 16; // rough estimate
            var desired = Math.Max(estimatedHeight, min);

            var clamped = Math.Clamp(desired, min, max);
            if (!double.IsFinite(clamped))
            {
                clamped = max;
            }

            var shouldAdjust = double.IsNaN(previous) || Math.Abs(previous - clamped) > 0.1;
            if (shouldAdjust && maintainFollow)
            {
                _autoFollowGuardUntilUtc = DateTime.UtcNow.Add(AutoFollowGuardWindow);
            }

            if (shouldAdjust)
            {
                input.Height = clamped;
                if (maintainFollow)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        try
                        {
                            TryScrollChatToBottom(force: true);
                        }
                        catch { }
                    }, DispatcherPriority.Background);
                }
            }
            else
            {
                input.Height = previous;
            }
        }
        catch { }
    }







    private void MarkdownHeaderButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is Button button && button.ContextMenu != null)
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.Open(button);
                e.Handled = true;
            }
        }
        catch { }
    }

    private void MarkdownHeaderSize_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is MenuItem item && item.Tag is string levelText && int.TryParse(levelText, out var level))
            {
                if (level <= 0)
                {
                    MarkdownClearFormatting_Click(sender, e);
                    return;
                }

                ApplyComposerMarkdownFormat("header", level, sender);
            }
        }
        catch { }
    }

    private void MarkdownListMenuButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is Button button && button.ContextMenu != null)
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.Open(button);
                e.Handled = true;
            }
        }
        catch { }
    }

    private void MarkdownListBulleted_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("listbulleted", source: sender);
    }

    private void MarkdownListNumbered_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("listnumbered", source: sender);
    }

    private void MarkdownTableMenuButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is Button button && button.ContextMenu != null)
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.Open(button);
                e.Handled = true;
            }
        }
        catch { }
    }

    private void MarkdownInsertTable_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("table", source: sender);
    }

    private void MarkdownClearFormatting_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("clearformat", source: sender);
    }

    private void MarkdownEditBold_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("bold", source: sender);
    }

    private void MarkdownEditItalic_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("italic", source: sender);
    }

    private void MarkdownEditUnderline_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("underline", source: sender);
    }

    private void MarkdownEditStrike_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("strikethrough", source: sender);
    }

    private void MarkdownEditSpoiler_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("spoiler", source: sender);
    }

    private void MarkdownEditLink_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("link", source: sender);
    }

    private void MarkdownEditQuote_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("quote", source: sender);
    }

    private void MarkdownEditInlineCode_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("inlinecode", source: sender);
    }

    private void MarkdownEditCodeBlock_Click(object? sender, RoutedEventArgs e)
    {
        ApplyComposerMarkdownFormat("codeblock", source: sender);
    }

    private void MarkdownEditMiniEditor_Click(object? sender, RoutedEventArgs e)
    {
        OpenHybridMiniMarkdownEditor();
    }

    private void ApplyHeaderFormatting(int level, object? source)
    {
        try
        {
            var input = GetMessageInput();
            if (input is null) return;

            level = Math.Clamp(level, 1, 6);
            var headerPrefix = new string('#', level) + " ";
            var text = input.Text ?? string.Empty;
            var hasSelection = TryResolveMessageSelectionForFormatting(input, source, out var start, out var end);

            if (!hasSelection)
            {
                var (lineStart, lineEnd) = GetLineBounds(text, start);
                var line = text.Substring(lineStart, lineEnd - lineStart);

                TrySplitHeaderLine(line, out var baseContent, out var existingLevel);
                var lineReplacement = existingLevel == level
                    ? baseContent
                    : headerPrefix + baseContent;

                if (string.IsNullOrWhiteSpace(baseContent) && existingLevel != level)
                {
                    lineReplacement = headerPrefix;
                }

                var updated = text.Remove(lineStart, lineEnd - lineStart).Insert(lineStart, lineReplacement);
                input.Text = updated;

                var originalOffset = Math.Clamp(start - lineStart, 0, line.Length);
                var newCaret = lineStart + Math.Clamp(originalOffset, 0, lineReplacement.Length);
                input.SelectionStart = newCaret;
                input.SelectionEnd = newCaret;
                input.CaretIndex = newCaret;
                CaptureMessageSelectionSnapshot(input);
                input.Focus();
                return;
            }

            var selectedText = text.Substring(start, end - start);
            var normalized = selectedText.Replace("\r\n", "\n").Replace('\r', '\n');
            var endsWithBreak = normalized.EndsWith('\n');
            var lines = normalized.Split('\n');
            if (endsWithBreak && lines.Length > 0 && lines[^1].Length == 0)
            {
                lines = lines[..^1];
            }

            var hasNonEmptyLine = false;
            var allAlreadyAtRequestedLevel = true;
            for (var i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                {
                    continue;
                }

                hasNonEmptyLine = true;
                if (!TrySplitHeaderLine(lines[i], out _, out var existingLevel) || existingLevel != level)
                {
                    allAlreadyAtRequestedLevel = false;
                    break;
                }
            }

            for (var i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                {
                    continue;
                }

                TrySplitHeaderLine(lines[i], out var content, out _);
                lines[i] = allAlreadyAtRequestedLevel && hasNonEmptyLine
                    ? content
                    : headerPrefix + content;
            }

            var replacement = string.Join(Environment.NewLine, lines);
            if (endsWithBreak)
            {
                replacement += Environment.NewLine;
            }

            var updatedText = text.Remove(start, end - start).Insert(start, replacement);
            input.Text = updatedText;
            input.SelectionStart = start;
            input.SelectionEnd = start + replacement.Length;
            input.CaretIndex = start + replacement.Length;
            CaptureMessageSelectionSnapshot(input);
            input.Focus();
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, source);
        }
    }

    private void ApplyLinkFormatting(object? source)
    {
        try
        {
            var input = GetMessageInput();
            if (input is null) return;

            var text = input.Text ?? string.Empty;
            var hasSelection = TryResolveMessageSelectionForFormatting(input, source, out var start, out var end);

            if (hasSelection)
            {
                var selectedText = text.Substring(start, end - start);
                var replacement = $"[{selectedText}](https://example.com)";
                var updatedText = text.Remove(start, end - start).Insert(start, replacement);
                input.Text = updatedText;

                var urlStart = start + selectedText.Length + 3;
                const string defaultUrl = "https://example.com";
                input.SelectionStart = urlStart;
                input.SelectionEnd = urlStart + defaultUrl.Length;
                input.CaretIndex = input.SelectionEnd;
                CaptureMessageSelectionSnapshot(input);
            }
            else
            {
                const string placeholder = "link text";
                const string defaultUrl = "https://example.com";
                var insertion = $"[{placeholder}]({defaultUrl})";
                var updatedText = text.Insert(start, insertion);
                input.Text = updatedText;
                input.SelectionStart = start + 1;
                input.SelectionEnd = start + 1 + placeholder.Length;
                input.CaretIndex = input.SelectionEnd;
                CaptureMessageSelectionSnapshot(input);
            }

            input.Focus();
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, source);
        }
    }

    private void ApplyCodeBlockFormatting(object? source)
    {
        try
        {
            var input = GetMessageInput();
            if (input is null) return;

            var text = input.Text ?? string.Empty;
            _ = TryResolveMessageSelectionForFormatting(input, source, out var start, out var end);
            var selectionLength = end - start;
            var selectedText = selectionLength > 0 ? text.Substring(start, selectionLength) : "code";

            var normalized = selectedText.Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = normalized.Split('\n');
            var content = string.Join(Environment.NewLine, lines);

            var block = $"```{Environment.NewLine}{content}{Environment.NewLine}```";
            var needsLeading = RequiresLeadingNewline(text, start);
            var needsTrailing = RequiresTrailingNewline(text, end);
            var replacement = string.Concat(needsLeading ? Environment.NewLine : string.Empty,
                                            block,
                                            needsTrailing ? Environment.NewLine : string.Empty);

            var updated = text.Remove(start, selectionLength).Insert(start, replacement);
            input.Text = updated;
            var contentStart = start + (needsLeading ? Environment.NewLine.Length : 0) + 3 + Environment.NewLine.Length;
            input.SelectionStart = contentStart;
            input.SelectionEnd = contentStart + content.Length;
            input.CaretIndex = input.SelectionEnd;
            CaptureMessageSelectionSnapshot(input);
            input.Focus();
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, source);
        }
    }

    private void ApplyInlineFormatting(string prefix, string suffix, string placeholder, object? source)
    {
        try
        {
            var input = GetMessageInput();
            if (input is null) return;

            var text = input.Text ?? string.Empty;
            var hasSelection = TryResolveMessageSelectionForFormatting(input, source, out var start, out var end);
            string updatedText;
            int newSelectionStart;
            int newSelectionEnd;

            if (!hasSelection)
            {
                var insertion = string.Concat(prefix, suffix);
                updatedText = text.Insert(start, insertion);
                newSelectionStart = start + prefix.Length;
                newSelectionEnd = newSelectionStart;
            }
            else
            {
                var selectedText = text.Substring(start, end - start);
                var replacement = string.Concat(prefix, selectedText, suffix);
                updatedText = text.Remove(start, end - start).Insert(start, replacement);
                newSelectionStart = start + prefix.Length;
                newSelectionEnd = newSelectionStart + selectedText.Length;
            }

            input.Text = updatedText;
            input.SelectionStart = newSelectionStart;
            input.SelectionEnd = newSelectionEnd;
            input.CaretIndex = newSelectionEnd;
            CaptureMessageSelectionSnapshot(input);
            input.Focus();
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, source);
        }
    }

    private void ApplySpoilerFormatting(object? source)
    {
        try
        {
            var input = GetMessageInput();
            if (input is null) return;

            var text = input.Text ?? string.Empty;
            _ = TryResolveMessageSelectionForFormatting(input, source, out var start, out var end);
            var selectionLength = end - start;

            if (selectionLength <= 0)
            {
                var insertion = "||||";
                var updated = text.Insert(start, insertion);
                input.Text = updated;
                var selectStart = start + 2;
                var selectEnd = selectStart;
                input.SelectionStart = selectStart;
                input.SelectionEnd = selectEnd;
                input.CaretIndex = selectEnd;
                CaptureMessageSelectionSnapshot(input);
                input.Focus();
                return;
            }

            var selected = text.Substring(start, selectionLength);
            var normalized = selected.Replace("\r\n", "\n").Replace('\r', '\n');
            var endsWithLineBreak = normalized.EndsWith('\n');
            var lines = normalized.Split('\n');
            var formattedLines = lines.Select(line =>
            {
                if (line.Length == 0) return "|| ||";
                return $"||{line}||";
            });
            var replacementNormalized = string.Join(Environment.NewLine, formattedLines);
            if (endsWithLineBreak)
            {
                replacementNormalized += Environment.NewLine;
            }

            var updatedText = text.Remove(start, selectionLength).Insert(start, replacementNormalized);
            input.Text = updatedText;
            var caret = start + replacementNormalized.Length;
            input.SelectionStart = caret;
            input.SelectionEnd = caret;
            input.CaretIndex = caret;
            CaptureMessageSelectionSnapshot(input);
            input.Focus();
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, source);
        }
    }

    private void ApplyQuoteFormatting(string placeholder, object? source)
    {
        try
        {
            var input = GetMessageInput();
            if (input is null) return;

            var text = input.Text ?? string.Empty;
            var hasSelection = TryResolveMessageSelectionForFormatting(input, source, out var start, out var end);

            string updatedText;
            int newSelectionStart;
            int newSelectionEnd;

            if (!hasSelection)
            {
                var insertion = $"> {placeholder}{Environment.NewLine}";
                updatedText = text.Insert(start, insertion);
                newSelectionStart = start + 2;
                newSelectionEnd = newSelectionStart + placeholder.Length;
            }
            else
            {
                var selectedText = text.Substring(start, end - start);
                var normalized = selectedText.Replace("\r\n", "\n").Replace('\r', '\n');
                var lines = normalized.Split('\n');
                var quotedLines = lines.Select(line => $"> {line}");
                var replacement = string.Join(Environment.NewLine, quotedLines);
                if (normalized.EndsWith('\n'))
                {
                    replacement += Environment.NewLine;
                }
                updatedText = text.Remove(start, end - start).Insert(start, replacement);
                newSelectionStart = start;
                newSelectionEnd = start + replacement.Length;
            }

            input.Text = updatedText;
            input.SelectionStart = newSelectionStart;
            input.SelectionEnd = newSelectionEnd;
            input.CaretIndex = newSelectionEnd;
            CaptureMessageSelectionSnapshot(input);
            input.Focus();
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, source);
        }
    }

    private void ApplyCodeFormatting(object? source)
    {
        try
        {
            var input = GetMessageInput();
            if (input is null) return;

            var text = input.Text ?? string.Empty;
            _ = TryResolveMessageSelectionForFormatting(input, source, out var start, out var end);
            var selectionLength = end - start;

            if (selectionLength <= 0)
            {
                var placeholder = "code";
                var block = $"```{Environment.NewLine}{placeholder}{Environment.NewLine}```";
                var needsLeadingBlock = RequiresLeadingNewline(text, start);
                var needsTrailingBlock = RequiresTrailingNewline(text, end);
                var insertion = string.Concat(needsLeadingBlock ? Environment.NewLine : string.Empty,
                                              block,
                                              needsTrailingBlock ? Environment.NewLine : string.Empty);
                var updatedText = text.Insert(start, insertion);
                input.Text = updatedText;
                var selectStart = start + (needsLeadingBlock ? Environment.NewLine.Length : 0) + 3 + Environment.NewLine.Length;
                var selectEnd = selectStart + placeholder.Length;
                input.SelectionStart = selectStart;
                input.SelectionEnd = selectEnd;
                input.CaretIndex = selectEnd;
                CaptureMessageSelectionSnapshot(input);
                input.Focus();
                return;
            }

            var selectedText = text.Substring(start, selectionLength);
            if (!selectedText.Contains('\n') && !selectedText.Contains('\r'))
            {
                ApplyInlineFormatting("`", "`", "code", source);
                return;
            }

            var normalized = selectedText.Replace("\r\n", "\n").Replace('\r', '\n');
            var endsWithBreak = normalized.EndsWith('\n');
            var splitLines = normalized.Split('\n');
            if (endsWithBreak && splitLines.Length > 0 && splitLines[^1].Length == 0)
            {
                splitLines = splitLines[..^1];
            }
            if (splitLines.Length == 0)
            {
                splitLines = new[] { "code" };
            }
            var content = string.Join(Environment.NewLine, splitLines);

            var blockPrefix = $"```{Environment.NewLine}";
            var blockSuffix = $"{Environment.NewLine}```";
            var needsLeading = RequiresLeadingNewline(text, start);
            var needsTrailing = RequiresTrailingNewline(text, end);

            var replacementCore = string.Concat(blockPrefix, content, blockSuffix);
            var replacement = string.Concat(needsLeading ? Environment.NewLine : string.Empty,
                                            replacementCore,
                                            needsTrailing || endsWithBreak ? Environment.NewLine : string.Empty);

            var updated = text.Remove(start, selectionLength).Insert(start, replacement);
            input.Text = updated;
            var selectionStart = start + (needsLeading ? Environment.NewLine.Length : 0) + blockPrefix.Length;
            var selectionEnd = selectionStart + content.Length;
            input.SelectionStart = selectionStart;
            input.SelectionEnd = selectionEnd;
            input.CaretIndex = selectionEnd;
            CaptureMessageSelectionSnapshot(input);
            input.Focus();
        }
        catch (Exception ex)
        {
            SafeLogContextError(ex, source);
        }
    }

    private static bool RequiresLeadingNewline(string text, int index)
    {
        if (index <= 0 || text.Length == 0) return false;
        var prev = text[index - 1];
        if (prev == '\n') return false;
        if (prev == '\r') return false;
        return true;
    }

    private static bool RequiresTrailingNewline(string text, int index)
    {
        if (index >= text.Length) return false;
        var next = text[index];
        if (next == '\n') return false;
        if (next == '\r') return false;
        return true;
    }

    private static (int Start, int End) GetLineBounds(string text, int index)
    {
        var source = text ?? string.Empty;
        var length = source.Length;
        if (length == 0)
        {
            return (0, 0);
        }

        var caret = Math.Clamp(index, 0, length);
        var scanStart = Math.Clamp(caret - 1, 0, Math.Max(0, length - 1));
        var lineStart = source.LastIndexOf('\n', scanStart);
        lineStart = lineStart < 0 ? 0 : lineStart + 1;

        var lineEnd = source.IndexOf('\n', caret);
        if (lineEnd < 0)
        {
            lineEnd = length;
        }

        return (lineStart, lineEnd);
    }

    private void OnMessageInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (TryHandleComposerMarkdownShortcut(e))
        {
            e.Handled = true;
            return;
        }

        if (!ComposerEnterPolicy.ShouldSendOnKeyPress(e.Key, e.KeyModifiers))
            return;

        // Always prevent newline for plain Enter
        e.Handled = true;
        if (DataContext is MainWindowViewModel vm && (vm.SendCommand?.CanExecute(null) ?? false))
        {
            vm.SendCommand.Execute(null);
        }
    }

    private bool TryHandleComposerMarkdownShortcut(KeyEventArgs e)
    {
        return false;
    }

    private void UpdateComposerMarkdownModeUi()
    {
        try
        {
            var input = GetMessageInput();

            if (input != null)
            {
                input.Watermark = "Type message...";
            }
        }
        catch { }
    }

    private void ConfigureMarkdownComposerMode()
    {
        try
        {
            UpdateComposerMarkdownModeUi();
            UpdateMarkdownComposerOwnershipUi();

            var input = GetMessageInput();
            if (input != null)
            {
                input.ContextMenu = null;
            }
        }
        catch { }
    }

    private void UpdateMarkdownComposerOwnershipUi()
    {
        try
        {
            var toolbar = this.FindControl<Border>("ComposerLocalMarkdownToolbar");
            var statusText = this.FindControl<TextBlock>("ComposerMarkdownOwnershipStatusText");
            var input = GetMessageInput();

            if (toolbar != null)
            {
                toolbar.IsVisible = true;
                toolbar.IsEnabled = true;
            }

            if (input != null)
            {
                input.IsEnabled = true;
            }

            if (statusText != null)
            {
                statusText.Text = "Markdown: direct formatted editor active";
            }
        }
        catch { }
    }

    private bool SupportsHybridInlineFormattingToolbar()
    {
        return false;
    }

    private string NormalizeHybridMarkdownForSurface(string markdown)
    {
        return markdown ?? string.Empty;
    }

    private static string GetComposerMarkdownForHybrid(TextBox input)
    {
        return (input.Text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
    }

    private void SyncHybridMarkdownState(TextBox input)
    {
        // Markdown sync removed during markdown subsystem cleanup.
    }

    private void ApplyComposerMarkdownFormat(string kind, int level = 1, object? source = null)
    {
        // Markdown formatting actions removed.
    }

    private void ApplyListFormatting(bool ordered, object? source)
    {
        try
        {
            var input = GetMessageInput();
            if (input is null) return;

            var text = input.Text ?? string.Empty;
            var hasSelection = TryResolveMessageSelectionForFormatting(input, source, out var start, out var end);
            if (!hasSelection)
            {
                var (lineStart, lineEnd) = GetLineBounds(text, start);
                var line = text.Substring(lineStart, lineEnd - lineStart);

                var hadListMarker = TrySplitListLine(line, out var content, out var wasOrdered);
                var sameKind = hadListMarker && wasOrdered == ordered;

                string lineReplacement;
                if (sameKind)
                {
                    lineReplacement = content;
                }
                else
                {
                    lineReplacement = ordered
                        ? $"1. {content}".TrimEnd()
                        : $"- {content}".TrimEnd();
                }

                var updated = text.Remove(lineStart, lineEnd - lineStart).Insert(lineStart, lineReplacement);
                input.Text = updated;

                var caret = lineStart + lineReplacement.Length;
                input.SelectionStart = caret;
                input.SelectionEnd = caret;
                input.CaretIndex = caret;
                CaptureMessageSelectionSnapshot(input);
                input.Focus();
                return;
            }

            var selected = text.Substring(start, end - start).Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = selected.Split('\n');

            var hasNonEmptyLine = false;
            var allAlreadySameKind = true;
            for (var i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                {
                    continue;
                }

                hasNonEmptyLine = true;
                if (!TrySplitListLine(lines[i], out _, out var wasOrdered))
                {
                    allAlreadySameKind = false;
                    break;
                }

                if (wasOrdered != ordered)
                {
                    allAlreadySameKind = false;
                    break;
                }
            }

            var listIndex = 1;
            for (var i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                {
                    continue;
                }

                TrySplitListLine(lines[i], out var content, out _);
                if (allAlreadySameKind && hasNonEmptyLine)
                {
                    lines[i] = content;
                    continue;
                }

                if (string.IsNullOrWhiteSpace(content))
                {
                    content = "item";
                }

                lines[i] = ordered
                    ? $"{listIndex++}. {content}"
                    : $"- {content}";
            }

            var replacement = string.Join(Environment.NewLine, lines);
            input.Text = text.Remove(start, end - start).Insert(start, replacement);
            input.SelectionStart = start;
            input.SelectionEnd = start + replacement.Length;
            input.CaretIndex = input.SelectionEnd;
            CaptureMessageSelectionSnapshot(input);
            input.Focus();
        }
        catch { }
    }

    private void InsertTableFormatting(object? source)
    {
        try
        {
            var input = GetMessageInput();
            if (input is null) return;

            var text = input.Text ?? string.Empty;
            _ = TryResolveMessageSelectionForFormatting(input, source, out var start, out var end);
            var table = "| Column 1 | Column 2 |" + Environment.NewLine + "| --- | --- |" + Environment.NewLine + "| Value 1 | Value 2 |";
            var updated = text.Remove(start, end - start).Insert(start, table);
            input.Text = updated;
            input.SelectionStart = start;
            input.SelectionEnd = start + table.Length;
            input.CaretIndex = input.SelectionEnd;
            CaptureMessageSelectionSnapshot(input);
            input.Focus();
        }
        catch { }
    }

    private void ApplyClearFormatting(object? source)
    {
        try
        {
            var input = GetMessageInput();
            if (input is null) return;

            var text = input.Text ?? string.Empty;
            var hasSelection = TryResolveMessageSelectionForFormatting(input, source, out var start, out var end);
            if (!hasSelection)
            {
                return;
            }

            var selected = text.Substring(start, end - start);
            var cleaned = selected
                .Replace("**", string.Empty, StringComparison.Ordinal)
                .Replace("++", string.Empty, StringComparison.Ordinal)
                .Replace("~~", string.Empty, StringComparison.Ordinal)
                .Replace("||", string.Empty, StringComparison.Ordinal)
                .Replace("`", string.Empty, StringComparison.Ordinal)
                .Replace("__", string.Empty, StringComparison.Ordinal);

            var normalized = cleaned.Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = normalized.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                {
                    continue;
                }

                var line = lines[i].TrimStart();
                if (line.StartsWith("> ", StringComparison.Ordinal))
                {
                    line = line.Substring(2);
                }

                if (TrySplitHeaderLine(line, out var headerContent, out _))
                {
                    line = headerContent;
                }

                if (TrySplitListLine(line, out var listContent, out _))
                {
                    line = listContent;
                }

                lines[i] = line;
            }

            var replacement = string.Join(Environment.NewLine, lines);
            input.Text = text.Remove(start, end - start).Insert(start, replacement);
            input.SelectionStart = start;
            input.SelectionEnd = start + replacement.Length;
            input.CaretIndex = input.SelectionEnd;
            CaptureMessageSelectionSnapshot(input);
            input.Focus();
        }
        catch { }
    }

    private static bool TrySplitHeaderLine(string line, out string content, out int level)
    {
        content = line.TrimStart();
        level = 0;

        var leadingWhitespace = line.Length - line.TrimStart().Length;
        var candidate = line.Substring(leadingWhitespace);

        while (level < 6 && level < candidate.Length && candidate[level] == '#')
        {
            level++;
        }

        if (level == 0 || level >= candidate.Length || candidate[level] != ' ')
        {
            return false;
        }

        content = candidate.Substring(level + 1).TrimStart();
        return true;
    }

    private static bool TrySplitListLine(string line, out string content, out bool ordered)
    {
        content = line.TrimStart();
        ordered = false;

        var candidate = line.TrimStart();
        if (candidate.StartsWith("- ", StringComparison.Ordinal)
            || candidate.StartsWith("* ", StringComparison.Ordinal)
            || candidate.StartsWith("+ ", StringComparison.Ordinal))
        {
            content = candidate.Substring(2).TrimStart();
            ordered = false;
            return true;
        }

        var dotIndex = candidate.IndexOf(". ", StringComparison.Ordinal);
        if (dotIndex > 0 && int.TryParse(candidate.AsSpan(0, dotIndex), out _))
        {
            content = candidate.Substring(dotIndex + 2).TrimStart();
            ordered = true;
            return true;
        }

        return false;
    }

    private void OpenHybridMiniMarkdownEditor()
    {
        // Markdown mini editor removed during markdown subsystem cleanup.
    }

    private void RegisterLockHotkey()
    {
        try
        {
            var settings = AppServices.Settings.Settings;
            var key = (Key)settings.LockHotkeyKey;
            var modifiers = (KeyModifiers)settings.LockHotkeyModifiers;

            HotkeyManager.Instance.Register(
                "app.lock",
                key,
                modifiers,
                () =>
                {
                    FlushConversationReadStateForTransition();
                    try { new Zer0Talk.Services.LockService().Lock(); }
                    catch (Exception ex) { Logger.Log($"Lock hotkey error: {ex.Message}"); }
                },
                "Lock Application");
        }
        catch (Exception ex)
        {
            Logger.Log($"Failed to register lock hotkey: {ex.Message}");
        }

        // Register Clear Input hotkey
        try
        {
            var settings = AppServices.Settings.Settings;
            var key = (Key)settings.ClearInputHotkeyKey;
            var modifiers = (KeyModifiers)settings.ClearInputHotkeyModifiers;

            HotkeyManager.Instance.Register(
                "app.clearInput",
                key,
                modifiers,
                () =>
                {
                    try
                    {
                        var input = GetMessageInput();
                        if (input != null && !string.IsNullOrEmpty(input.Text))
                        {
                            Dispatcher.UIThread.InvokeAsync(async () =>
                            {
                                input.Text = string.Empty;
                                try
                                {
                                    await AppServices.Dialogs.ShowCenteredToastAsync("Input cleared", 1500);
                                }
                                catch { }
                            });
                        }
                    }
                    catch (Exception ex) { Logger.Log($"Clear input hotkey error: {ex.Message}"); }
                },
                "Clear Message Input");
        }
        catch (Exception ex)
        {
            Logger.Log($"Failed to register clear input hotkey: {ex.Message}");
        }

        // Register Streamer Mode hotkey
        try
        {
            var settings = AppServices.Settings.Settings;
            var key = (Key)settings.StreamerModeHotkeyKey;
            var modifiers = (KeyModifiers)settings.StreamerModeHotkeyModifiers;

            HotkeyManager.Instance.Register(
                "app.streamerMode",
                key,
                modifiers,
                () =>
                {
                    try
                    {
                        Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            if (DataContext is ViewModels.MainWindowViewModel mwvm)
                            {
                                mwvm.IsStreamerMode = !mwvm.IsStreamerMode;
                                AppServices.Settings.Settings.StreamerMode = mwvm.IsStreamerMode;
                                _ = System.Threading.Tasks.Task.Run(() => AppServices.Settings.Save(AppServices.Passphrase));
                            }
                        });
                    }
                    catch (Exception ex) { Logger.Log($"Streamer mode hotkey error: {ex.Message}"); }
                },
                "Toggle Streamer Mode");
        }
        catch (Exception ex)
        {
            Logger.Log($"Failed to register streamer mode hotkey: {ex.Message}");
        }
    }

    private void OnGlobalKeyDown(object? sender, KeyEventArgs e)
    {
        try
        {
            // Use HotkeyManager for consistent global hotkey handling
            if (HotkeyManager.Instance.HandleKeyEvent(e))
                return;
#if DEBUG
            if (e.Key == Key.N &&
                (e.KeyModifiers & KeyModifiers.Control) == KeyModifiers.Control &&
                (e.KeyModifiers & KeyModifiers.Alt) == KeyModifiers.Alt &&
                (e.KeyModifiers & KeyModifiers.Shift) == KeyModifiers.Shift)
            {
                try { AddIncomingTestMessage($"Test msg {DateTime.Now:HH:mm:ss.fff}"); } catch { }
                e.Handled = true;
            }
            if (e.Key == Key.U &&
                (e.KeyModifiers & KeyModifiers.Control) == KeyModifiers.Control &&
                (e.KeyModifiers & KeyModifiers.Alt) == KeyModifiers.Alt &&
                (e.KeyModifiers & KeyModifiers.Shift) == KeyModifiers.Shift)
            {
                try
                {
                    var sv = this.FindControl<ScrollViewer>("ChatScroll");
                    if (sv != null)
                    {
                        var target = Math.Max(0, sv.Offset.Y - Math.Max(120, sv.Viewport.Height / 2));
                        SafeUiLog($"[Test] ScrollUp: fromY={sv.Offset.Y:F1} -> {target:F1}");
                        sv.Offset = new Vector(sv.Offset.X, target);
                    }
                }
                catch { }
                e.Handled = true;
            }
            if (e.Key == Key.J &&
                (e.KeyModifiers & KeyModifiers.Control) == KeyModifiers.Control &&
                (e.KeyModifiers & KeyModifiers.Alt) == KeyModifiers.Alt &&
                (e.KeyModifiers & KeyModifiers.Shift) == KeyModifiers.Shift)
            {
                try { JumpToBottom_Click(null, new RoutedEventArgs()); } catch { }
                e.Handled = true;
            }
            if (e.Key == Key.M &&
                (e.KeyModifiers & KeyModifiers.Control) == KeyModifiers.Control &&
                (e.KeyModifiers & KeyModifiers.Alt) == KeyModifiers.Alt &&
                (e.KeyModifiers & KeyModifiers.Shift) == KeyModifiers.Shift)
            {
                e.Handled = true;
            }
#endif
        }
        catch { }
    }

#if DEBUG
    private async System.Threading.Tasks.Task RunMarkdownFormattingSmokeTestAsync()
    {
        await System.Threading.Tasks.Task.CompletedTask;
    }
#endif

    // Prevent clicks inside the profile content from bubbling to the backdrop
    private void FullProfileContent_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try { e.Handled = true; } catch { }
    }

    // Backdrop click closes the Full Profile overlay
    private void FullProfileBackdrop_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        try
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.CloseFullProfileCommand?.Execute(null);
            }
            e.Handled = true;
        }
        catch { }
    }

    private void OnRegressionDetected(string msg)
    {
        try
        {
            _rgToastCts?.Cancel();
            _rgToastCts = new System.Threading.CancellationTokenSource();
            var token = _rgToastCts.Token;
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var border = this.FindControl<Border>("RegressionToast");
                    var text = this.FindControl<TextBlock>("RegressionToastText");
                    if (border != null && text != null)
                    {
                        text.Text = msg;
                        border.IsVisible = true;
                        try { SafeUiLog($"[Toast][Regression] Show: '{msg}'"); } catch { }
                    }
                }
                catch (Exception ex) { SafeLogContextError(ex, this); }
            });
            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    await System.Threading.Tasks.Task.Delay(3000, token);
                    if (!token.IsCancellationRequested)
                        Dispatcher.UIThread.Post(() => { try { var b = this.FindControl<Border>("RegressionToast"); if (b != null) { b.IsVisible = false; try { SafeUiLog("[Toast][Regression] Auto-hide"); } catch { } } } catch { } });
                }
                catch { }
            }, token);
        }
        catch { }
    }

    private Border BuildInviteToastContent()
    {
        var title = new TextBlock { FontWeight = FontWeight.SemiBold };
        var body = new TextBlock { TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };

    var viewBtn = new Button { Content = "Open Invites", Padding = new Thickness(12, 4) };
    viewBtn.Click += InviteToastView_Click;
    var dismissBtn = new Button { Padding = new Thickness(6, 2) };
    dismissBtn.Classes.Add("icon-button");
    ToolTip.SetTip(dismissBtn, "Dismiss");
    var dismissIcon = new TextBlock { Text = "\uE711", FontFamily = FontFamily.Parse("Segoe Fluent Icons, Segoe MDL2 Assets") };
    dismissBtn.Content = dismissIcon;
    dismissBtn.Click += InviteToastDismiss_Click;

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        actions.Children.Add(viewBtn);
        actions.Children.Add(dismissBtn);

        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Margin = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center
        };

        var textColumn = new StackPanel
        {
            Spacing = 4,
            Width = 220,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        textColumn.Children.Add(title);
        textColumn.Children.Add(body);
        content.Children.Add(textColumn);
        content.Children.Add(actions);

        var border = new Border
        {
            Background = (IBrush?)Application.Current?.FindResource("App.Surface"),
            BorderBrush = (IBrush?)Application.Current?.FindResource("App.Border"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(0),
            Opacity = 0,
            IsHitTestVisible = false,
            IsVisible = false,
            Child = content
        };

        var slide = new TranslateTransform { X = 360 };
        slide.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Duration = TimeSpan.FromMilliseconds(240),
                Property = TranslateTransform.XProperty
            }
        };
        border.RenderTransform = slide;
        border.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Duration = TimeSpan.FromMilliseconds(200),
                Property = Border.OpacityProperty
            }
        };

        _inviteToastBorder = border;
        _inviteToastTitle = title;
        _inviteToastBody = body;
        _inviteToastViewBtn = viewBtn;
        _inviteToastDismissBtn = dismissBtn;

        return border;
    }

    private void PositionInviteToastWindow()
    {
        try
        {
            if (_inviteToastWindow == null) return;
            var screen = Screens.Primary ?? (Screens.All.Count > 0 ? Screens.All[0] : null);
            if (screen == null) return;
            var bounds = screen.WorkingArea;
            var x = bounds.X + bounds.Width - (int)_inviteToastWindow.Width - 24;
            var y = bounds.Y + 48;
            _inviteToastWindow.Position = new PixelPoint(x, y);
        }
        catch { }
    }

    private void ConfigureInviteToastWindow()
    {
        try
        {
            var lifetime = Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            if (lifetime?.MainWindow == null) return;

            // Create toast window once; reuse across invites
            if (_inviteToastWindow == null)
            {
                _inviteToastWindow = new Window
                {
                    Width = 360,
                    Height = 132,
                    CanResize = false,
                    ShowInTaskbar = false,
                    SystemDecorations = SystemDecorations.None,
                    Background = null,
                    Topmost = true,
                    IsHitTestVisible = true,
                    ShowActivated = false,
                    ExtendClientAreaToDecorationsHint = true,
                    ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome,
                    ExtendClientAreaTitleBarHeightHint = 32,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };

                var root = BuildInviteToastContent();
                _inviteToastWindow.Content = root;
                PositionInviteToastWindow();
                _inviteToastWindow.Hide();
            }
        }
        catch { }

        try
        {
            if (!_inviteToastEventsHooked)
            {
                AppServices.ContactRequests.RequestReceived += OnInviteRequestReceived;
                AppServices.ContactRequests.PendingChanged += OnInvitePendingChangedForToast;
                _inviteToastEventsHooked = true;
            }
        }
        catch { }
    }

    private void OnInviteRequestReceived(ContactRequestsService.PendingContactRequest req)
    {
        try { Dispatcher.UIThread.Post(() => ShowInviteToast(req)); }
        catch { }
    }

    private void OnInvitePendingChangedForToast()
    {
        try
        {
            if (AppServices.ContactRequests.PendingInboundRequests.Count <= 0)
            {
                Dispatcher.UIThread.Post(() => HideInviteToast());
            }
        }
        catch { }
    }

    private void ShowInviteToast(ContactRequestsService.PendingContactRequest req)
    {
        try
        {
            // Use the updated NotificationService system for cascading toasts
            var display = string.IsNullOrWhiteSpace(req.DisplayName) ? TrimUidPrefix(req.Uid ?? string.Empty) : req.DisplayName;
            if (string.IsNullOrWhiteSpace(display)) display = "New contact invite";
            var trimmedUid = TrimUidPrefix(req.Uid ?? string.Empty);
            var line = string.IsNullOrWhiteSpace(trimmedUid) ? $"{display} wants to connect." : $"{display} ({trimmedUid}) wants to connect.";
            
            AppServices.Notifications.PostNotice(Models.NotificationType.Information, line, req.Uid);
        }
        catch { }
    }

    private void HideInviteToast(bool immediate = false)
    {
        try
        {
            if (_inviteToastBorder == null || _inviteToastWindow == null) return;

            if (immediate)
            {
                _inviteToastBorder.IsHitTestVisible = false;
                _inviteToastBorder.Opacity = 0;
                if (_inviteToastBorder.RenderTransform is TranslateTransform inst) inst.X = 360;
                _inviteToastBorder.IsVisible = false;
                if (_inviteToastWindow.IsVisible) _inviteToastWindow.Hide();
                return;
            }

            _inviteToastBorder.IsHitTestVisible = false;
            _inviteToastBorder.Opacity = 0;
            if (_inviteToastBorder.RenderTransform is TranslateTransform slide) slide.X = 360;
            DispatcherTimer.RunOnce(() =>
            {
                try
                {
                    if (_inviteToastBorder != null) _inviteToastBorder.IsVisible = false;
                    if (_inviteToastWindow?.IsVisible == true) _inviteToastWindow.Hide();
                }
                catch { }
            }, TimeSpan.FromMilliseconds(260));
        }
        catch { }
    }

    private void InviteToastDismiss_Click(object? sender, RoutedEventArgs e)
    {
        HideInviteToast();
    }

    private void InviteToastView_Click(object? sender, RoutedEventArgs e)
    {
        HideInviteToast();
        try {
            // Open notification drop panel and navigate to invites
            var popup = this.FindControl<Popup>("NotificationDropPopup");
            if (popup != null)
            {
                UpdateNotificationBellPlacement();
                var targetButton = popup.PlacementTarget as Button ?? this.FindControl<Button>(IsCompactModeEnabled() ? "NotificationBellButton" : "NotificationCenterButton");
                if (targetButton != null) popup.PlacementTarget = targetButton;
                try { EnsureRightPanelHostsInitialized(); } catch { }
                try { AttachRightPanelEventHandlers(); } catch { }
                ShowInvitesHost();
                UpdateNotifTabHighlight();
                if (DataContext is MainWindowViewModel vm) { vm.RefreshHasPendingInvites(); }
                RenderInvitesPanel();
                popup.IsOpen = true;
            }
        }
        catch { }
    }

    private void OnWindowKeyDownForOverlays(object? sender, KeyEventArgs e)
    {
        try
        {
            if (e.Key == Key.Escape && TryHandleEscapeForOverlayOrPopup())
                e.Handled = true;
        }
        catch { }
    }

    private bool TryHandleEscapeForOverlayOrPopup()
    {
        try
        {
            var vm = DataContext as MainWindowViewModel;
            var settingsVisible = this.FindControl<Grid>("SettingsOverlay")?.IsVisible == true;
            var notifOpen = this.FindControl<Popup>("NotificationDropPopup")?.IsOpen == true;
            var chatSearchOpen = this.FindControl<Popup>("ChatSearchPopup")?.IsOpen == true;
            var pinnedOpen = this.FindControl<Popup>("PinnedDropPopup")?.IsOpen == true;

            var action = OverlayEscapePolicy.Resolve(
                isFullProfileOpen: vm?.IsFullProfileOpen == true,
                isSettingsOverlayVisible: settingsVisible,
                isNotificationDropOpen: notifOpen,
                isChatSearchOpen: chatSearchOpen,
                isPinnedDropOpen: pinnedOpen);

            switch (action)
            {
                case OverlayEscapeAction.CloseFullProfile:
                    vm?.CloseFullProfileCommand?.Execute(null);
                    return true;

                case OverlayEscapeAction.CloseSettingsOverlay:
                    HideSettingsOverlayIfConfirmed();
                    return true;

                case OverlayEscapeAction.CloseNotificationDrop:
                    CloseNotifDrop_Click(null, new RoutedEventArgs());
                    return true;

                case OverlayEscapeAction.CloseChatSearch:
                {
                    var popup = this.FindControl<Popup>("ChatSearchPopup");
                    if (popup?.IsOpen == true)
                    {
                        popup.IsOpen = false;
                        return true;
                    }
                    return false;
                }

                case OverlayEscapeAction.ClosePinnedDrop:
                {
                    var popup = this.FindControl<Popup>("PinnedDropPopup");
                    if (popup?.IsOpen == true)
                    {
                        popup.IsOpen = false;
                        return true;
                    }
                    return false;
                }

                case OverlayEscapeAction.None:
                default:
                    return false;
            }
        }
        catch
        {
            return false;
        }
    }

    // Apply saved widths to side panels (left contacts panel only; right is now a popup)
    private void ApplyInitialPanelVisibility()
    {
        try
        {
            if (IsCompactModeEnabled())
            {
                ApplyCompactModeLayout();
                return;
            }

            RestorePanelVisibilityFromSettings();
        }
        catch { }
    }

    private void RestorePanelVisibilityFromSettings()
    {
        try
        {

            var grid = this.FindControl<Grid>("BodyGrid");
            if (grid?.ColumnDefinitions is { Count: >= 4 })
            {
                var leftRoot = this.FindControl<Grid>("LeftPanelRoot");
                var s2 = AppServices.Settings.Settings;
                var left = s2.MainLeftWidth ?? 280.0;
                var leftWidth = left > 0 ? left : 0.0;
                var contactsCol = grid.ColumnDefinitions.Count >= 2 ? grid.ColumnDefinitions[1] : null;
                var dividerL = grid.ColumnDefinitions.Count >= 3 ? grid.ColumnDefinitions[2] : null;
                var chatCol = grid.ColumnDefinitions.Count >= 4 ? grid.ColumnDefinitions[3] : null;

                if (contactsCol != null)
                {
                    if (_leftColumnOriginalMinWidthDefinition is null)
                        _leftColumnOriginalMinWidthDefinition = contactsCol.MinWidth;
                    contactsCol.Width = new GridLength(leftWidth, GridUnitType.Pixel);
                    contactsCol.MinWidth = (leftWidth <= 0.1) ? 0.0 : (_leftColumnOriginalMinWidthDefinition ?? contactsCol.MinWidth);
                    contactsCol.MaxWidth = double.PositiveInfinity;
                }
                if (dividerL != null)
                {
                    dividerL.Width = (leftWidth <= 0.1) ? new GridLength(0) : new GridLength(1);
                }
                if (chatCol != null)
                {
                    chatCol.Width = new GridLength(1, GridUnitType.Star);
                }
                if (leftRoot != null)
                {
                    if (_leftPanelOriginalMinWidth is null) _leftPanelOriginalMinWidth = leftRoot.MinWidth;
                    leftRoot.IsVisible = leftWidth > 0;
                    leftRoot.MinWidth = (leftWidth <= 0.1) ? 0.0 : (_leftPanelOriginalMinWidth ?? leftRoot.MinWidth);
                }
                grid.InvalidateMeasure();
                grid.InvalidateArrange();
                _leftPanelLastWidth = (leftWidth > 0.1) ? leftWidth : null;
                try { WriteSettingsLog($"[Restore] MainWindow: panels applied left={leftWidth:0}"); } catch { }
            }
        }
        catch { }
    }

    private bool IsCompactModeEnabled()
    {
        try { return AppServices.Settings?.Settings?.CompactModeEnabled == true; } catch { return false; }
    }

    private string GetMainWindowLayoutCacheKey()
    {
        return IsCompactModeEnabled() ? "MainWindow.Compact" : "MainWindow";
    }

    private bool IsSettingsOverlayVisible()
    {
        try
        {
            var overlay = this.FindControl<Grid>("SettingsOverlay");
            return overlay?.IsVisible == true;
        }
        catch
        {
            return false;
        }
    }

    private void UpdateNotificationBellPlacement()
    {
        try
        {
            var compactMode = IsCompactModeEnabled();
            var dragBarBell = this.FindControl<Button>("NotificationCenterButton");
            var railBell = this.FindControl<Button>("NotificationBellButton");

            if (dragBarBell != null)
                dragBarBell.IsVisible = !compactMode;

            if (railBell != null)
                railBell.IsVisible = compactMode;

            var popup = this.FindControl<Popup>("NotificationDropPopup");
            if (popup != null)
            {
                popup.PlacementTarget = compactMode ? railBell : dragBarBell;
            }
        }
        catch { }
    }

    private void UpdatePowerButtonPlacement()
    {
        try
        {
            var compactMode = IsCompactModeEnabled();
            var dragBarPower = this.FindControl<Button>("PowerDragButton");
            var railPower = this.FindControl<Button>("PowerRailButton");

            if (dragBarPower != null)
                dragBarPower.IsVisible = !compactMode;

            if (railPower != null)
                railPower.IsVisible = compactMode;
        }
        catch { }
    }

    private void ApplyCompactModeLayout(bool? overrideEnabled = null)
    {
        try
        {
            if (IsSettingsOverlayVisible())
                return;

            var compactMode = overrideEnabled ?? IsCompactModeEnabled();
            UpdateNotificationBellPlacement();
            UpdatePowerButtonPlacement();
            var grid = this.FindControl<Grid>("BodyGrid");
            var leftRoot = this.FindControl<Grid>("LeftPanelRoot");
            var chatArea = this.FindControl<Grid>("ChatArea");
            var toggleContactsButton = this.FindControl<Button>("ToggleContactsButton");
            var contactsHeaderBorder = this.FindControl<Border>("ContactsHeaderBorder");
            var contactsList = this.FindControl<ListBox>("ContactsList");
            if (grid?.ColumnDefinitions is not { Count: >= 4 }) return;

            ApplyCompactTitleBarVisuals(compactMode);

            var contactsCol = grid.ColumnDefinitions[1];
            var dividerCol = grid.ColumnDefinitions[2];
            var chatCol = grid.ColumnDefinitions[3];

            if (compactMode)
            {
                if (_leftColumnOriginalMinWidthDefinition is null)
                    _leftColumnOriginalMinWidthDefinition = contactsCol.MinWidth;

                if (!_compactWindowBoundsCaptured)
                {
                    _compactWindowBoundsCaptured = true;
                    _preCompactWindowWidth = WindowState == WindowState.Normal ? Width : null;
                    _preCompactMinWidth = MinWidth;
                    _preCompactMinHeight = MinHeight;
                    _preCompactMaxWidth = MaxWidth;
                }

                if (WindowState == WindowState.Maximized)
                    WindowState = WindowState.Normal;

                MinWidth = CompactWindowWidth;
                MinHeight = CompactWindowMinHeight;
                MaxWidth = CompactWindowWidth;
                if (WindowState == WindowState.Normal)
                    Width = CompactWindowWidth;

                contactsCol.Width = new GridLength(1, GridUnitType.Star);
                contactsCol.MinWidth = CompactContactsColumnWidth;
                contactsCol.MaxWidth = double.PositiveInfinity;
                dividerCol.Width = new GridLength(0, GridUnitType.Pixel);
                chatCol.Width = new GridLength(0, GridUnitType.Pixel);
                chatCol.MinWidth = 0;
                if (leftRoot != null) leftRoot.IsVisible = true;
                if (chatArea != null) chatArea.IsVisible = false;
                if (toggleContactsButton != null) toggleContactsButton.IsVisible = false;
                if (contactsHeaderBorder != null)
                {
                    contactsHeaderBorder.Width = double.NaN;
                    contactsHeaderBorder.HorizontalAlignment = HorizontalAlignment.Stretch;
                }
                if (contactsList != null)
                {
                    contactsList.Width = double.NaN;
                    contactsList.HorizontalAlignment = HorizontalAlignment.Stretch;
                }
            }
            else
            {
                if (_compactWindowBoundsCaptured)
                {
                    MinWidth = _preCompactMinWidth;
                    MinHeight = _preCompactMinHeight;
                    MaxWidth = _preCompactMaxWidth;
                    if (_preCompactWindowWidth is > 0 && WindowState == WindowState.Normal)
                        Width = Math.Max(_preCompactWindowWidth.Value, MinWidth);

                    _compactWindowBoundsCaptured = false;
                    _preCompactWindowWidth = null;
                }

                contactsCol.MaxWidth = double.PositiveInfinity;
                chatCol.MinWidth = 280;
                if (chatArea != null) chatArea.IsVisible = true;
                if (toggleContactsButton != null) toggleContactsButton.IsVisible = true;
                if (contactsHeaderBorder != null)
                {
                    contactsHeaderBorder.Width = double.NaN;
                    contactsHeaderBorder.HorizontalAlignment = HorizontalAlignment.Stretch;
                }
                if (contactsList != null)
                {
                    contactsList.Width = double.NaN;
                    contactsList.HorizontalAlignment = HorizontalAlignment.Stretch;
                }
                CloseAllCompactConversationWindows();
                RestorePanelVisibilityFromSettings();
                return;
            }

            grid.InvalidateMeasure();
            grid.InvalidateArrange();
        }
        catch { }
    }

    private void CloseAllCompactConversationWindows()
    {
        try
        {
            foreach (var kvp in _compactConversationWindows.ToArray())
            {
                try { kvp.Value.Close(); } catch { }
            }
            _compactConversationWindows.Clear();
        }
        catch { }
    }

    private void ApplyCompactTitleBarVisuals(bool compactMode)
    {
        try
        {
            var titleIcon = this.FindControl<Image>("TitleAppIcon");
            var titleText = this.FindControl<TextBlock>("TitleText");
            var prototypeBadgeHost = this.FindControl<Grid>("PrototypeBadgeHost");
            var minButton = this.FindControl<Button>("MinimizeButton");
            var maxButton = this.FindControl<Button>("MaximizeRestoreButton");
            var closeButton = this.FindControl<Button>("CloseButton");

            if (!_titleVisualBaselineCaptured)
            {
                _titleVisualBaselineCaptured = true;
                _titleIconBaseWidth = titleIcon?.Width ?? 32;
                _titleIconBaseHeight = titleIcon?.Height ?? 32;
                _titleTextBaseSize = titleText?.FontSize ?? 14;
                _minButtonBaseWidth = minButton?.Width ?? double.NaN;
                _minButtonBaseHeight = minButton?.Height ?? double.NaN;
                _maxButtonBaseWidth = maxButton?.Width ?? double.NaN;
                _maxButtonBaseHeight = maxButton?.Height ?? double.NaN;
                _closeButtonBaseWidth = closeButton?.Width ?? double.NaN;
                _closeButtonBaseHeight = closeButton?.Height ?? double.NaN;
            }

            if (compactMode)
            {
                if (prototypeBadgeHost != null) prototypeBadgeHost.IsVisible = false;
                if (titleText != null)
                {
                    titleText.Text = $"Zer0Talk {AppInfo.PrototypeBadgeText}";
                    titleText.FontSize = 12;
                }
                if (titleIcon != null)
                {
                    titleIcon.Width = 24;
                    titleIcon.Height = 24;
                    titleIcon.MinWidth = 24;
                    titleIcon.MinHeight = 24;
                }
                if (minButton != null) { minButton.Width = 30; minButton.Height = 24; }
                if (maxButton != null) { maxButton.Width = 30; maxButton.Height = 24; }
                if (closeButton != null) { closeButton.Width = 30; closeButton.Height = 24; }
            }
            else
            {
                if (prototypeBadgeHost != null) prototypeBadgeHost.IsVisible = true;
                if (titleText != null)
                {
                    titleText.Text = "Zer0Talk";
                    titleText.FontSize = _titleTextBaseSize;
                }
                if (titleIcon != null)
                {
                    titleIcon.Width = _titleIconBaseWidth;
                    titleIcon.Height = _titleIconBaseHeight;
                    titleIcon.MinWidth = _titleIconBaseWidth;
                    titleIcon.MinHeight = _titleIconBaseHeight;
                }
                if (minButton != null) { minButton.Width = _minButtonBaseWidth; minButton.Height = _minButtonBaseHeight; }
                if (maxButton != null) { maxButton.Width = _maxButtonBaseWidth; maxButton.Height = _maxButtonBaseHeight; }
                if (closeButton != null) { closeButton.Width = _closeButtonBaseWidth; closeButton.Height = _closeButtonBaseHeight; }
            }
        }
        catch { }
    }

    private void ToggleMaximizeRestore()
    {
        try
        {
            if (IsCompactModeEnabled())
            {
                WindowState = WindowState.Normal;
                ApplyCompactModeLayout(true);
                return;
            }

            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        catch { }
    }
    private void Minimize_Click(object? sender, RoutedEventArgs e)
    {
        try { WindowState = WindowState.Minimized; } catch { }
    }

    private void Maximize_Click(object? sender, RoutedEventArgs e)
    {
        try { ToggleMaximizeRestore(); } catch { }
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        try { Close(); } catch { }
    }

    // Kept for any remaining XAML/code references during refactor.
    private void ToggleRightPanel_Click(object? sender, RoutedEventArgs e)
        => ToggleNotifDrop_Click(sender, e);

    private void ToggleNotifDrop_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            UpdateNotificationBellPlacement();
            var popup = this.FindControl<Popup>("NotificationDropPopup");
            if (popup == null) return;
            var targetButton = popup.PlacementTarget as Button ?? this.FindControl<Button>(IsCompactModeEnabled() ? "NotificationBellButton" : "NotificationCenterButton");
            if (targetButton != null) popup.PlacementTarget = targetButton;
            if (popup.IsOpen)
            {
                popup.IsOpen = false;
                try { DetachRightPanelEventHandlers(); } catch { }
            }
            else
            {
                var openTargetButton = popup.PlacementTarget as Button ?? this.FindControl<Button>(IsCompactModeEnabled() ? "NotificationBellButton" : "NotificationCenterButton");
                if (openTargetButton != null) popup.PlacementTarget = openTargetButton;
                try { EnsureRightPanelHostsInitialized(); } catch { }
                try { AttachRightPanelEventHandlers(); } catch { }
                try { RestoreRightPanelViewIfNeeded(); } catch { }
                try { UpdateRightPanelHeaderAndControls(); } catch { }
                popup.IsOpen = true;
                // Render whichever panel is currently active now that popup is open.
                try
                {
                    switch (_rightPanelView)
                    {
                        case RightPanelView.Invites:  RenderInvitesPanel(); break;
                        case RightPanelView.Messages: RenderMessagesPanel(); break;
                        case RightPanelView.Alerts:   RenderAlertsPanel(); break;
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    private void CloseNotifDrop_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var popup = this.FindControl<Popup>("NotificationDropPopup");
            if (popup != null) popup.IsOpen = false;
            try { DetachRightPanelEventHandlers(); } catch { }
        }
        catch { }
    }

    private void ChatSearchBtn_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var popup = this.FindControl<Popup>("ChatSearchPopup");
            if (popup == null) return;
            popup.PlacementTarget = this.FindControl<Button>("ChatSearchBtn");
            popup.IsOpen = !popup.IsOpen;
        }
        catch { }
    }

    private void ChatPinBtn_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var popup = this.FindControl<Popup>("PinnedDropPopup");
            if (popup == null) return;
            popup.PlacementTarget = this.FindControl<Button>("ChatPinBtn");
            popup.IsOpen = !popup.IsOpen;
        }
        catch { }
    }

    private void ClosePinnedDrop_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var popup = this.FindControl<Popup>("PinnedDropPopup");
            if (popup != null) popup.IsOpen = false;
        }
        catch { }
    }

    private void NotifTabInvites_Click(object? sender, RoutedEventArgs e)
    {
        ShowInvitesHost();
        try { RenderInvitesPanel(); } catch { }
        UpdateNotifTabHighlight();
    }

    private void NotifTabMessages_Click(object? sender, RoutedEventArgs e)
    {
        ShowMessagesHost();
        try { RenderMessagesPanel(); } catch { }
        UpdateNotifTabHighlight();
    }

    private void NotifTabAlerts_Click(object? sender, RoutedEventArgs e)
    {
        ShowAlertsHost();
        try { RenderAlertsPanel(); } catch { }
        UpdateNotifTabHighlight();
    }

    private void UpdateNotifTabHighlight()
    {
        try
        {
            var tabInvites = this.FindControl<Button>("NotifTabInvites");
            var tabMessages = this.FindControl<Button>("NotifTabMessages");
            var tabAlerts = this.FindControl<Button>("NotifTabAlerts");
            if (tabInvites != null)
            {
                tabInvites.Classes.Set("active", _rightPanelView == RightPanelView.Invites);
            }
            if (tabMessages != null)
            {
                tabMessages.Classes.Set("active", _rightPanelView == RightPanelView.Messages);
            }
            if (tabAlerts != null)
            {
                tabAlerts.Classes.Set("active", _rightPanelView == RightPanelView.Alerts);
            }
        }
        catch { }
    }

    private async System.Threading.Tasks.Task AnimateColumnWidth(ColumnDefinition column, double target, int steps = 8, int totalMs = 120)
    {
        try
        {
            double start = column.Width.Value;
            double end = target;
            if (Math.Abs(end - start) < 0.5)
            {
                column.Width = new GridLength(end, GridUnitType.Pixel);
                return;
            }
            int delay = steps > 0 ? totalMs / steps : 1;
            for (int i = 1; i <= steps; i++)
            {
                double t = (double)i / steps;
                double eased = 1 - (1 - t) * (1 - t); // ease-out
                double w = start + (end - start) * eased;
                column.Width = new GridLength(w, GridUnitType.Pixel);
                await System.Threading.Tasks.Task.Delay(delay);
            }
            column.Width = new GridLength(end, GridUnitType.Pixel);
        }
        catch { }
    }

    // Collapse both side panels instantly and maximize the chat column (no animation)
    private void CollapseBothInstant(Grid grid)
    {
        try
        {
            if (grid.ColumnDefinitions.Count < 4) return;
            var contactsCol = grid.ColumnDefinitions[1];
            var dividerL = grid.ColumnDefinitions[2];
            var chatCol = grid.ColumnDefinitions[3];
            contactsCol.MinWidth = 0;
            contactsCol.Width = new GridLength(0);
            dividerL.Width = new GridLength(0);
            chatCol.Width = new GridLength(1, GridUnitType.Star);
            grid.InvalidateMeasure();
            grid.InvalidateArrange();
            Dispatcher.UIThread.Post(NormalizeCentralLayout);
        }
        catch { }
    }

    // Write to the centralized settings log in AppData for traceability.
    private static void WriteSettingsLog(string line)
    {
        try
        {
            if (!Zer0Talk.Utilities.LoggingPaths.Enabled) return;
            var text = $"{DateTime.Now:O} {line}{Environment.NewLine}";
            Zer0Talk.Utilities.LoggingPaths.TryWrite(Zer0Talk.Utilities.LoggingPaths.Settings, text);
        }
        catch { }
    }

    // Write to the centralized theme log in AppData for traceability.
    private static void WriteThemeLog(string line)
    {
        try
        {
            if (!Zer0Talk.Utilities.LoggingPaths.Enabled) return;
            var text = $"{DateTime.Now:O} {line}{Environment.NewLine}";
            Zer0Talk.Utilities.LoggingPaths.TryWrite(Zer0Talk.Utilities.LoggingPaths.Theme, text);
        }
        catch { }
    }

    // Write to the centralized layout log in AppData for traceability.
    private static void WriteLayoutLog(string line)
    {
        try
        {
            if (!Zer0Talk.Utilities.LoggingPaths.Enabled) return;
            var text = $"{DateTime.Now:O} {line}{Environment.NewLine}";
            Zer0Talk.Utilities.LoggingPaths.TryWrite(Zer0Talk.Utilities.LoggingPaths.Layout, text);
        }
        catch { }
    }

    // Ensure the central chat column fully stretches when both side panels are collapsed.
    private void NormalizeCentralLayout()
    {
        try
        {
            var grid = this.FindControl<Grid>("BodyGrid");
            if (grid?.ColumnDefinitions is not { Count: >= 4 }) return;
            var contacts = grid.ColumnDefinitions[1];
            var dividerL = grid.ColumnDefinitions[2];
            var chat = grid.ColumnDefinitions[3];
            bool leftHidden = contacts.Width.Value <= 0.1;
            // Ensure min widths not forcing layout when collapsed
            if (leftHidden) contacts.MinWidth = 0; else if (_leftColumnOriginalMinWidthDefinition is not null) contacts.MinWidth = _leftColumnOriginalMinWidthDefinition.Value;
            if (leftHidden) dividerL.Width = new GridLength(0, GridUnitType.Pixel);
            if (leftHidden)
            {
                // Force chat to star and clear any pixel residue.
                if (chat.Width.IsAbsolute || chat.Width.IsAuto)
                    chat.Width = new GridLength(1, GridUnitType.Star);
            }
            grid.InvalidateMeasure();
            grid.InvalidateArrange();
        }
        catch { }
    }


    // Nav rail sizing is theme-driven via XAML styles; no runtime geometry overrides.
    // [SETTINGS-OVERLAY] Inline host and proxy interactions

#if DEBUG
    private void SetSimulatedPresence(Models.PresenceStatus status)
    {
        try
        {
            if (DataContext is not MainWindowViewModel vm) return;
            var c = vm.SelectedContact;
            if (c?.IsSimulated != true) return;
            try { Zer0Talk.Services.AppServices.Contacts.SetPresence(c.UID, status, System.TimeSpan.FromSeconds(60), Models.PresenceSource.Manual); } catch { }
            c.Presence = status;
        }
        catch { }
    }

    // Apply mutual exclusivity: only one switch appears ON at a time.
    // Shield rendering rules (converter):
    //  - Grey: Verified && !Trusted
    //  - Green: Verified && Trusted
    // Persistence: Verified => Contact.IsVerified; Trusted => Contact.IsTrusted; both saved to contacts.p2e.
    private void OnVerifiedSwitchChanged(bool isOn)
    {
        if (_updatingToggles) return;
        try
        {
            if (DataContext is not MainWindowViewModel vm) return;
            var c = vm.SelectedContact;
            if (c?.IsSimulated != true) return;

            if (isOn)
            {
                // Verified-only: show Grey shield (Verified=true, Trusted=false)
                PersistSimulatedFlags(verified: true, trusted: false);
                // Enforce exclusivity in UI
                _updatingToggles = true;
                try { if (_toggleTrusted != null) _toggleTrusted.IsChecked = false; } finally { _updatingToggles = false; }
            }
            else
            {
                // Turning off Verified: clear both; no shields
                PersistSimulatedFlags(verified: false, trusted: false);
            }
            // Avoid re-raising SelectedContact to prevent re-entrancy loops.
        }
        catch { }
    }

    private void OnTrustedSwitchChanged(bool isOn)
    {
        if (_updatingToggles) return;
        try
        {
            if (DataContext is not MainWindowViewModel vm) return;
            var c = vm.SelectedContact;
            if (c?.IsSimulated != true) return;

            if (isOn)
            {
                // Trusted ON: persist Verified=false, Trusted=true (green shield shown via converter in Debug for simulated)
                PersistSimulatedFlags(verified: false, trusted: true);
                _updatingToggles = true;
                try { if (_toggleVerified != null) _toggleVerified.IsChecked = false; } finally { _updatingToggles = false; }
            }
            else
            {
                // Turning off Trusted: clear both
                PersistSimulatedFlags(verified: false, trusted: false);
            }
            // Avoid re-raising SelectedContact to prevent re-entrancy loops.
        }
        catch { }
    }

    // Persist changes to the contact model and services.
    private void PersistSimulatedFlags(bool verified, bool trusted)
    {
        try
        {
            if (DataContext is not MainWindowViewModel vm) return;
            var c = vm.SelectedContact;
            if (c?.IsSimulated != true) return;

            // Persisted verification toggle for testing and manual assignment
            c.IsVerified = verified;
            try { AppServices.Contacts.SetIsVerified(c.UID, verified, AppServices.Passphrase); } catch { }
            // Keep transient runtime verification in sync for UI shields
            c.PublicKeyVerified = verified;
            // Trusted flag persisted via services to keep stores in sync
            try { AppServices.Contacts.SetTrusted(c.UID, trusted, AppServices.Passphrase); } catch { }
            try { AppServices.Peers.SetTrusted(c.UID, trusted); } catch { }
            c.IsTrusted = trusted;
        }
        catch { }
    }

    private void SyncDebugSwitchesFromSelection()
    {
        try
        {
            if (_syncingDebugSwitches) return;
            _syncingDebugSwitches = true;
            if (DataContext is not MainWindowViewModel vm) return;
            var c = vm.SelectedContact;
            if (_toggleVerified == null || _toggleTrusted == null) return;
            // Show the debug toggle panel only for simulated contacts
            try { var panel = this.FindControl<StackPanel>("DebugSimulatedProfilePanel"); if (panel != null) panel.IsVisible = c?.IsSimulated == true; } catch { }
            _updatingToggles = true;
            try
            {
                if (c?.IsSimulated == true)
                {
                    // Initialize transient verification from persisted flag so shields reflect stored state
                    c.PublicKeyVerified = c.IsVerified;
                    // Map current model flags (persisted) to mutually exclusive UI switches:
                    // Prefer Trusted when set; otherwise Verified; else both OFF
                    // - Else both OFF
                    if (c.IsTrusted)
                    {
                        _toggleTrusted.IsChecked = true;
                        _toggleVerified.IsChecked = false;
                    }
                    else if (c.IsVerified)
                    {
                        _toggleVerified.IsChecked = true;
                        _toggleTrusted.IsChecked = false;
                    }
                    else
                    {
                        _toggleVerified.IsChecked = false;
                        _toggleTrusted.IsChecked = false;
                    }
                    // No SelectedContact raise; bindings will update from property changes.
                }
                else
                {
                    _toggleVerified.IsChecked = false;
                    _toggleTrusted.IsChecked = false;
                }
            }
            finally { _updatingToggles = false; }
        }
        catch { }
        finally { _syncingDebugSwitches = false; }
    }
    private void OnVmPropertyChangedForDebugSwitches(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        try
        {
            if (e.PropertyName == nameof(MainWindowViewModel.SelectedContact))
            {
                if (!_syncingDebugSwitches && !_updatingToggles)
                {
                    SyncDebugSwitchesFromSelection();
                }
                TryRestoreFocusAfterContactsRefresh();
            }
            // Update notification panel header when localized strings change
            else if (e.PropertyName == nameof(MainWindowViewModel.LocalizedPendingInvites) ||
                     e.PropertyName == nameof(MainWindowViewModel.LocalizedMessages) ||
                     e.PropertyName == nameof(MainWindowViewModel.LocalizedAlerts))
            {
                try { UpdateRightPanelHeaderAndControls(); } catch { }
                // Re-render panels to pick up localized empty state messages and button text
                try { RenderInvitesPanel(); } catch { }
                try { RenderMessagesPanel(); } catch { }
                try { RenderAlertsPanel(); } catch { }
            }
        }
        catch { }
    }
#endif
    
    private void ShowSettingsOverlay(string? section = null)
    {
        try
        {
            var overlay = this.FindControl<Grid>("SettingsOverlay");
            var host = this.FindControl<ContentControl>("InlineSettingsHost");
            if (overlay == null || host == null) return;

            // Settings overlay should always render with normal-window geometry,
            // even when compact mode is enabled.
            EnsureSettingsOverlayWindowGeometry();

            overlay.IsVisible = true;
            // Reset transient UI states on open: hide lingering toasts and banners
            try { SettingsProxy.ResetTransientUi(); } catch { }
            // Create view on demand to avoid early DataContext casts during window init
            SettingsView? view;
            if (host.Content is not SettingsView existingView)
            {
                view = new SettingsView();
                view.DataContext = SettingsProxy;
                host.Content = view;
            }
            else
            {
                view = existingView;
            }
            // Only focus the view when it's newly shown and safe (no context menu / not frozen)
            bool safeToFocus = true;
            try
            {
                if (IsAnyContextMenuOpen()) safeToFocus = false;
                if (DataContext is MainWindowViewModel vm && vm.IsSelectionFrozen) safeToFocus = false;
            }
            catch { }
            if (safeToFocus)
            {
                view.Focus();
            }
            try { _settingsVm?.SyncThemeFromPersisted(); } catch { }
            try { _settingsVm?.SyncProfileFromPersisted(); } catch { }
            // Always switch to the requested section if provided, ensuring reliable navigation
            if (!string.IsNullOrWhiteSpace(section))
            {
                view.SwitchToTab(section);
            }
        }
        catch { }
    }

    private void EnsureSettingsOverlayWindowGeometry()
    {
        try
        {
            if (WindowState != WindowState.Normal)
                return;

            // If compact was recently active but the setting is now off, force a normal-layout restore.
            if (!IsCompactModeEnabled() && _compactWindowBoundsCaptured)
            {
                ApplyCompactModeLayout(false);
                return;
            }

            // While compact mode is enabled, temporarily relax width constraints so settings is usable.
            if (IsCompactModeEnabled())
            {
                const double fallbackMinWidth = 980d;
                const double fallbackMinHeight = 620d;

                var targetMinWidth = _preCompactMinWidth > 0 ? _preCompactMinWidth : fallbackMinWidth;
                var targetMinHeight = _preCompactMinHeight > 0 ? _preCompactMinHeight : fallbackMinHeight;
                var targetWidth = _preCompactWindowWidth is > 0 ? _preCompactWindowWidth.Value : targetMinWidth;

                MinWidth = targetMinWidth;
                MinHeight = targetMinHeight;
                MaxWidth = double.PositiveInfinity;
                Width = Math.Max(Width, targetWidth);
            }
        }
        catch { }
    }

    private void HideSettingsOverlayIfConfirmed()
    {
        try
        {
            var overlay = this.FindControl<Grid>("SettingsOverlay");
            if (overlay == null || overlay.IsVisible == false) return;

            try
            {
                if (_settingsVm?.HasUnsavedChanges == true)
                    _settingsVm.SaveCommand.Execute(null);
            }
            catch { }

            HideSettingsOverlayImmediate();
            try { SettingsProxy.ResetTransientUi(); } catch { }
        }
        catch { }
    }

    // Attempt to restore focus to a stable element after contacts refresh if focus is null and it's safe
    private void TryRestoreFocusAfterContactsRefresh()
    {
        try
        {
            var vm = this.DataContext as MainWindowViewModel;
            if (vm == null) return;
            if (vm.IsSelectionFrozen) return; // don't interfere during freeze
            if (IsAnyContextMenuOpen()) return;
            // Only restore focus if it was previously in the contacts list;
            // this prevents stealing focus from the message input and other fields.
            if (!_lastFocusWasContactsList) return;

            var focusedNow = this.FocusManager?.GetFocusedElement();
            if (focusedNow != null) return; // nothing to do

            // Defer slightly to allow virtualization to realize containers
            var sel = vm.SelectedContact;
            if (sel == null) return;
            var list = this.FindControl<ListBox>("ContactsList");
            if (list == null) return;
            var uid = sel.UID;
            var delay = TimeSpan.FromMilliseconds(150);
            _ = Avalonia.Threading.DispatcherTimer.RunOnce(() =>
            {
                try
                {
                    if (vm.IsSelectionFrozen || IsAnyContextMenuOpen()) return;
                    if (this.FocusManager?.GetFocusedElement() != null) return;
                    var container = list.ContainerFromItem(sel) as ListBoxItem;
                    if (container != null)
                    {
                        container.Focus();
                    }
                }
                catch { }
            }, delay);
        }
        catch { }
    }

    // Tracks whether the last GotFocus event originated from within the ContactsList
    private bool _lastFocusWasContactsList;

    private void HideSettingsOverlayImmediate()
    {
        try
        {
            var overlay = this.FindControl<Grid>("SettingsOverlay");
            if (overlay != null) overlay.IsVisible = false;
            // Dispose inline settings view to stop any bindings trying to cast MainWindowVM to SettingsVM
            try
            {
                var host = this.FindControl<ContentControl>("InlineSettingsHost");
                if (host != null) host.Content = null;
            }
            catch { }
            // Notify MainWindowViewModel that settings may have changed
            try
            {
                if (DataContext is MainWindowViewModel vm) vm.RefreshSettingsDependentProperties();
            }
            catch { }
            try { ApplyCompactModeLayout(); } catch { }
        }
        catch { }
    }

    private void SettingsOverlay_Close_Click(object? sender, RoutedEventArgs e)
    {
        HideSettingsOverlayIfConfirmed();
    }
    private void SettingsOverlay_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HideSettingsOverlayIfConfirmed();
            e.Handled = true;
        }
    }

    private TextBlock? GetVisibleNotificationBellIcon()
    {
        try
        {
            if (IsCompactModeEnabled())
            {
                var compactIcon = this.FindControl<TextBlock>("NotificationRailBellIcon");
                if (compactIcon != null) return compactIcon;
            }

            var regularIcon = this.FindControl<TextBlock>("NotificationCenterBellIcon");
            if (regularIcon != null) return regularIcon;

            return this.FindControl<TextBlock>("NotificationRailBellIcon");
        }
        catch
        {
            return null;
        }
    }

    private void PendingInvites_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            // Minimal: toggle the right-side notifications panel and show the Invites host.
            // This is step 1 of the incremental migration from modal -> right-panel.
            // Reuse existing ToggleRightPanel_Click animation/logic so behavior stays consistent.
            try { ToggleRightPanel_Click(sender, e); } catch { }

            // Ensure the Invites host is visible and header reflects the active view.
            try { ShowInvitesHost(); } catch { }

            // Refresh ViewModel aggregated state so badges/counts update immediately.
            try { if (DataContext is MainWindowViewModel vm) { vm.RefreshHasPendingInvites(); } } catch { }

            // Render invites immediately so the user sees content in the right panel.
            try { RenderInvitesPanel(); } catch { }
            try { AttachRightPanelEventHandlers(); } catch { }
        }
        catch { }
    }

    private void RefreshPendingInviteFlag()
    {
        try
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.GetType().GetProperty("HasPendingInvites")?.SetValue(vm, AppServices.ContactRequests.PendingInboundRequests.Count > 0);
            }
        }
        catch { }
    }

    // ...existing code...
    private void ShowVerificationRequestPopup(string uid)
    {
        try
        {
            // If already showing for same uid, bring to front
            if (_verifyReqPopup != null && _verifyReqUid == uid)
            {
                _verifyReqPopup.Activate();
                return;
            }
            _verifyReqUid = uid;
            var contact = AppServices.Contacts.Contacts.FirstOrDefault(c => string.Equals(c.UID, uid, StringComparison.OrdinalIgnoreCase));
            var dn = contact?.DisplayName ?? uid;
            var win = new Window
            {
                Title = "Verification Request",
                MinWidth = 440,
                MaxWidth = 600,
                MinHeight = 200,
                MaxHeight = 400,
                CanResize = false,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ExtendClientAreaToDecorationsHint = true,
                ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome,
                ExtendClientAreaTitleBarHeightHint = 32
            };
            var root = new StackPanel { Margin = new Thickness(12), Spacing = 8, MaxWidth = 560 };
            root.Children.Add(new TextBlock { 
                Text = $"{dn} ({uid}) wants to verify.", 
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                MaxWidth = 520
            });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
            var decline = new Button { Content = "Decline" };
            var start = new Button { Content = "Start", IsDefault = true };
            row.Children.Add(decline); row.Children.Add(start);
            root.Children.Add(row);
            win.Content = root;

            start.Click += async (_, __) =>
            {
                try
                {
                    // Open local verification modal; do not resend 0xC4 (peer already asked)
                    _ = await AppServices.Dialogs.ShowVerificationDialogAsync(dn, uid);
                }
                catch { }
                finally { win.Close(); _verifyReqPopup = null; _verifyReqUid = null; }
            };
            decline.Click += async (_, __) =>
            {
                try
                {
                    using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await AppServices.ContactRequests.CancelManualVerificationAsync(uid, cts.Token, AppServices.Identity.DisplayName ?? "You");
                }
                catch { }
                finally { win.Close(); _verifyReqPopup = null; _verifyReqUid = null; }
            };
            _verifyReqPopup = win;
            win.Closed += (_, __) =>
            {
                if (!ReferenceEquals(_verifyReqPopup, win)) return;
                _verifyReqPopup = null;
                _verifyReqUid = null;
            };
            // Incoming verification requests arrive asynchronously. Keep this prompt modeless so it
            // cannot disable the main window and make taskbar restoration beep or require another click.
            win.Show(this);
            win.Activate();
        }
        catch { }
    }

    private void DismissVerificationRequestPopup(string uid)
    {
        try
        {
            if (_verifyReqPopup != null && _verifyReqUid == uid)
            {
                _verifyReqPopup.Close();
                _verifyReqPopup = null; _verifyReqUid = null;
            }
        }
        catch { }
    }

    private async void StartVerification_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (DataContext is not MainWindowViewModel vm) return;
            var c = vm.SelectedContact;
            if (c == null) return;
            var uid = c.UID;
            var dn = c.DisplayName ?? uid;
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(45));
            // Send a manual verification request (0xC4) so the peer sees a notification
            var requestSent = false;
            try { requestSent = await AppServices.ContactRequests.StartManualVerificationAsync(uid, cts.Token); } catch { }
            if (!requestSent)
            {
                try
                {
                    AppServices.Notifications.PostSecurityEvent(
                        uid,
                        dn,
                        "Verification Request Failed",
                        $"Could not send a verification request to {dn}. Reconnect and try again.",
                        Models.NotificationType.Warning);
                }
                catch { }
                return;
            }
            // Open local modal and run coordinated verify flow (both sides must press Verify)
            _ = await AppServices.Dialogs.ShowVerificationDialogAsync(dn, uid);
        }
        catch { }
    }

    // (method moved above)

    private void SetLeftVisibility(bool visible)
    {
        var grid = this.FindControl<Grid>("BodyGrid");
        if (grid?.ColumnDefinitions is { Count: >= 4 })
        {
            var leftRoot = this.FindControl<Grid>("LeftPanelRoot");
            grid.ColumnDefinitions[1].Width = visible ? new GridLength(280, GridUnitType.Pixel)
                                                      : new GridLength(0, GridUnitType.Pixel);
            if (leftRoot != null) leftRoot.IsVisible = visible;
        }
    }

    private void SetRightVisibility(bool visible)
    {
        try
        {
            var popup = this.FindControl<Popup>("NotificationDropPopup");
            if (popup != null) popup.IsOpen = visible;
        }
        catch { }
    }

    private void UpdateDebugToolbarWindow()
    {
        try
        {
            if (DataContext is not MainWindowViewModel vm || !vm.IsDebugUi)
            {
                try { _debugToolbarWindow?.Close(); } catch { }
                _debugToolbarWindow = null;
                return;
            }

            if (_debugToolbarWindow != null)
            {
                try { _debugToolbarWindow.Activate(); } catch { }
                return;
            }

            var window = new Window
            {
                Title = "Debug Toolbar",
                Width = 430,
                Height = 96,
                MinWidth = 380,
                MinHeight = 86,
                CanResize = false,
                Topmost = true,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Background = this.Background,
                SystemDecorations = SystemDecorations.BorderOnly,
                Content = BuildDebugToolbarContent(vm)
            };

            try
            {
                var p = this.Position;
                window.Position = new PixelPoint(p.X + 80, p.Y + 90);
            }
            catch { }

            window.Closed += (_, __) =>
            {
                if (ReferenceEquals(_debugToolbarWindow, window))
                    _debugToolbarWindow = null;
            };

            _debugToolbarWindow = window;
            window.Show();
        }
        catch { }
    }

    private Control BuildDebugToolbarContent(MainWindowViewModel vm)
    {
        var root = new Border
        {
            Padding = new Thickness(10),
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Gray,
            CornerRadius = new CornerRadius(8)
        };

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left
        };

        row.Children.Add(new Button { Content = "Sim Invite", MinWidth = 70, Command = vm.SimulateInviteCommand });
        row.Children.Add(new Button { Content = "Info", MinWidth = 55, Command = vm.TestInfoToastCommand });
        row.Children.Add(new Button { Content = "Warn", MinWidth = 55, Command = vm.TestWarningToastCommand });
        row.Children.Add(new Button { Content = "Error", MinWidth = 55, Command = vm.TestErrorToastCommand });
        row.Children.Add(new Button { Content = "Msg", MinWidth = 55, Command = vm.TestMessageToastCommand });

        var upd = new Button { Content = "Update Test", MinWidth = 88 };
        upd.Click += (_, __) => TestUpdateNotification_Click(_, __);
        row.Children.Add(upd);

        var badge = new Button { Content = "Toggle Badge", MinWidth = 95 };
        badge.Click += (_, __) => ToggleUpdateBadge_Click(_, __);
        row.Children.Add(badge);

        root.Child = row;
        return root;
    }

    private enum RightPanelView
    {
        Invites,
        Messages,
        Alerts
    }

    private RightPanelView _rightPanelView = RightPanelView.Invites;
    private bool _rightPanelViewRestored;

    // Helpers to switch the content hosts inside the right notifications panel.
    // Kept as top-level private methods (not nested) so they can be incrementally extended and tested.
    private void ShowInvitesHost() => SwitchRightPanelView(RightPanelView.Invites);

    private void ShowMessagesHost() => SwitchRightPanelView(RightPanelView.Messages);

    private void ShowAlertsHost() => SwitchRightPanelView(RightPanelView.Alerts);

    private void SwitchRightPanelView(RightPanelView target)
    {
        try
        {
            _rightPanelView = target;
            try { AppServices.Settings.Settings.LastNotificationCenterView = (int)target; } catch { }
            var invitesHost = this.FindControl<ScrollViewer>("InvitesHost");
            var messagesHost = this.FindControl<ScrollViewer>("MessagesHost");
            var alertsHost = this.FindControl<ScrollViewer>("AlertsHost");
            if (invitesHost != null) invitesHost.IsVisible = target == RightPanelView.Invites;
            if (messagesHost != null) messagesHost.IsVisible = target == RightPanelView.Messages;
            if (alertsHost != null) alertsHost.IsVisible = target == RightPanelView.Alerts;
        }
        catch { }
        try { UpdateRightPanelHeaderAndControls(); } catch { }
        try { UpdateNotifTabHighlight(); } catch { }
    }

    private void RestoreRightPanelViewIfNeeded()
    {
        if (_rightPanelViewRestored) return;
        _rightPanelViewRestored = true;

        try
        {
            var stored = AppServices.Settings.Settings.LastNotificationCenterView;
            var target = stored switch
            {
                1 => RightPanelView.Messages,
                2 => RightPanelView.Alerts,
                _ => RightPanelView.Invites
            };

            SwitchRightPanelView(target);
        }
        catch
        {
            try { SwitchRightPanelView(RightPanelView.Invites); } catch { }
        }
    }

    private void UpdateRightPanelHeaderAndControls()
    {
        try
        {
            var title = this.FindControl<TextBlock>("NotificationsTitle");
            if (title != null)
            {
                var vm = DataContext as MainWindowViewModel;
                if (vm != null)
                {
                    title.Text = _rightPanelView switch
                    {
                        RightPanelView.Invites => vm.LocalizedPendingInvites,
                        RightPanelView.Messages => vm.LocalizedMessages,
                        RightPanelView.Alerts => vm.LocalizedAlerts,
                        _ => "Notifications"
                    };
                }
                else
                {
                    title.Text = _rightPanelView switch
                    {
                        RightPanelView.Invites => "Pending Invites",
                        RightPanelView.Messages => "Messages",
                        RightPanelView.Alerts => "Alerts",
                        _ => "Notifications"
                    };
                }
            }
        }
        catch { }
        try
        {
            var rejectBtn = this.FindControl<Button>("RejectAllInvitesBtn");
            if (rejectBtn != null) rejectBtn.IsVisible = _rightPanelView == RightPanelView.Invites;
        }
        catch { }
        try
        {
            var markBtn = this.FindControl<Button>("MarkAllMessagesBtn");
            if (markBtn != null) markBtn.IsVisible = _rightPanelView == RightPanelView.Messages;
        }
        catch { }
        try
        {
            var clearAlertsBtn = this.FindControl<Button>("ClearAllAlertsBtn");
            if (clearAlertsBtn != null) clearAlertsBtn.IsVisible = _rightPanelView == RightPanelView.Alerts;
        }
        catch { }
        try
        {
            var prevBtn = this.FindControl<Button>("NotifPrevBtn");
            if (prevBtn != null) prevBtn.IsEnabled = true; // Always enabled for circular navigation
        }
        catch { }
        try
        {
            var nextBtn = this.FindControl<Button>("NotifNextBtn");
            if (nextBtn != null) nextBtn.IsEnabled = true; // Always enabled for circular navigation
        }
        catch { }
    }

    private static string TrimUidPrefix(string uid)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(uid)) return string.Empty;
            return uid.StartsWith("usr-", StringComparison.Ordinal) && uid.Length > 4 ? uid.Substring(4) : uid;
        }
        catch { return string.Empty; }
    }

    private static string GetFluentNotificationGlyph(Models.NotificationType? type, bool isMessage, bool isSecurityEvent = false)
    {
        if (isSecurityEvent) return "\uEA18";
        if (isMessage) return "\uE8BD";
        return type switch
        {
            Models.NotificationType.Error => "\uE783",
            Models.NotificationType.Warning => "\uE7BA",
            Models.NotificationType.Update => "\uE895",
            Models.NotificationType.Success => "\uE73E",
            Models.NotificationType.Information => "\uE946",
            _ => "\uE946"
        };
    }

    // Ensure the right-panel content hosts exist and are initialized.
    // This creates lightweight placeholders if the XAML host elements are missing (defensive init).
    private void EnsureRightPanelHostsInitialized()
    {
        try
        {
            var notifCard = this.FindControl<Border>("NotifDropCard");
            if (notifCard == null) return;

            var invitesHost = this.FindControl<ScrollViewer>("InvitesHost");
            var messagesHost = this.FindControl<ScrollViewer>("MessagesHost");
            var alertsHost = this.FindControl<ScrollViewer>("AlertsHost");

            // Hosts are declared in XAML; nothing to create dynamically.
            // This guard keeps callers safe if control tree is not yet built.
            _ = invitesHost; _ = messagesHost; _ = alertsHost;
            RestoreRightPanelViewIfNeeded();
        }
        catch { }
    }

    // Event handler fields for right panel live updates
    private Action? _rightPanelPendingChangedHandler;
    private Action? _rightPanelNoticesChangedHandler;
    private Action? _rightPanelSecurityEventsChangedHandler;
    // UI handlers for header buttons so we can detach them safely
    private EventHandler<RoutedEventArgs>? _rejectAllInvitesHandler;
    private EventHandler<RoutedEventArgs>? _markAllMessagesHandler;
    private EventHandler<RoutedEventArgs>? _clearAllAlertsHandler;
    private bool _rightPanelButtonsWired;

    private void AttachRightPanelEventHandlers()
    {
        try
        {
            if (_rightPanelPendingChangedHandler == null)
            {
                _rightPanelPendingChangedHandler = () =>
                {
                    try
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            try
                            {
                                if (_rightPanelView == RightPanelView.Invites)
                                {
                                    RenderInvitesPanel();
                                }
                                if (DataContext is MainWindowViewModel vm) vm.RefreshHasPendingInvites();
                            }
                            catch { }
                        });
                    }
                    catch { }
                };
                try { AppServices.ContactRequests.PendingChanged += _rightPanelPendingChangedHandler; } catch { }
            }
            if (_rightPanelNoticesChangedHandler == null)
            {
                _rightPanelNoticesChangedHandler = () =>
                {
                    try
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            try
                            {
                                if (_rightPanelView == RightPanelView.Messages)
                                {
                                    RenderMessagesPanel();
                                }
                                else if (_rightPanelView == RightPanelView.Alerts)
                                {
                                    RenderAlertsPanel();
                                }
                                try { RefreshUpdateTagUi(); } catch { }
                                if (DataContext is MainWindowViewModel vm) vm.RefreshHasPendingInvites();
                            }
                            catch { }
                        });
                    }
                    catch { }
                };
                try { AppServices.Notifications.NoticesChanged += _rightPanelNoticesChangedHandler; } catch { }
            }
            if (_rightPanelSecurityEventsChangedHandler == null)
            {
                _rightPanelSecurityEventsChangedHandler = () =>
                {
                    try
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            try
                            {
                                if (_rightPanelView == RightPanelView.Alerts)
                                {
                                    RenderAlertsPanel();
                                }
                                if (DataContext is MainWindowViewModel vm) vm.RefreshHasPendingInvites();
                            }
                            catch { }
                        });
                    }
                    catch { }
                };
                try { AppServices.Notifications.SecurityEventsChanged += _rightPanelSecurityEventsChangedHandler; } catch { }
            }
            if (!_rightPanelButtonsWired)
            {
                try
                {
                    var rejectBtn = this.FindControl<Button>("RejectAllInvitesBtn");
                    var markAllBtn = this.FindControl<Button>("MarkAllMessagesBtn");
                    var clearAlertsBtn = this.FindControl<Button>("ClearAllAlertsBtn");
                    if (rejectBtn != null)
                    {
                        _rejectAllInvitesHandler ??= new EventHandler<RoutedEventArgs>(RejectAllInvites_Click);
                        rejectBtn.Click += _rejectAllInvitesHandler;
                    }
                    if (markAllBtn != null)
                    {
                        _markAllMessagesHandler ??= new EventHandler<RoutedEventArgs>(MarkAllMessages_Click);
                        markAllBtn.Click += _markAllMessagesHandler;
                    }
                    if (clearAlertsBtn != null)
                    {
                        _clearAllAlertsHandler ??= new EventHandler<RoutedEventArgs>(ClearAllAlerts_Click);
                        clearAlertsBtn.Click += _clearAllAlertsHandler;
                    }
                    _rightPanelButtonsWired = true;
                }
                catch { }
            }
            try { RestoreRightPanelViewIfNeeded(); } catch { }
            try { UpdateNotifTabHighlight(); } catch { }
            try { RenderInvitesPanel(); } catch { }
        }
        catch { }
    }

    private void NotifPrev_Click(object? sender, RoutedEventArgs e) { /* Replaced by tab strip */ }
    private void NotifNext_Click(object? sender, RoutedEventArgs e) { /* Replaced by tab strip */ }

    private void DetachRightPanelEventHandlers()
    {
        try
        {
            if (_rightPanelPendingChangedHandler != null)
            {
                try { AppServices.ContactRequests.PendingChanged -= _rightPanelPendingChangedHandler; } catch { }
                _rightPanelPendingChangedHandler = null;
            }
        }
        catch { }
        try
        {
            if (_rightPanelNoticesChangedHandler != null)
            {
                try { AppServices.Notifications.NoticesChanged -= _rightPanelNoticesChangedHandler; } catch { }
                _rightPanelNoticesChangedHandler = null;
            }
        }
        catch { }
        try
        {
            if (_rightPanelSecurityEventsChangedHandler != null)
            {
                try { AppServices.Notifications.SecurityEventsChanged -= _rightPanelSecurityEventsChangedHandler; } catch { }
                _rightPanelSecurityEventsChangedHandler = null;
            }
        }
        catch { }
        try
        {
            if (_rightPanelButtonsWired)
            {
                try
                {
                    var rejectBtn = this.FindControl<Button>("RejectAllInvitesBtn");
                    if (rejectBtn != null && _rejectAllInvitesHandler != null) rejectBtn.Click -= _rejectAllInvitesHandler;
                }
                catch { }
                try
                {
                    var markAllBtn = this.FindControl<Button>("MarkAllMessagesBtn");
                    if (markAllBtn != null && _markAllMessagesHandler != null) markAllBtn.Click -= _markAllMessagesHandler;
                }
                catch { }
                try
                {
                    var clearAlertsBtn = this.FindControl<Button>("ClearAllAlertsBtn");
                    if (clearAlertsBtn != null && _clearAllAlertsHandler != null) clearAlertsBtn.Click -= _clearAllAlertsHandler;
                }
                catch { }
                _rejectAllInvitesHandler = null;
                _markAllMessagesHandler = null;
                _clearAllAlertsHandler = null;
                _rightPanelButtonsWired = false;
            }
        }
        catch { }
    }

    private async void RejectAllInvites_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            // Play warning sound when dialog appears
            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    await AppServices.AudioNotifications.PlayCustomSoundAsync("ui-10-smooth-warnnotify-sound-effect-365842.mp3");
                }
                catch { }
            });

            // Get localized strings
            var title = Services.AppServices.Localization.GetString("Dialogs.ClearInvitesTitle", "Reject all invites");
            var message = Services.AppServices.Localization.GetString("Dialogs.ClearInvitesMessage", 
                "Are you sure you want to reject all pending contact invites? This cannot be undone.");
            var rejectAllText = Services.AppServices.Localization.GetString("Dialogs.RejectAll", "Reject All");
            var cancelText = Services.AppServices.Localization.GetString("Common.Cancel", "Cancel");

            bool confirmed = false;
            try
            {
                confirmed = await AppServices.Dialogs.ConfirmWarningAsync(title, message, rejectAllText, cancelText);
            }
            catch { }
            if (!confirmed) return;

            if (DataContext is MainWindowViewModel vm)
            {
                try { vm.ClearInvitesCommand.Execute(null); } catch { }
                try { RenderInvitesPanel(); vm.RefreshHasPendingInvites(); } catch { }
            }
            else
            {
                // Fallback: clear via service and optimistically clear notices
                try
                {
                    var pending = AppServices.ContactRequests.PendingInboundRequests.ToList();
                    var origins = pending.Select(p => p.Uid).Where(u => !string.IsNullOrWhiteSpace(u)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    // Optimistically remove notices
                    try { AppServices.Notifications.RemoveNoticesForOrigins(origins); } catch { }
                    // Clear pending invites
                    try { AppServices.ContactRequests.ClearAllPendingInbound(); } catch { }
                    try { RenderInvitesPanel(); } catch { }
                }
                catch { }
            }
        }
        catch { }
    }

    private void MarkAllMessages_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (DataContext is MainWindowViewModel vm)
            {
                try { vm.MarkAllNotificationMessagesReadAndClear(); } catch { }
                try { RenderMessagesPanel(); vm.RefreshHasPendingInvites(); } catch { }
            }
            else
            {
                try
                {
                    try { AppServices.Notifications.ClearNotices(); } catch { }
                    try { RenderMessagesPanel(); } catch { }
                }
                catch { }
            }
        }
        catch { }
    }

    private void ClearAllAlerts_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            try { AppServices.Notifications.ClearPersistentGeneralAlerts(); } catch { }
            try { AppServices.Notifications.ClearSecurityEvents(); } catch { }
            try { RenderAlertsPanel(); } catch { }
            try { RefreshUpdateTagUi(); } catch { }
            if (DataContext is MainWindowViewModel vm)
            {
                try { vm.RefreshHasPendingInvites(); } catch { }
            }
        }
        catch { }
    }

    private void RefreshUpdateTagUi()
    {
        try
        {
            var tagButton = this.FindControl<Button>("UpdateTagButton");
            if (tagButton == null) return;

            var hasRealPending = AppServices.AutoUpdate.HasPendingUpdate;
            var hasVisibleTag = hasRealPending || _simulatedUpdateBadgeVisible;
            tagButton.IsVisible = hasVisibleTag;
            ToolTip.SetTip(tagButton, hasRealPending
                ? Services.AppServices.Localization.GetString("MainWindow.UpdateTagTooltip", "Update available")
                : "Simulated update badge test");

            var acceptMenuItem = this.FindControl<MenuItem>("UpdateTagAcceptMenuItem");
            if (acceptMenuItem != null)
            {
                acceptMenuItem.Header = Services.AppServices.Localization.GetString("MainWindow.UpdateTagAccept", "Accept Update");
                acceptMenuItem.IsEnabled = hasRealPending;
            }

            var refuseMenuItem = this.FindControl<MenuItem>("UpdateTagRefuseMenuItem");
            if (refuseMenuItem != null)
            {
                refuseMenuItem.Header = Services.AppServices.Localization.GetString("MainWindow.UpdateTagRefuse", "Refuse (Postpone)");
                refuseMenuItem.IsEnabled = hasRealPending;
            }

            var retryMenuItem = this.FindControl<MenuItem>("UpdateTagRetryMenuItem");
            if (retryMenuItem != null)
            {
                retryMenuItem.Header = Services.AppServices.Localization.GetString("MainWindow.UpdateTagRetry", "Retry Update Check");
                retryMenuItem.IsEnabled = hasRealPending;
            }

            var text = this.FindControl<TextBlock>("UpdateTagText");
            if (text != null)
            {
                var version = hasRealPending ? AppServices.AutoUpdate.PendingUpdateVersion : null;
                var updateLabel = Services.AppServices.Localization.GetString("MainWindow.UpdateTag", "Update");
                text.Text = string.IsNullOrWhiteSpace(version)
                    ? (hasRealPending ? updateLabel : "Update Test")
                    : $"{updateLabel} {version}";
            }
        }
        catch { }
    }

    private void UpdateTagButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var button = sender as Button ?? this.FindControl<Button>("UpdateTagButton");
            if (button?.ContextMenu == null) return;
            button.ContextMenu.PlacementTarget = button;
            button.ContextMenu.Open(button);
            e.Handled = true;
        }
        catch { }
    }

    private async void UpdateTagAccept_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (!AppServices.AutoUpdate.HasPendingUpdate) return;
            var started = await AppServices.AutoUpdate.InstallPendingUpdateAsync(CancellationToken.None);
            if (!started)
            {
                var startFailed = Services.AppServices.Localization.GetString("MainWindow.UpdateTagInstallStartFailed", "Update request could not start. Please retry update check.");
                try { AppServices.Notifications.PostNotice(Models.NotificationType.Warning, startFailed, isPersistent: false); } catch { }
            }
        }
        catch { }
        finally
        {
            try { RefreshUpdateTagUi(); } catch { }
        }
    }

    private void UpdateTagRefuse_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (!AppServices.AutoUpdate.HasPendingUpdate) return;
            if (AppServices.AutoUpdate.PostponePendingUpdate(out var postponeUntilLocal))
            {
                var postponedUntilTemplate = Services.AppServices.Localization.GetString("MainWindow.UpdateTagPostponedUntil", "Update postponed until {0}.");
                var postponedBody = Services.AppServices.Localization.GetString("MainWindow.UpdateTagPostponedBody", "Update postponed. You can select Retry Update at any time to check again and install now.");
                AppServices.Notifications.PostNotice(
                    Models.NotificationType.Update,
                    string.Format(CultureInfo.CurrentCulture, postponedUntilTemplate, postponeUntilLocal.ToString("g", CultureInfo.CurrentCulture)),
                    originUid: null,
                    fullBody: postponedBody,
                    isPersistent: true);
            }
        }
        catch { }
        finally
        {
            try { RefreshUpdateTagUi(); } catch { }
        }
    }

    private async void UpdateTagRetry_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (!AppServices.AutoUpdate.HasPendingUpdate) return;
            await AppServices.AutoUpdate.CheckForUpdatesAsync(userInitiated: true, CancellationToken.None);
        }
        catch { }
        finally
        {
            try { RefreshUpdateTagUi(); } catch { }
        }
    }

    private void TestUpdateNotification_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            AppServices.Notifications.PostNotice(
                Models.NotificationType.Update,
                "This is a simulated update notification for testing the tray and badge.",
                originUid: null,
                fullBody: "This simulated update notification should not trigger the real auto-update flow.",
                isPersistent: false);
        }
        catch { }
    }

    private void ToggleUpdateBadge_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            _simulatedUpdateBadgeVisible = !_simulatedUpdateBadgeVisible;
            RefreshUpdateTagUi();
        }
        catch { }
    }

    // Render the Invites host contents from the ContactRequestsService pending list.
    private void RenderInvitesPanel()
    {
        try
        {
            var popup = this.FindControl<Popup>("NotificationDropPopup");
            if (popup?.IsOpen != true) return;
            // Always run UI mutations on UI thread
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var invitesStack = this.FindControl<StackPanel>("InvitesStack");
                    if (invitesStack == null) return;
                    invitesStack.Children.Clear();
                    var rawInvites = AppServices.ContactRequests.PendingInboundRequests.OrderByDescending(p => p.ReceivedAt).ToList();
                    var vm = DataContext as MainWindowViewModel;
                    var invites = rawInvites
                        .Where(p => vm == null || !vm.ShouldSuppressInvite(p.Uid))
                        .ToList();
                    
                    // Get localized strings
                    var acceptText = vm?.LocalizedAccept ?? "Accept";
                    var rejectText = vm?.LocalizedReject ?? "Reject";
                    
                    foreach (var p in invites)
                    {
                        var txt = new TextBlock { Text = $"{p.DisplayName} ({p.Uid})", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
                        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
                        row.Children.Add(txt);
                        var accept = new Button { Content = acceptText, Margin = new Thickness(6,0,0,0), Padding = new Thickness(8,2) };
                        var reject = new Button { Content = rejectText, Margin = new Thickness(6,0,0,0), Padding = new Thickness(8,2) };
                        Grid.SetColumn(accept, 1); Grid.SetColumn(reject, 2);
                        accept.Click += async (_, __) => 
                        { 
                            try 
                            { 
                                await AppServices.ContactRequests.AcceptPendingAsync(p.Nonce); 
                                if (DataContext is MainWindowViewModel vm) 
                                { 
                                    vm.AddOptimisticCleared(p.Uid);
                                    // Remove any related notifications
                                    var origins = new[] { p.Uid };
                                    try { AppServices.Notifications.RemoveNoticesForOrigins(origins); } catch { }
                                } 
                                RenderInvitesPanel(); 
                            } 
                            catch { } 
                        };
                        reject.Click += async (_, __) => 
                        { 
                            try 
                            { 
                                await AppServices.ContactRequests.RejectPendingAsync(p.Nonce); 
                                if (DataContext is MainWindowViewModel vm) 
                                { 
                                    vm.AddOptimisticCleared(p.Uid);
                                    // Remove any related notifications
                                    var origins = new[] { p.Uid };
                                    try { AppServices.Notifications.RemoveNoticesForOrigins(origins); } catch { }
                                } 
                                RenderInvitesPanel(); 
                            } 
                            catch { } 
                        };
                        row.Children.Add(accept); row.Children.Add(reject);
                        // Use blue border to match contact invite toast notifications
                        var blueBorder = new SolidColorBrush(Color.FromArgb(255, 33, 150, 243));
                        invitesStack.Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 300, Padding = new Thickness(6), Background = (IBrush?)Application.Current?.FindResource("App.Surface"), BorderBrush = blueBorder, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6), Child = row });
                    }
                    if (invites.Count == 0)
                    {
                        var emptyText = vm?.LocalizedNoPendingInvites ?? "No pending invites.";
                        invitesStack.Children.Add(new TextBlock { Text = emptyText, Opacity = 0.7 });
                    }
                }
                catch { }
            }, DispatcherPriority.Background);
        }
        catch { }
    }

    // Render the Messages host contents from the notification service snapshot.
    private void RenderMessagesPanel()
    {
        try
        {
            var popup = this.FindControl<Popup>("NotificationDropPopup");
            if (popup?.IsOpen != true) return;
            var noticesSnapshot = AppServices.Notifications.Notices?
                .Where(n => n.IsMessage)
                .ToList() ?? new List<NotificationService.NotificationItem>();
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var messagesStack = this.FindControl<StackPanel>("MessagesStack");
                    if (messagesStack == null) return;
                    messagesStack.Children.Clear();
                    var notices = noticesSnapshot
                        .OrderByDescending(n => n.IsPriority)
                        .ThenByDescending(n => n.IsMention)
                        .ThenByDescending(n => n.IsUnread)
                        .ThenByDescending(n => n.Utc)
                        .ToList();
                    var vm = DataContext as MainWindowViewModel;
                    foreach (var notice in notices)
                    {
                        messagesStack.Children.Add(BuildNotificationMessageEntry(notice));
                    }
                    // Starred messages from current conversation
                    var starred = vm?.Messages.Where(m => m.IsStarred).OrderByDescending(m => m.Timestamp).ToList();
                    if (starred?.Count > 0)
                    {
                        if (notices.Count > 0)
                            messagesStack.Children.Add(BuildSectionSeparator("Starred"));
                        foreach (var msg in starred)
                            messagesStack.Children.Add(BuildStarredMessageEntry(msg, vm!));
                    }
                    if (notices.Count == 0 && (starred == null || starred.Count == 0))
                    {
                        var emptyText = vm?.LocalizedNoRecentMessages ?? "No recent messages.";
                        messagesStack.Children.Add(new TextBlock { Text = emptyText, Opacity = 0.7 });
                    }
                }
                catch { }
            }, DispatcherPriority.Background);
        }
        catch { }
    }

    private Control BuildNotificationMessageEntry(NotificationService.NotificationItem notice)
    {
        var accentBrush = (IBrush?)Application.Current?.FindResource("App.Accent") ?? Brushes.DodgerBlue;
        var surfaceBrush = (IBrush?)Application.Current?.FindResource("App.Surface") ?? Brushes.Transparent;

        var contentStack = new StackPanel { Spacing = 4 };

        var displayTitle = !string.IsNullOrWhiteSpace(notice.Title)
            ? notice.Title
            : TrimUidPrefix(notice.OriginUid ?? string.Empty);
        if (string.IsNullOrWhiteSpace(displayTitle))
        {
            displayTitle = Services.AppServices.Localization.GetString("MainWindow.MessageFallback", "Message");
        }
        var titleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
        titleRow.Children.Add(new TextBlock
        {
            Text = GetFluentNotificationGlyph(Models.NotificationType.Information, isMessage: true),
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 14,
            Foreground = accentBrush,
            VerticalAlignment = VerticalAlignment.Top
        });

        var titleText = new TextBlock
        {
            Text = displayTitle,
            FontWeight = notice.IsUnread ? FontWeight.Bold : FontWeight.SemiBold
        };
        Grid.SetColumn(titleText, 1);
        titleRow.Children.Add(titleText);
        contentStack.Children.Add(titleRow);

        var bodyText = notice.FullBody ?? notice.Body;
        if (!string.IsNullOrWhiteSpace(bodyText))
        {
            contentStack.Children.Add(new TextBlock
            {
                Text = bodyText,
                TextWrapping = TextWrapping.Wrap
            });
        }

        var incomingText = Services.AppServices.Localization.GetString("MainWindow.Incoming", "Incoming");
        var outgoingText = Services.AppServices.Localization.GetString("MainWindow.Outgoing", "Outgoing");
        var unreadText = Services.AppServices.Localization.GetString("MainWindow.Unread", "Unread");
        var readText = Services.AppServices.Localization.GetString("MainWindow.Read", "Read");
        var metaPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        metaPanel.Children.Add(new TextBlock
        {
            Text = notice.IsIncoming ? incomingText : outgoingText,
            FontSize = 11,
            Opacity = 0.65
        });
        metaPanel.Children.Add(new TextBlock
        {
            Text = notice.IsUnread ? unreadText : readText,
            FontSize = 11,
            Opacity = notice.IsUnread ? 0.8 : 0.6
        });
        if (notice.IsPriority)
        {
            metaPanel.Children.Add(new TextBlock
            {
                Text = "VIP",
                FontSize = 11,
                Opacity = 0.82,
                Foreground = accentBrush
            });
        }
        if (notice.IsMention)
        {
            metaPanel.Children.Add(new TextBlock
            {
                Text = "Mention",
                FontSize = 11,
                Opacity = 0.82,
                Foreground = accentBrush
            });
        }
        metaPanel.Children.Add(new TextBlock
        {
            Text = notice.Utc.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture),
            FontSize = 11,
            Opacity = 0.6
        });
        contentStack.Children.Add(metaPanel);

        var card = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.Hand),
            Margin = new Thickness(0, 0, 0, 6),
            Padding = new Thickness(8),
            Background = surfaceBrush,
            BorderBrush = notice.IsUnread ? accentBrush : Brushes.Transparent,
            BorderThickness = new Thickness(4, 0, 0, 0),
            CornerRadius = new CornerRadius(4),
            Child = contentStack
        };
        card.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
            {
                if (!string.IsNullOrWhiteSpace(notice.OriginUid) && DataContext is MainWindowViewModel vm)
                    vm.FocusConversation(notice.OriginUid);
            }
        };
        return card;
    }

    private Control BuildSectionSeparator(string label)
    {
        var border = new Border
        {
            Margin = new Thickness(0, 8, 0, 4),
            BorderBrush = (IBrush?)Application.Current?.FindResource("App.Border") ?? Brushes.Gray,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 4)
        };
        border.Child = new TextBlock
        {
            Text = label,
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Opacity = 0.65
        };
        return border;
    }

    private Control BuildStarredMessageEntry(Message msg, MainWindowViewModel vm)
    {
        var starYellow = new SolidColorBrush(Color.Parse("#FFD700"));
        var surfaceBrush = (IBrush?)Application.Current?.FindResource("App.Surface") ?? Brushes.Transparent;

        var contentStack = new StackPanel { Spacing = 4 };

        // Title row: glowing star + sender label
        var titleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 6 };
        var starGlyph = new TextBlock
        {
            Text = "\uE734",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 14,
            Foreground = starYellow,
            VerticalAlignment = VerticalAlignment.Center
        };
        starGlyph.Effect = new Avalonia.Media.DropShadowEffect
        {
            Color = Colors.Gold,
            BlurRadius = 8,
            OffsetX = 0,
            OffsetY = 0,
            Opacity = 0.9
        };
        var isOwn = string.Equals(msg.SenderUID, vm.LoggedInUidFull, StringComparison.OrdinalIgnoreCase);
        var senderLabel = new TextBlock
        {
            Text = isOwn ? "You" : TrimUidPrefix(msg.SenderUID ?? string.Empty),
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(senderLabel, 1);
        var unstarBtn = new Button
        {
            Width = 22, Height = 22,
            MinWidth = 22, MinHeight = 22,
            VerticalAlignment = VerticalAlignment.Center
        };
        unstarBtn.Classes.Add("icon-button");
        ToolTip.SetTip(unstarBtn, "Unstar");
        unstarBtn.Content = new TextBlock
        {
            Text = "\uE8D9",
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 11
        };
        unstarBtn.Click += (_, _) =>
        {
            vm.ToggleStarMessageCommand.Execute(msg.Id);
            RenderMessagesPanel();
        };
        Grid.SetColumn(unstarBtn, 2);
        titleRow.Children.Add(starGlyph);
        titleRow.Children.Add(senderLabel);
        titleRow.Children.Add(unstarBtn);
        contentStack.Children.Add(titleRow);

        // Body: message content trimmed
        var body = msg.Content ?? string.Empty;
        if (body.Length > 120) body = string.Concat(body.AsSpan(0, 120), "\u2026");
        if (!string.IsNullOrWhiteSpace(body))
        {
            contentStack.Children.Add(new TextBlock
            {
                Text = body,
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.85
            });
        }

        // Timestamp
        contentStack.Children.Add(new TextBlock
        {
            Text = msg.Timestamp.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture),
            FontSize = 11,
            Opacity = 0.6
        });

        var card = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.Hand),
            Margin = new Thickness(0, 0, 0, 4),
            Padding = new Thickness(8),
            Background = surfaceBrush,
            BorderBrush = starYellow,
            BorderThickness = new Thickness(4, 0, 0, 0),
            CornerRadius = new CornerRadius(4),
            Child = contentStack
        };
        card.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
            {
                var targetUid = string.Equals(msg.SenderUID, vm.LoggedInUidFull, StringComparison.OrdinalIgnoreCase)
                    ? msg.RecipientUID
                    : msg.SenderUID;
                if (!string.IsNullOrWhiteSpace(targetUid))
                {
                    var contact = vm.Contacts.FirstOrDefault(c =>
                        string.Equals(c.UID, targetUid, StringComparison.OrdinalIgnoreCase));
                    if (contact != null) vm.SelectedContact = contact;
                }
                var popup = this.FindControl<Popup>("NotificationDropPopup");
                if (popup != null) popup.IsOpen = false;
            }
        };
        return card;
    }
    private void RenderAlertsPanel()
    {
        try
        {
            var popup = this.FindControl<Popup>("NotificationDropPopup");
            if (popup?.IsOpen != true) return;
            var securitySnapshot = AppServices.Notifications.SecurityEvents?
                .ToList() ?? new List<NotificationService.SecurityEventItem>();
            var noticesSnapshot = AppServices.Notifications.Notices?
                .Where(n => !n.IsMessage && !(n.Title?.Contains("Invite", StringComparison.OrdinalIgnoreCase) == true))
                .ToList() ?? new List<NotificationService.NotificationItem>();
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var alertsStack = this.FindControl<StackPanel>("AlertsStack");
                    if (alertsStack == null) return;
                    alertsStack.Children.Clear();
                    var securityEvents = securitySnapshot.OrderByDescending(n => n.Utc).ToList();
                    var alerts = noticesSnapshot.OrderByDescending(n => n.Utc).ToList();
                    foreach (var sec in securityEvents)
                    {
                        alertsStack.Children.Add(BuildSecurityEventEntry(sec));
                    }
                    foreach (var alert in alerts)
                    {
                        alertsStack.Children.Add(BuildAlertEntry(alert));
                    }
                    if (alerts.Count == 0 && securityEvents.Count == 0)
                    {
                        var vm = DataContext as MainWindowViewModel;
                        var emptyText = vm?.LocalizedNoAlerts ?? "No alerts.";
                        alertsStack.Children.Add(new TextBlock { Text = emptyText, Opacity = 0.7 });
                    }
                }
                catch { }
            }, DispatcherPriority.Background);
        }
        catch { }
    }

    private Control BuildAlertEntry(NotificationService.NotificationItem alert)
    {
        var surfaceBrush = (IBrush?)Application.Current?.FindResource("App.Surface") ?? Brushes.Transparent;
        var foregroundBrush = (IBrush?)Application.Current?.FindResource("App.ForegroundPrimary") ?? Brushes.White;
        
        // Determine border color based on alert type/title (matching toast notification styling)
        IBrush borderBrush;
        IBrush accentColor;
        Models.NotificationType? alertType = alert.Type;
        
        var title = alert.Title ?? string.Empty;
        if (alertType == Models.NotificationType.Error || title.Contains("Error", StringComparison.OrdinalIgnoreCase))
        {
            alertType = Models.NotificationType.Error;
            borderBrush = new SolidColorBrush(Color.FromArgb(255, 211, 47, 47)); // Red
            accentColor = borderBrush;
        }
        else if (alertType == Models.NotificationType.Warning || title.Contains("Warning", StringComparison.OrdinalIgnoreCase))
        {
            alertType = Models.NotificationType.Warning;
            borderBrush = new SolidColorBrush(Color.FromArgb(255, 255, 152, 0)); // Orange
            accentColor = borderBrush;
        }
        else if (alertType == Models.NotificationType.Information || title.Contains("Information", StringComparison.OrdinalIgnoreCase))
        {
            alertType = Models.NotificationType.Information;
            borderBrush = new SolidColorBrush(Color.FromArgb(255, 76, 175, 80)); // Green
            accentColor = borderBrush;
        }
        else if (alertType == Models.NotificationType.Update || title.Contains("Update", StringComparison.OrdinalIgnoreCase))
        {
            alertType = Models.NotificationType.Update;
            borderBrush = new SolidColorBrush(Color.FromArgb(255, 33, 150, 243)); // Blue
            accentColor = borderBrush;
        }
        else if (alertType == Models.NotificationType.Success)
        {
            borderBrush = new SolidColorBrush(Color.FromArgb(255, 76, 175, 80)); // Green
            accentColor = borderBrush;
        }
        else
        {
            borderBrush = (IBrush?)Application.Current?.FindResource("App.Border") ?? Brushes.Gray;
            accentColor = foregroundBrush;
        }

        var contentBorder = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinWidth = 300,
            Padding = new Thickness(10),
            Background = surfaceBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 0, 0, 6)
        };

        var mainGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto")
        };

        var iconBlock = new TextBlock
        {
            Text = GetFluentNotificationGlyph(alertType, isMessage: false),
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 15,
            Foreground = accentColor,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 8, 0)
        };
        Grid.SetRow(iconBlock, 0);
        Grid.SetColumn(iconBlock, 0);

        // Title
        var alertFallback = Services.AppServices.Localization.GetString("MainWindow.AlertFallback", "Alert");
        var displayTitle = !string.IsNullOrWhiteSpace(alert.Title) ? alert.Title : alertFallback;
        var titleBlock = new TextBlock
        {
            Text = displayTitle,
            FontWeight = FontWeight.SemiBold,
            Foreground = accentColor,
            Margin = new Thickness(0, 0, 8, 0)
        };
        Grid.SetRow(titleBlock, 0);
        Grid.SetColumn(titleBlock, 1);

        // Close button
        var closeButton = new Button
        {
            Content = "✕",
            Width = 24,
            Height = 24,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Foreground = foregroundBrush,
            FontSize = 14
        };
        closeButton.Click += (_, __) =>
        {
            try
            {
                AppServices.Notifications.RemoveNotice(alert.Id);
                RenderAlertsPanel();
                if (DataContext is MainWindowViewModel vm) vm.RefreshHasPendingInvites();
            }
            catch { }
        };
        Grid.SetRow(closeButton, 0);
        Grid.SetColumn(closeButton, 2);

        var showUpdateDecision = AppServices.AutoUpdate.IsUpdatePromptOrigin(alert.OriginUid);

        // Body
        var bodyText = alert.FullBody ?? alert.Body;
        if (!string.IsNullOrWhiteSpace(bodyText))
        {
            var bodyBlock = new TextBlock
            {
                Text = bodyText,
                TextWrapping = TextWrapping.Wrap,
                Foreground = foregroundBrush,
                Margin = new Thickness(0, 6, 0, 0)
            };
            Grid.SetRow(bodyBlock, 1);
            Grid.SetColumn(bodyBlock, 0);
            Grid.SetColumnSpan(bodyBlock, 3);
            mainGrid.Children.Add(bodyBlock);
        }

        var showRetryUpdate = !showUpdateDecision && ShouldShowRetryUpdateAction(alert);
        if (showUpdateDecision)
        {
            var actionRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Margin = new Thickness(0, 8, 0, 0)
            };

            var yesButton = new Button
            {
                Content = "Yes",
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 4)
            };

            var noButton = new Button
            {
                Content = "No",
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 4)
            };

            yesButton.Click += async (_, __) =>
            {
                try
                {
                    yesButton.IsEnabled = false;
                    noButton.IsEnabled = false;
                    yesButton.Content = "Updating...";

                    var started = await AppServices.AutoUpdate.InstallPendingUpdateFromPromptAsync(alert.OriginUid, CancellationToken.None);
                    if (!started)
                    {
                        yesButton.Content = "Yes";
                        yesButton.IsEnabled = true;
                        noButton.IsEnabled = true;
                        try { AppServices.Notifications.PostNotice(Models.NotificationType.Warning, "Update request could not start. Please run Check for Updates again.", isPersistent: false); } catch { }
                    }
                }
                catch
                {
                    try
                    {
                        yesButton.Content = "Yes";
                        yesButton.IsEnabled = true;
                        noButton.IsEnabled = true;
                    }
                    catch { }
                }
            };

            noButton.Click += (_, __) =>
            {
                try
                {
                    if (AppServices.AutoUpdate.PostponePendingUpdateFromPrompt(alert.OriginUid, out var postponeUntilLocal))
                    {
                        AppServices.Notifications.RemoveNotice(alert.Id);
                        AppServices.Notifications.PostNotice(
                            Models.NotificationType.Update,
                            $"Update postponed until {postponeUntilLocal:g}.",
                            originUid: null,
                            fullBody: "Update postponed. You can select Retry Update any time to check again and install now.",
                            isPersistent: true);
                        RenderAlertsPanel();
                        if (DataContext is MainWindowViewModel vm) vm.RefreshHasPendingInvites();
                    }
                }
                catch { }
            };

            actionRow.Children.Add(yesButton);
            actionRow.Children.Add(noButton);

            Grid.SetRow(actionRow, 2);
            Grid.SetColumn(actionRow, 0);
            Grid.SetColumnSpan(actionRow, 3);
            mainGrid.Children.Add(actionRow);
        }
        else if (showRetryUpdate)
        {
            var retryUpdateButton = new Button
            {
                Content = "Retry Update",
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(10, 4)
            };
            retryUpdateButton.Click += async (_, __) =>
            {
                try
                {
                    retryUpdateButton.IsEnabled = false;
                    retryUpdateButton.Content = "Retrying...";

                    try { AppServices.Notifications.RemoveNotice(alert.Id); } catch { }
                    try
                    {
                        AppServices.Notifications.PostNotice(
                            Models.NotificationType.Update,
                            "Retry started: checking for updates now.",
                            originUid: null,
                            fullBody: "Retry started: checking for updates now. Zer0Talk will download and launch the installer if an eligible update is found.",
                            isPersistent: true);
                    }
                    catch { }

                    try { RenderAlertsPanel(); } catch { }
                    if (DataContext is MainWindowViewModel vm)
                    {
                        try { vm.RefreshHasPendingInvites(); } catch { }
                    }

                    await AppServices.AutoUpdate.CheckForUpdatesAsync(userInitiated: true, CancellationToken.None);
                }
                catch { }
                finally
                {
                    try
                    {
                        retryUpdateButton.IsEnabled = true;
                        retryUpdateButton.Content = "Retry Update";
                    }
                    catch { }
                }
            };

            Grid.SetRow(retryUpdateButton, 2);
            Grid.SetColumn(retryUpdateButton, 0);
            Grid.SetColumnSpan(retryUpdateButton, 3);
            mainGrid.Children.Add(retryUpdateButton);
        }

        // Timestamp
        var timestampBlock = new TextBlock
        {
            Text = alert.Utc.ToLocalTime().ToString("MMM d, yyyy h:mm tt", System.Globalization.CultureInfo.CurrentCulture),
            FontSize = 11,
            Opacity = 0.6,
            Margin = new Thickness(0, 8, 0, 0)
        };
        Grid.SetRow(timestampBlock, (showRetryUpdate || showUpdateDecision) ? 3 : 2);
        Grid.SetColumn(timestampBlock, 0);
        Grid.SetColumnSpan(timestampBlock, 3);

        mainGrid.Children.Add(iconBlock);
        mainGrid.Children.Add(titleBlock);
        mainGrid.Children.Add(closeButton);
        mainGrid.Children.Add(timestampBlock);

        contentBorder.Child = mainGrid;
        return contentBorder;
    }

    private static bool ShouldShowRetryUpdateAction(NotificationService.NotificationItem alert)
    {
        try
        {
            var title = alert.Title ?? string.Empty;
            var body = alert.FullBody ?? alert.Body ?? string.Empty;

            var aboutUpdate = title.Contains("update", StringComparison.OrdinalIgnoreCase)
                || body.Contains("update", StringComparison.OrdinalIgnoreCase)
                || alert.Type == Models.NotificationType.Update;
            if (!aboutUpdate)
            {
                return false;
            }

            return body.Contains("failed", StringComparison.OrdinalIgnoreCase)
                || body.Contains("could not", StringComparison.OrdinalIgnoreCase)
                || body.Contains("verification failed", StringComparison.OrdinalIgnoreCase)
                || body.Contains("postponed", StringComparison.OrdinalIgnoreCase)
                || body.Contains("deferred", StringComparison.OrdinalIgnoreCase)
                || body.Contains("retry update", StringComparison.OrdinalIgnoreCase)
                || title.Contains("error", StringComparison.OrdinalIgnoreCase)
                || alert.Type == Models.NotificationType.Error;
        }
        catch
        {
            return false;
        }
    }

    private Control BuildSecurityEventEntry(NotificationService.SecurityEventItem securityEvent)
    {
        var surfaceBrush = (IBrush?)Application.Current?.FindResource("App.Surface") ?? Brushes.Transparent;
        var foregroundBrush = (IBrush?)Application.Current?.FindResource("App.ForegroundPrimary") ?? Brushes.White;
        var (eventHeader, eventIcon, borderBrush) = GetSecurityEventVisuals(securityEvent);

        var contentBorder = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinWidth = 300,
            Padding = new Thickness(10),
            Background = surfaceBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 0, 0, 6)
        };

        var root = new StackPanel { Spacing = 6 };

        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
        var openChatLabel = Services.AppServices.Localization.GetString("MainWindow.OpenChat", "Open Chat");
        var uidPrefix = Services.AppServices.Localization.GetString("MainWindow.UidPrefix", "UID:");
        topRow.Children.Add(new TextBlock
        {
            Text = eventIcon,
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 15,
            Foreground = borderBrush,
            VerticalAlignment = VerticalAlignment.Top
        });

        var securityTitle = new TextBlock
        {
            Text = eventHeader,
            FontWeight = FontWeight.SemiBold,
            Foreground = borderBrush
        };
        Grid.SetColumn(securityTitle, 1);
        topRow.Children.Add(securityTitle);

        var closeButton = new Button
        {
            Content = "✕",
            Width = 24,
            Height = 24,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Foreground = foregroundBrush,
            FontSize = 14
        };
        closeButton.Click += (_, __) =>
        {
            try
            {
                AppServices.Notifications.RemoveSecurityEvent(securityEvent.Id);
                RenderAlertsPanel();
                if (DataContext is MainWindowViewModel vm) vm.RefreshHasPendingInvites();
            }
            catch { }
        };
        Grid.SetColumn(closeButton, 2);
        topRow.Children.Add(closeButton);
        root.Children.Add(topRow);

        var peerUid = TrimUidPrefix(securityEvent.PeerUid ?? string.Empty);
        var accountLabel = string.IsNullOrWhiteSpace(securityEvent.AccountName) ? peerUid : securityEvent.AccountName;

        root.Children.Add(new TextBlock
        {
            Text = accountLabel,
            FontWeight = FontWeight.Bold,
            Foreground = foregroundBrush
        });

        if (!string.IsNullOrWhiteSpace(peerUid))
        {
            root.Children.Add(new TextBlock
            {
                Text = $"{uidPrefix} {peerUid}",
                FontSize = 11,
                Opacity = 0.7,
                Foreground = foregroundBrush
            });
        }

        root.Children.Add(new TextBlock
        {
            Text = securityEvent.Summary,
            FontWeight = FontWeight.SemiBold,
            Foreground = foregroundBrush
        });

        if (!string.IsNullOrWhiteSpace(securityEvent.Details))
        {
            root.Children.Add(new TextBlock
            {
                Text = securityEvent.Details,
                TextWrapping = TextWrapping.Wrap,
                Foreground = foregroundBrush,
                Opacity = 0.9
            });
        }

        root.Children.Add(new TextBlock
        {
            Text = securityEvent.Utc.ToLocalTime().ToString("MMM d, yyyy h:mm tt", System.Globalization.CultureInfo.CurrentCulture),
            FontSize = 11,
            Opacity = 0.6,
            Foreground = foregroundBrush
        });

        if (!string.IsNullOrWhiteSpace(peerUid))
        {
            var openChatButton = new Button
            {
                Content = openChatLabel,
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 4),
                Margin = new Thickness(0, 2, 0, 0)
            };
            openChatButton.Click += (_, __) =>
            {
                try
                {
                    var fullUid = peerUid.StartsWith("usr-", StringComparison.OrdinalIgnoreCase) ? peerUid : $"usr-{peerUid}";
                    AppServices.Events.RaiseOpenConversationRequested(fullUid);
                }
                catch { }
            };
            root.Children.Add(openChatButton);
        }

        contentBorder.Child = root;
        return contentBorder;
    }

    private static (string Header, string Icon, IBrush BorderBrush) GetSecurityEventVisuals(NotificationService.SecurityEventItem securityEvent)
    {
        var summary = securityEvent.Summary ?? string.Empty;
        var details = securityEvent.Details ?? string.Empty;
        var combined = $"{summary} {details}";

        static bool ContainsAny(string value, params string[] tokens)
        {
            foreach (var token in tokens)
            {
                if (value.Contains(token, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        var isVerification = ContainsAny(combined, "verification", "verified", "trust ceremony");
        var isRequest = isVerification && ContainsAny(combined, "request", "requested", "asks", "ask");
        var isCancelNoticeSent = isVerification && ContainsAny(combined, "cancellation notice sent", "notice was sent");
        var isCancellation = isVerification && ContainsAny(combined, "cancelled", "canceled", "cancelled verification", "canceled verification");
        var isFailure = securityEvent.Type == Models.NotificationType.Error
            || (isVerification && ContainsAny(combined, "failed", "failure", "rejected", "declined", "cancelled", "canceled", "mismatch"));
        var isSuccess = securityEvent.Type == Models.NotificationType.Success
            || (isVerification && ContainsAny(combined, "success", "verified", "completed", "completion"));

        if (isRequest)
        {
            return (
                Services.AppServices.Localization.GetString("MainWindow.SecurityEventVerificationRequest", "Security Event: Verification Request"),
                "\uEA18",
                new SolidColorBrush(Color.FromArgb(255, 30, 136, 229)));
        }

        if (isSuccess)
        {
            return (
                Services.AppServices.Localization.GetString("MainWindow.SecurityEventVerificationSuccess", "Security Event: Verification Success"),
                "\uE73E",
                new SolidColorBrush(Color.FromArgb(255, 56, 142, 60)));
        }

        if (isCancelNoticeSent)
        {
            return (
                Services.AppServices.Localization.GetString("MainWindow.SecurityEventCancellationNoticeSent", "Security Event: Cancellation Notice Sent"),
                "\uE122",
                new SolidColorBrush(Color.FromArgb(255, 30, 136, 229)));
        }

        if (isCancellation)
        {
            return (
                Services.AppServices.Localization.GetString("MainWindow.SecurityEventVerificationCancelled", "Security Event: Verification Cancelled"),
                "\uE7BA",
                new SolidColorBrush(Color.FromArgb(255, 255, 143, 0)));
        }

        if (isFailure)
        {
            return (
                Services.AppServices.Localization.GetString("MainWindow.SecurityEventVerificationFailure", "Security Event: Verification Failure"),
                "\uE7BA",
                new SolidColorBrush(Color.FromArgb(255, 255, 143, 0)));
        }

        return (
            Services.AppServices.Localization.GetString("MainWindow.SecurityEvent", "Security Event"),
            GetFluentNotificationGlyph(securityEvent.Type, isMessage: false, isSecurityEvent: true),
            securityEvent.Type switch
            {
                Models.NotificationType.Information => new SolidColorBrush(Color.FromArgb(255, 30, 136, 229)),
                Models.NotificationType.Warning => new SolidColorBrush(Color.FromArgb(255, 255, 143, 0)),
                Models.NotificationType.Error => new SolidColorBrush(Color.FromArgb(255, 198, 40, 40)),
                Models.NotificationType.Success => new SolidColorBrush(Color.FromArgb(255, 56, 142, 60)),
                _ => new SolidColorBrush(Color.FromArgb(255, 255, 143, 0))
            });
    }

    private void NotificationMessage_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is not Button button) return;
            if (button.Tag is not NotificationService.NotificationItem notice) return;
            if (!notice.IsMessage) return;

            if (!string.IsNullOrWhiteSpace(notice.OriginUid) && DataContext is MainWindowViewModel vm)
            {
                vm.FocusConversation(notice.OriginUid);
                if (notice.MessageId.HasValue && notice.MessageId.Value != Guid.Empty)
                {
                    QueueChatMessageJump(notice.MessageId.Value);
                }
            }

            e.Handled = true;
        }
        catch { }
    }

    private void QueueChatMessageJump(Guid messageId)
    {
        try
        {
            if (messageId == Guid.Empty) return;
            _pendingChatMessageJumpId = messageId;
            _ = AttemptChatMessageJumpAsync(messageId);
        }
        catch { }
    }

    private async Task AttemptChatMessageJumpAsync(Guid messageId)
    {
        try
        {
            for (var attempt = 0; attempt < 20; attempt++)
            {
                if (_pendingChatMessageJumpId != messageId) return;
                if (TryBringChatMessageIntoView(messageId))
                {
                    _pendingChatMessageJumpId = null;
                    return;
                }
                await Task.Delay(50).ConfigureAwait(false);
            }
        }
        catch { }
        finally
        {
            if (_pendingChatMessageJumpId == messageId)
            {
                _pendingChatMessageJumpId = null;
            }
        }
    }

    private bool TryBringChatMessageIntoView(Guid messageId)
    {
        try
        {
            if (messageId == Guid.Empty) return false;
            var scrollViewer = this.FindControl<ScrollViewer>("ChatScroll");
            if (scrollViewer == null) return false;
            scrollViewer.UpdateLayout();

            var target = scrollViewer.GetVisualDescendants()
                .OfType<Control>()
                .FirstOrDefault(control => control.Tag is Guid taggedId && taggedId == messageId);

            if (target == null) return false;

            target.BringIntoView();
            return true;
        }
        catch { return false; }
    }

    // Public API: Reset main UI to defaults (panel visibility + layout) and persist immediately.
    public void ResetMainLayoutToDefaults()
    {
        try
        {
            // Defaults: both panels visible; center is star
            SetLeftVisibility(true);
            SetRightVisibility(true);
            // Remove any legacy width persistence
            AppServices.Settings.Settings.MainLeftWidth = null;
            AppServices.Settings.Settings.MainRightWidth = null;
            AppServices.Settings.Settings.LastNotificationCenterView = 0;
            _rightPanelViewRestored = false;
            try { ShowInvitesHost(); } catch { }
            _ = System.Threading.Tasks.Task.Run(() => AppServices.Settings.Save(AppServices.Passphrase));
        }
        catch { }
    }

    private sealed class ScrollAnimator : IDisposable
    {
        private readonly ScrollViewer _scrollViewer;
        private DispatcherTimer? _timer;
        private Stopwatch? _stopwatch;
        private double _startY;
        private double _targetY;
        private TimeSpan _duration;

        public ScrollAnimator(ScrollViewer scrollViewer)
        {
            _scrollViewer = scrollViewer;
        }

        public bool IsFor(ScrollViewer viewer) => ReferenceEquals(_scrollViewer, viewer);

        public bool MoveTo(double targetY)
        {
            try
            {
                targetY = Math.Max(0, targetY);
                var current = _scrollViewer.Offset;
                var startY = current.Y;
                var delta = targetY - startY;
                if (Math.Abs(delta) < 0.5)
                {
                    SetOffset(targetY);
                    Cancel();
                    return false;
                }

                _startY = startY;
                _targetY = targetY;
                var durationMs = Math.Clamp(110.0 + (Math.Abs(delta) / 3.5), 160.0, 420.0);
                _duration = TimeSpan.FromMilliseconds(durationMs);
                if (_duration <= TimeSpan.Zero)
                    _duration = TimeSpan.FromMilliseconds(120);

                EnsureTimer();
                _stopwatch ??= new Stopwatch();
                _stopwatch.Restart();
                return true;
            }
            catch
            {
                try { SetOffset(targetY); }
                catch { }
                Cancel();
                return false;
            }
        }

        public void Cancel()
        {
            StopTimer();
            _stopwatch?.Stop();
        }

        public void Dispose()
        {
            if (_timer != null)
            {
                _timer.Tick -= OnTick;
                _timer.Stop();
                _timer = null;
            }
            _stopwatch?.Stop();
        }

        private void EnsureTimer()
        {
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Render)
                {
                    Interval = TimeSpan.FromMilliseconds(16)
                };
                _timer.Tick += OnTick;
            }

            if (!_timer.IsEnabled)
            {
                _timer.Start();
            }
        }

        private void StopTimer()
        {
            if (_timer != null && _timer.IsEnabled)
            {
                _timer.Stop();
            }
        }

        private void OnTick(object? sender, EventArgs e)
        {
            if (_stopwatch == null)
            {
                Cancel();
                return;
            }

            var elapsed = _stopwatch.Elapsed;
            if (_duration <= TimeSpan.Zero)
            {
                SetOffset(_targetY);
                Cancel();
                return;
            }

            var progress = elapsed.TotalMilliseconds / _duration.TotalMilliseconds;
            if (progress >= 1)
            {
                SetOffset(_targetY);
                Cancel();
                return;
            }

            var eased = EaseOutCubic(Math.Clamp(progress, 0, 1));
            var y = _startY + ((_targetY - _startY) * eased);
            SetOffset(y);
        }

        private static double EaseOutCubic(double t)
        {
            var inv = 1 - t;
            return 1 - (inv * inv * inv);
        }

        private void SetOffset(double targetY)
        {
            try
            {
                var current = _scrollViewer.Offset;
                _scrollViewer.Offset = new Vector(current.X, targetY);
            }
            catch { }
        }
    }

    // Composer markdown selection snapshots (used by context menu formatting actions)
    private int? _messageSelectionSnapshotStart;
    private int? _messageSelectionSnapshotEnd;
    private DateTime _messageSelectionSnapshotAt = DateTime.MinValue;
    private const int MessageSelectionSnapshotTtlMs = 3000;

    private static (int Start, int End) GetClampedSelection(TextBox input, int textLength)
    {
        var rawStart = input.SelectionStart;
        var rawEnd = input.SelectionEnd;
        var start = Math.Min(rawStart, rawEnd);
        start = Math.Max(0, Math.Min(start, textLength));
        var end = Math.Max(rawStart, rawEnd);
        end = Math.Max(0, Math.Min(end, textLength));
        return (start, end);
    }

    private void CaptureMessageSelectionSnapshot(TextBox input)
    {
        try
        {
            var text = input.Text ?? string.Empty;
            var (start, end) = GetClampedSelection(input, text.Length);
            if (end <= start)
            {
                return;
            }

            _messageSelectionSnapshotStart = start;
            _messageSelectionSnapshotEnd = end;
            _messageSelectionSnapshotAt = DateTime.UtcNow;
        }
        catch { }
    }

    private bool TryResolveMessageSelectionForFormatting(TextBox input, object? source, out int start, out int end)
    {
        var text = input.Text ?? string.Empty;
        var length = text.Length;
        var current = GetClampedSelection(input, length);
        start = current.Start;
        end = current.End;

        if (end > start)
        {
            CaptureMessageSelectionSnapshot(input);
            return true;
        }

        var isButtonInvoke = source is Button || source is MenuItem;
        var snapshotIsFresh = (DateTime.UtcNow - _messageSelectionSnapshotAt).TotalMilliseconds <= MessageSelectionSnapshotTtlMs;
        if (!isButtonInvoke || !snapshotIsFresh || !_messageSelectionSnapshotStart.HasValue || !_messageSelectionSnapshotEnd.HasValue)
        {
            start = end = Math.Max(0, Math.Min(input.CaretIndex, length));
            return false;
        }

        start = Math.Max(0, Math.Min(_messageSelectionSnapshotStart.Value, length));
        end = Math.Max(0, Math.Min(_messageSelectionSnapshotEnd.Value, length));
        if (end <= start)
        {
            start = end = Math.Max(0, Math.Min(input.CaretIndex, length));
            return false;
        }

        return true;
    }

    public void Dispose()
    {
        try
        {
            foreach (var kvp in _compactConversationWindows.ToArray())
            {
                try { kvp.Value.Close(); } catch { }
            }
            _compactConversationWindows.Clear();
        }
        catch { }
        try { _debugToolbarWindow?.Close(); } catch { }
        _debugToolbarWindow = null;
        try { _layoutAutosave?.Dispose(); } catch { }
        _layoutAutosave = null;
        try
        {
            _chatScrollAnimator?.Dispose();
            _chatScrollAnimator = null;
        }
        catch { }
        try
        {
            if (_messagesChangedHandler != null && DataContext is MainWindowViewModel vm)
            {
                vm.Messages.CollectionChanged -= _messagesChangedHandler;
            }
        }
        catch { }
        try { AppServices.ContactRequests.RequestReceived -= OnInviteRequestReceived; } catch { }
        try { AppServices.ContactRequests.PendingChanged -= OnInvitePendingChangedForToast; } catch { }
    _inviteToastEventsHooked = false;
        try
        {
            _inviteToastWindow?.Close();
        }
        catch { }
        finally
        {
            _inviteToastWindow = null;
            _inviteToastBorder = null;
            _inviteToastTitle = null;
            _inviteToastBody = null;
            _inviteToastViewBtn = null;
            _inviteToastDismissBtn = null;
        }
        try { DetachRightPanelEventHandlers(); } catch { }
        try
        {
            if (_themeAppliedHandler != null)
            {
                ThemeEngine.ThemeApplied -= _themeAppliedHandler;
                _themeAppliedHandler = null;
            }
        }
        catch { }
        try { StopNotificationBellFlash(); } catch { }
        try
        {
            if (_updateTagNoticesChangedHandler != null)
            {
                AppServices.Notifications.NoticesChanged -= _updateTagNoticesChangedHandler;
                _updateTagNoticesChangedHandler = null;
            }
        }
        catch { }
        try
        {
            if (_updateTagLanguageChangedHandler != null)
            {
                AppServices.Localization.LanguageChanged -= _updateTagLanguageChangedHandler;
                _updateTagLanguageChangedHandler = null;
            }
        }
        catch { }
        ClearMessageHandlers();
        GC.SuppressFinalize(this);
    }

    // Notification bell flash implementation
    private void InitializeNotificationBellFlash()
    {
        try
        {
            if (DataContext is MainWindowViewModel vm)
            {
                _lastNotificationCount = vm.NotificationCount;
                vm.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(MainWindowViewModel.NotificationCount))
                    {
                        try { OnNotificationCountChanged(vm.NotificationCount); } catch { }
                    }
                    else if (e.PropertyName == nameof(MainWindowViewModel.IsDebugUi))
                    {
                        try { Dispatcher.UIThread.Post(UpdateDebugToolbarWindow, DispatcherPriority.Background); } catch { }
                    }
                    else if (e.PropertyName == nameof(MainWindowViewModel.ActiveSearchMessageId))
                    {
                        try
                        {
                            var targetId = vm.ActiveSearchMessageId;
                            if (targetId.HasValue && targetId != _lastAutoScrolledSearchMessageId)
                            {
                                _lastAutoScrolledSearchMessageId = targetId;
                                ScrollActiveSearchMessageIntoView(targetId.Value);
                            }
                            if (!targetId.HasValue)
                            {
                                _lastAutoScrolledSearchMessageId = null;
                            }
                        }
                        catch { }
                    }
                };
            }
        }
        catch { }
    }

    private void ScrollActiveSearchMessageIntoView(Guid messageId)
    {
        try
        {
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var target = this.GetVisualDescendants()
                        .OfType<Control>()
                        .FirstOrDefault(c => c.Classes.Contains("message-row") && c.DataContext is Message m && m.Id == messageId)
                        ?? this.GetVisualDescendants()
                            .OfType<Control>()
                            .FirstOrDefault(c => c.DataContext is Message m && m.Id == messageId);

                    if (target == null) return;
                    target.BringIntoView();
                }
                catch { }
            }, DispatcherPriority.Background);
        }
        catch { }
    }

    private void ReactionPickerPopup_Opened(object? sender, EventArgs e)
    {
        try
        {
            if (sender is Popup popup)
            {
                ConfigureReactionPickerPopupPlacement(popup);
            }

            if (DataContext is MainWindowViewModel vm)
            {
                vm.ReactionEmojiSearchQuery = string.Empty;
            }

            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var searchBox = this.GetVisualDescendants()
                        .OfType<TextBox>()
                        .FirstOrDefault(tb => string.Equals(tb.Name, "ReactionPickerSearchBox", StringComparison.Ordinal));

                    if (searchBox != null)
                    {
                        searchBox.Focus();
                        searchBox.SelectAll();
                    }
                }
                catch { }
            }, DispatcherPriority.Background);
        }
        catch { }
    }

    private void ReactionPickerButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            _lastReactionPickerAnchor = sender as Control;

            if (DataContext is MainWindowViewModel vm)
            {
                vm.ReactionPickerTargetMessageId = (_lastReactionPickerAnchor?.DataContext as Message)?.Id ?? Guid.Empty;
            }

            var popup = this.FindControl<Popup>("ReactionPickerPopup");
            if (popup != null)
            {
                ConfigureReactionPickerPopupPlacement(popup);
                popup.IsOpen = true;
            }
        }
        catch { }
    }

    private void ConfigureReactionPickerPopupPlacement(Popup popup)
    {
        try
        {
            // Keep popup placement deterministic and fully controlled by explicit coordinates.
            popup.PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.None;

            var placementHost = this.FindControl<Control>("ChatScroll")
                ?? this.FindControl<Control>("ChatArea")
                ?? this;
            var hostVisual = placementHost as Visual;
            var rootVisual = this as Visual;

            popup.PlacementTarget = placementHost;

            var anchorControl = _lastReactionPickerAnchor;
            var hostWidth = Math.Max(1d, placementHost.Bounds.Width);
            var hostHeight = Math.Max(1d, placementHost.Bounds.Height);

            const double preferredPickerWidth = 420d;
            const double minPickerWidth = 300d;
            const double safeEdgePadding = 12d;
            const double verticalGap = 10d;

            // Horizontal size: restore fixed-lane behavior (420 when possible), with narrow-window safety clamp.
            var maxWidthByViewport = Math.Max(minPickerWidth, hostWidth - (safeEdgePadding * 2d));
            var pickerWidth = Math.Min(preferredPickerWidth, maxWidthByViewport);

            var popupScroll = this.FindControl<ScrollViewer>("ReactionPickerPopupScroll");
            if (popupScroll != null)
            {
                popupScroll.Width = pickerWidth;
                popupScroll.MinWidth = pickerWidth;
                popupScroll.MaxWidth = pickerWidth;
            }

            // Vertical size: keep a stable usable dropdown height.
            var preferredPickerHeight = Math.Clamp(hostHeight * 0.62d, 320d, 460d);

            // Convert anchor from root-space into chat-canvas space to avoid cross-tree translation failures.
            Point anchorInHost;
            if (anchorControl is Visual anchorVisual && hostVisual != null && rootVisual != null)
            {
                var anchorInRoot = anchorVisual.TranslatePoint(new Point(anchorVisual.Bounds.Width / 2d, anchorVisual.Bounds.Height), rootVisual);
                var hostInRoot = hostVisual.TranslatePoint(new Point(0, 0), rootVisual);
                if (anchorInRoot.HasValue && hostInRoot.HasValue)
                {
                    anchorInHost = new Point(anchorInRoot.Value.X - hostInRoot.Value.X, anchorInRoot.Value.Y - hostInRoot.Value.Y);
                }
                else
                {
                    anchorInHost = new Point(hostWidth / 2d, Math.Min(hostHeight - safeEdgePadding, 72d));
                }
            }
            else
            {
                anchorInHost = new Point(hostWidth / 2d, Math.Min(hostHeight - safeEdgePadding, 72d));
            }

            var desiredLeft = anchorInHost.X - (pickerWidth / 2d);
            var maxLeft = Math.Max(safeEdgePadding, hostWidth - pickerWidth - safeEdgePadding);
            desiredLeft = Math.Clamp(desiredLeft, safeEdgePadding, maxLeft);

            // Always open downward from the reaction button; never flip above it.
            var anchorY = Math.Clamp(anchorInHost.Y, safeEdgePadding, Math.Max(safeEdgePadding, hostHeight - safeEdgePadding));
            var desiredTop = Math.Clamp(anchorY + verticalGap, safeEdgePadding, Math.Max(safeEdgePadding, hostHeight - safeEdgePadding));

            if (popupScroll != null)
            {
                popupScroll.Height = double.NaN;
                popupScroll.MinHeight = Math.Min(280d, preferredPickerHeight);
                popupScroll.MaxHeight = preferredPickerHeight;
            }

            popup.Placement = PlacementMode.AnchorAndGravity;
            popup.PlacementAnchor = PopupAnchor.TopLeft;
            popup.PlacementGravity = PopupGravity.TopLeft;
            popup.PlacementRect = new Rect(desiredLeft, desiredTop, 1, 1);
            popup.HorizontalOffset = 0;
            popup.VerticalOffset = 0;
        }
        catch
        {
            popup.PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.None;
            popup.Placement = PlacementMode.AnchorAndGravity;
            popup.PlacementAnchor = PopupAnchor.TopLeft;
            popup.PlacementGravity = PopupGravity.TopLeft;
            popup.PlacementRect = new Rect(16, 16, 1, 1);
            popup.HorizontalOffset = 0;
            popup.VerticalOffset = 0;
        }
    }

    private void ReactionPickerPopup_Closed(object? sender, EventArgs e)
    {
        try
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.ReactionEmojiSearchQuery = string.Empty;
            }
        }
        catch { }
    }

    private void ReactionPickerItem_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var popup = this.FindControl<Popup>("ReactionPickerPopup");
            if (popup != null)
            {
                popup.IsOpen = false;
            }
        }
        catch { }
    }

    // Composer Emoji Picker event handlers
    private void ComposerEmojiPickerButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var popup = this.FindControl<Popup>("ComposerEmojiPickerPopup");
            if (popup != null)
            {
                popup.IsOpen = true;
            }
        }
        catch { }
    }

    private void ComposerEmojiPickerPopup_Opened(object? sender, EventArgs e)
    {
        try
        {
            // Focus search box when popup opens
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var searchBox = this.FindControl<Control>("ComposerEmojiPickerSearchBox")
                        ?.GetVisualDescendants()
                        .OfType<TextBox>()
                        .FirstOrDefault(tb => string.Equals(tb.Name, "ComposerEmojiPickerSearchBox", StringComparison.Ordinal));
                    searchBox?.Focus();
                }
                catch { }
            });
        }
        catch { }
    }

    private void ComposerEmojiPickerPopup_Closed(object? sender, EventArgs e)
    {
        try
        {
            if (DataContext is MainWindowViewModel vm)
            {
                vm.ComposerEmojiSearchQuery = string.Empty;
            }
        }
        catch { }
    }

    private void ComposerEmojiPickerItem_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (DataContext is MainWindowViewModel vm && sender is Button button && button.CommandParameter is string emoji)
            {
                vm.InsertEmojiIntoMessage(emoji);
                
                // Keep popup open for multiple emoji insertions
                // Close popup - user can click the emoji button again if they want more
                var popup = this.FindControl<Popup>("ComposerEmojiPickerPopup");
                if (popup != null)
                {
                    popup.IsOpen = false;
                }
                
                // Focus back to message input
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        var messageInput = this.FindControl<TextBox>("MessageInput");
                        messageInput?.Focus();
                    }
                    catch { }
                });
            }
        }
        catch { }
    }

    private void OnNotificationCountChanged(int newCount)
    {
        try
        {
            // Only flash if count increased and flashing is enabled in settings
            if (newCount > _lastNotificationCount && newCount > 0)
            {
                var settings = AppServices.Settings?.Settings;
                if (settings?.EnableNotificationBellFlash == true)
                {
                    StartNotificationBellFlash();
                }
            }
            else if (newCount == 0)
            {
                // Stop flashing when notifications are cleared
                StopNotificationBellFlash();
            }
            _lastNotificationCount = newCount;
        }
        catch { }
    }

    private void StartNotificationBellFlash()
    {
        try
        {
            if (_isBellFlashing) return; // Already flashing

            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    var bellIcon = GetVisibleNotificationBellIcon();
                    if (bellIcon == null) return;

                    _isBellFlashing = true;

                    // Flash timer - toggles visibility every 500ms
                    _bellFlashTimer = new Avalonia.Threading.DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(500)
                    };

                    var isVisible = true;
                    _bellFlashTimer.Tick += (_, __) =>
                    {
                        try
                        {
                            isVisible = !isVisible;
                            bellIcon.Opacity = isVisible ? 1.0 : 0.3;
                        }
                        catch { }
                    };

                    _bellFlashTimer.Start();

                    // Stop timer - stops flashing after 10 seconds
                    _bellFlashStopTimer = new Avalonia.Threading.DispatcherTimer
                    {
                        Interval = TimeSpan.FromSeconds(10)
                    };

                    _bellFlashStopTimer.Tick += (_, __) =>
                    {
                        try { StopNotificationBellFlash(); } catch { }
                    };

                    _bellFlashStopTimer.Start();
                }
                catch { }
            });
        }
        catch { }
    }

    private void StopNotificationBellFlash()
    {
        try
        {
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    _isBellFlashing = false;

                    if (_bellFlashTimer != null)
                    {
                        _bellFlashTimer.Stop();
                        _bellFlashTimer = null;
                    }

                    if (_bellFlashStopTimer != null)
                    {
                        _bellFlashStopTimer.Stop();
                        _bellFlashStopTimer = null;
                    }

                    // Restore full opacity
                    var bellIcon = GetVisibleNotificationBellIcon();
                    if (bellIcon != null)
                    {
                        bellIcon.Opacity = 1.0;
                    }
                }
                catch { }
            });
        }
        catch { }
    }
}

