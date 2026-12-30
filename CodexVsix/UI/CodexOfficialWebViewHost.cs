using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using CodexVsix.Services;
using CodexVsix.ViewModels;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CodexVsix.UI;

internal sealed class CodexOfficialWebViewReadyEventArgs : EventArgs
{
    public CodexOfficialWebViewReadyEventArgs(TimeSpan readyDuration, string hostingMode)
    {
        ReadyDuration = readyDuration;
        HostingMode = hostingMode ?? string.Empty;
    }

    public TimeSpan ReadyDuration { get; }

    public string HostingMode { get; }
}

internal sealed class CodexOfficialWebViewFallbackEventArgs : EventArgs
{
    public CodexOfficialWebViewFallbackEventArgs(string failureKind, string reason)
    {
        FailureKind = failureKind ?? string.Empty;
        Reason = reason ?? string.Empty;
    }

    public string FailureKind { get; }

    public string Reason { get; }
}

internal sealed class CodexOfficialWebViewHost : Grid, IDisposable
{
    private const int MaxQueuedMessages = 100;
    private static readonly TimeSpan ReadySignalTimeout = TimeSpan.FromSeconds(20);
    private static readonly object EnvironmentSyncRoot = new();
    private static readonly Dictionary<string, Task<CoreWebView2Environment>> SharedEnvironmentTasks =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly CodexWebViewStateStore ZoomStateStore = CodexWebViewStateStore.Shared;

    private readonly CodexToolWindowViewModel _viewModel;
    private CodexOfficialWebViewControl _webViewControl;
    private readonly Border _statusLayer;
    private readonly TextBlock _statusText;
    private bool _showingDropHint;
    private CodexBrowserDropTargets? _nativeDropTarget;
    private JoinableTask? _zoomWrite;
    private readonly List<JObject> _queuedMessages = new();
    private readonly HashSet<ulong> _externalNavigationIds = new();
    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly string _webviewId = Guid.NewGuid().ToString("N");
    private readonly CodexOfficialWebViewBridge _bridge;
    private readonly CodexOfficialWebViewRecoveryPlan _recoveryPlan;
    private readonly CodexWebViewHostAttachmentTracker _hostAttachmentTracker = new();
    private readonly Stopwatch _initializationStopwatch = new();
    private readonly bool _isSettingsSurface;
    private readonly bool _refreshToolWindowStartupState;
    private string _currentRoute;
    private bool _initialRouteResolved;
    private bool _initialized;
    private bool _ready;
    private bool _readyReported;
    private bool _disposed;
    private bool _themeSubscribed;
    private bool _fallbackRequested;
    private bool _recovering;
    private int _initializationGeneration;
    private int _hostLoadGeneration;
    private CancellationTokenSource? _readyTimeoutCts;

    public CodexOfficialWebViewHost(
        CodexToolWindowViewModel viewModel,
        string initialRoute = "/",
        bool isSettingsSurface = false,
        bool registerAsPrimaryHost = true,
        CodexOfficialWebViewHostingMode? hostingMode = null)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        _viewModel = viewModel;
        _currentRoute = NormalizeRoute(initialRoute);
        _isSettingsSurface = isSettingsSurface;
        _refreshToolWindowStartupState = registerAsPrimaryHost;
        _recoveryPlan = new CodexOfficialWebViewRecoveryPlan(
            hostingMode ?? CodexOfficialWebViewControlFactory.ResolveDefaultHostingMode());
        _webViewControl = CodexOfficialWebViewControlFactory.Create(CurrentAttempt.HostingMode);
        ClipToBounds = true;
        // The composition control displays a captured bitmap. Round its layout
        // in device pixels before WPF renders it within the IDE's docked pane.
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);

        Children.Add(_webViewControl.Element);
        _statusText = new TextBlock
        {
            Text = "Loading Codex…",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(24)
        };
        _statusText.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
        _statusLayer = new Border
        {
            Child = _statusText,
            Background = Brushes.Transparent
        };
        SetZIndex(_statusLayer, 10);
        Children.Add(_statusLayer);
        if (!isSettingsSurface)
        {
            AllowDrop = true;
            PreviewDragEnter += OnFileDragOver;
            PreviewDragOver += OnFileDragOver;
            PreviewDragLeave += OnFileDragLeave;
            PreviewDrop += OnFileDrop;
        }

        _bridge = new CodexOfficialWebViewBridge(
            viewModel,
            PostMessage,
            section => global::CodexVsix.CodexToolWindowManager.ShowSettingsToolWindow(section),
            queryKey => CodexOfficialWebViewHostRegistry.BroadcastQueryInvalidation(this, queryKey),
            isSettingsSurface,
            UpdateCurrentRoute,
            () => _currentRoute);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnSizeChanged;
        LayoutUpdated += OnLayoutUpdated;
        PresentationSource.AddSourceChangedHandler(this, OnPresentationSourceChanged);
        CodexDiagnosticLogger.Shared.EnabledChanged += OnDiagnosticLoggingChanged;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        if (_refreshToolWindowStartupState) _viewModel.WorkspaceRouteChanged += OnWorkspaceRouteChanged;
        CodexOfficialWebViewHostRegistry.Register(this, registerAsPrimaryHost);
        CodexDiagnosticLogger.Shared.Write(
            "webview.host.created",
            new JObject
            {
                ["hostingMode"] = HostingModeName,
                ["profile"] = ProfileName,
                ["attemptNumber"] = _recoveryPlan.AttemptNumber,
                ["attemptCount"] = _recoveryPlan.AttemptCount,
                ["settingsSurface"] = _isSettingsSurface,
                ["initialRoute"] = _currentRoute
            });
    }

    public bool IsReady => _ready;

    private IWebView2 WebView => _webViewControl.WebView;

    private CodexOfficialWebViewRecoveryAttempt CurrentAttempt => _recoveryPlan.Current;

    private string HostingModeName => CodexOfficialWebViewControlFactory.Format(CurrentAttempt.HostingMode);

    private string ProfileName => CodexOfficialWebViewRecoveryPlan.FormatProfile(CurrentAttempt.ProfileKind);

    public event EventHandler<CodexOfficialWebViewReadyEventArgs>? Ready;

    public event EventHandler<CodexOfficialWebViewFallbackEventArgs>? FallbackRequested;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_refreshToolWindowStartupState)
        {
            _viewModel.EnsureToolWindowStartupState();
        }

        ScheduleHostObservation();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _hostLoadGeneration++;
        CodexDiagnosticLogger.Shared.Write(
            "webview.host.unloaded",
            CreateHostDiagnosticDetails());
    }

    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (_disposed || !IsLoaded || !IsVisible ||
            _webViewControl.HostingMode != CodexOfficialWebViewHostingMode.Composition ||
            _webViewControl.Element.RenderTransform is not TranslateTransform translation ||
            PresentationSource.FromVisual(this) is not { RootVisual: Visual root, CompositionTarget: { } target })
            return;

        // Docking can place the pane at a fractional device pixel even when
        // the size of the WebView itself has been rounded.
        var origin = ReferenceEquals(root, this) ? new Point() : TransformToAncestor(root).Transform(new Point());
        var offset = CodexWebViewPixelAlignment.CalculateOffset(origin, target.TransformToDevice);
        if (Math.Abs(translation.X - offset.X) > 0.0001) translation.X = offset.X;
        if (Math.Abs(translation.Y - offset.Y) > 0.0001) translation.Y = offset.Y;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!CodexDiagnosticLogger.Shared.IsEnabled)
        {
            return;
        }

        CodexDiagnosticLogger.Shared.Write(
            "webview.host.size-changed",
            new JObject
            {
                ["width"] = Math.Round(e.NewSize.Width, 1),
                ["height"] = Math.Round(e.NewSize.Height, 1),
                ["loaded"] = IsLoaded,
                ["visible"] = IsVisible
            });
    }

    private void OnPresentationSourceChanged(object sender, SourceChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        CodexDiagnosticLogger.Shared.Write(
            "webview.host.presentation-source-changed",
            new JObject
            {
                ["oldRootHwnd"] = FormatHandle((e.OldSource as HwndSource)?.Handle ?? IntPtr.Zero),
                ["newRootHwnd"] = FormatHandle((e.NewSource as HwndSource)?.Handle ?? IntPtr.Zero),
                ["loaded"] = IsLoaded,
                ["visible"] = IsVisible
            });
        ScheduleHostObservation();
    }

    private void ScheduleHostObservation()
    {
        var loadGeneration = ++_hostLoadGeneration;
        ObserveHostAndInitializeAsync(loadGeneration)
            .FileAndForget("CodexVsix/OfficialWebViewHostAttach");
    }

    private async Task ObserveHostAndInitializeAsync(int loadGeneration)
    {
        await Task.Yield();
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_lifetimeCts.Token);
        if (_disposed || !IsLoaded || loadGeneration != _hostLoadGeneration)
        {
            return;
        }

        var rootWindow = (PresentationSource.FromVisual(this) as HwndSource)?.Handle ?? IntPtr.Zero;
        var observation = _hostAttachmentTracker.Observe(
            rootWindow,
            _webViewControl.NativeHostHandle,
            CurrentAttempt.HostingMode);
        CodexDiagnosticLogger.Shared.Write(
            "webview.host.attached",
            new JObject
            {
                ["action"] = observation.Action.ToString(),
                ["hostingMode"] = HostingModeName,
                ["previousRootHwnd"] = FormatHandle(observation.PreviousRootWindow),
                ["rootHwnd"] = FormatHandle(observation.CurrentRootWindow),
                ["previousNativeHwnd"] = FormatHandle(observation.PreviousNativeHostWindow),
                ["nativeHwnd"] = FormatHandle(observation.CurrentNativeHostWindow)
            });

        if (observation.Action == CodexWebViewHostAttachmentAction.MissingHost)
        {
            await Task.Yield();
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_lifetimeCts.Token);
            if (_disposed || !IsLoaded || loadGeneration != _hostLoadGeneration)
            {
                return;
            }

            rootWindow = (PresentationSource.FromVisual(this) as HwndSource)?.Handle ?? IntPtr.Zero;
            observation = _hostAttachmentTracker.Observe(
                rootWindow,
                _webViewControl.NativeHostHandle,
                CurrentAttempt.HostingMode);
        }

        if (observation.Action == CodexWebViewHostAttachmentAction.RecreateWindowedControl
            && _initialized)
        {
            RecreateWebViewForHostChange(rootWindow);
        }

        await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        if (_initialized || _disposed)
        {
            return;
        }

        _initialized = true;
        var generation = ++_initializationGeneration;
        var webViewControl = _webViewControl;
        var webView = webViewControl.WebView;
        _initializationStopwatch.Restart();
        CodexDiagnosticLogger.Shared.Write(
            "webview.initialize.started",
            CreateHostDiagnosticDetails());
        try
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_lifetimeCts.Token);
            var userDataDirectory = ResolveUserDataDirectory(CurrentAttempt.ProfileKind);
            Directory.CreateDirectory(userDataDirectory);
            var environment = await GetSharedEnvironmentAsync(userDataDirectory);
            await webView.EnsureCoreWebView2Async(environment);
            double? savedZoom = null;
            if (!_isSettingsSurface)
            {
                try { savedZoom = await ZoomStateStore.GetChatZoomFactorAsync(); }
                catch (Exception ex) { ActivityLog.TryLogError("CodexVsix", "[chat zoom load] " + ex); }
            }
            if (_refreshToolWindowStartupState && !_initialRouteResolved && _currentRoute == "/")
            {
                var startup = _viewModel.StartupConversation;
                var timeout = Task.Delay(TimeSpan.FromSeconds(3), _lifetimeCts.Token);
                if (await Task.WhenAny(startup, timeout) == startup && !_initialRouteResolved && !_disposed)
                {
                    var id = await startup;
                    if (id != null) _currentRoute = "/local/" + Uri.EscapeDataString(id);
                }
                _initialRouteResolved = true;
            }
            if (_disposed
                || generation != _initializationGeneration
                || !ReferenceEquals(webViewControl, _webViewControl))
            {
                return;
            }

            if (savedZoom.HasValue)
                webView.ZoomFactor = savedZoom.Value;
            ConfigureCoreWebView(webView);

            var resourceRoot = ResolveResourceRoot();
            var shellDirectory = Path.Combine(userDataDirectory, "shell");
            Directory.CreateDirectory(shellDirectory);
            var shellFileName = "shell-" + _webviewId + ".html";
            var shellPath = Path.Combine(shellDirectory, shellFileName);
            WriteShell(shellPath, resourceRoot);
            Task.Run(() => ShellFiles.Delete(shellDirectory, "shell-*.html", ShellFiles.Abandoned))
                .FileAndForget("CodexVsix/ShellCleanup");

            webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                CodexOfficialWebViewShell.AssetHostName,
                resourceRoot,
                CoreWebView2HostResourceAccessKind.Allow);
            webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                CodexOfficialWebViewShell.ShellHostName,
                shellDirectory,
                CoreWebView2HostResourceAccessKind.Allow);
            SubscribeToThemeChanges();
            webView.Source = new Uri(
                "https://" + CodexOfficialWebViewShell.ShellHostName + "/" + shellFileName + "?webviewId=" + Uri.EscapeDataString(_webviewId));
            var currentRootWindow = (PresentationSource.FromVisual(this) as HwndSource)?.Handle ?? IntPtr.Zero;
            _hostAttachmentTracker.RefreshCurrentHost(
                currentRootWindow,
                _webViewControl.NativeHostHandle);
            CodexDiagnosticLogger.Shared.Write(
                "webview.initialize.navigation-started",
                new JObject
                {
                    ["hostingMode"] = HostingModeName,
                    ["profile"] = ProfileName,
                    ["attemptNumber"] = _recoveryPlan.AttemptNumber,
                    ["attemptCount"] = _recoveryPlan.AttemptCount,
                    ["durationMilliseconds"] = _initializationStopwatch.ElapsedMilliseconds,
                    ["runtimeVersion"] = environment.BrowserVersionString
                });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (!_disposed
                && generation == _initializationGeneration
                && ReferenceEquals(webViewControl, _webViewControl))
            {
                ShowFailure("initialization", ex);
            }
        }
    }

    private void ConfigureCoreWebView(IWebView2 webView)
    {
        // Register with OLE on the browser host HWND. A WPF routed event on
        // the surrounding grid is insufficient for the windowed browser.
        if (!_isSettingsSurface && webView is WebView2 windowed)
        {
            windowed.AllowExternalDrop = false;
            _nativeDropTarget = new CodexBrowserDropTargets(
                windowed.Handle, CanAcceptNativeDrop, HandleNativeDrop, SetDropHint);
        }

        var core = webView.CoreWebView2;
#if DEBUG
        core.Settings.AreDevToolsEnabled = true;
#else
        core.Settings.AreDevToolsEnabled = false;
#endif
        core.Settings.AreDefaultContextMenusEnabled = true;
        if (!_isSettingsSurface)
            core.ContextMenuRequested += (_, args) =>
                ChatSpelling.AddSuggestionsAsync(core, args, _viewModel.Localization.LanguageTag)
                    .FileAndForget("CodexVsix/Spelling");
        core.Settings.AreBrowserAcceleratorKeysEnabled = true;
        core.Settings.IsStatusBarEnabled = false;
        core.WebMessageReceived += OnWebMessageReceived;
        core.NavigationCompleted += OnNavigationCompleted;
        core.NavigationStarting += OnNavigationStarting;
        core.NewWindowRequested += OnNewWindowRequested;
        core.ProcessFailed += OnProcessFailed;
        if (!_isSettingsSurface)
            webView.ZoomFactorChanged += OnChatZoomFactorChanged;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSSDK007:Await/join tasks created from ThreadHelper.JoinableTaskFactory.RunAsync",
        Justification = "The pending write is retained, observed via FileAndForget, and joined when the host is disposed.")]
    private void OnChatZoomFactorChanged(object? sender, object e)
    {
        if (!_ready || _disposed || _recovering) return;
        var zoom = WebView.ZoomFactor;
        _zoomWrite = ThreadHelper.JoinableTaskFactory.RunAsync(() => ZoomStateStore.SetChatZoomFactorAsync(zoom));
        _zoomWrite.FileAndForget("CodexVsix/SaveChatZoom");
    }

    private static async Task<CoreWebView2Environment> GetSharedEnvironmentAsync(
        string userDataDirectory)
    {
        Task<CoreWebView2Environment> environmentTask;
        lock (EnvironmentSyncRoot)
        {
            if (!SharedEnvironmentTasks.TryGetValue(userDataDirectory, out var cachedEnvironmentTask))
            {
                environmentTask = CoreWebView2Environment.CreateAsync(
                    browserExecutableFolder: null,
                    userDataFolder: userDataDirectory);
                SharedEnvironmentTasks[userDataDirectory] = environmentTask;
            }
            else
            {
                environmentTask = cachedEnvironmentTask;
            }
        }

        try
        {
            return await environmentTask;
        }
        catch
        {
            lock (EnvironmentSyncRoot)
            {
                if (SharedEnvironmentTasks.TryGetValue(userDataDirectory, out var cachedTask)
                    && ReferenceEquals(cachedTask, environmentTask))
                {
                    SharedEnvironmentTasks.Remove(userDataDirectory);
                }
            }

            throw;
        }
    }

    private void StartReadySignalTimeout(
        int generation,
        CodexOfficialWebViewControl webViewControl)
    {
        CancelReadySignalTimeout();
        var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
        _readyTimeoutCts = timeoutCts;
        WaitForReadySignalAsync(generation, webViewControl, timeoutCts.Token)
            .FileAndForget("CodexVsix/OfficialWebViewReadyTimeout");
    }

    private async Task WaitForReadySignalAsync(
        int generation,
        CodexOfficialWebViewControl webViewControl,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(ReadySignalTimeout, cancellationToken);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            if (_disposed
                || _ready
                || _recovering
                || generation != _initializationGeneration
                || !ReferenceEquals(webViewControl, _webViewControl))
            {
                return;
            }

            ShowFailure(
                "ready-timeout",
                new TimeoutException(
                    "The Codex webview navigation completed but the interface did not become ready within "
                    + ReadySignalTimeout.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)
                    + " seconds."));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void CancelReadySignalTimeout()
    {
        var timeoutCts = _readyTimeoutCts;
        _readyTimeoutCts = null;
        if (timeoutCts is null)
        {
            return;
        }

        try
        {
            timeoutCts.Cancel();
        }
        finally
        {
            timeoutCts.Dispose();
        }
    }

    private void OnFileDragOver(object sender, DragEventArgs e)
    {
        if (!CanAcceptNativeDrop(e.Data)) return;

        e.Effects = CodexFileDrop.GetPreviewEffect(e.AllowedEffects, CodexFileDrop.IsReferenceDrop(e.Data));
        e.Handled = true;
        SetDropHint(e.Effects != DragDropEffects.None);
    }

    private void SetDropHint(bool visible)
    {
        if (_showingDropHint == visible || !_ready || _disposed) return;
        _showingDropHint = visible;
        // WPF adorners would be behind a windowed WebView.
        var text = _viewModel.Localization.Culture.TwoLetterISOLanguageName switch
        {
            "de" => "Dateien, Ordner oder Projekte hier ablegen",
            "fr" => "Déposer les fichiers, dossiers ou projets ici",
            "es" => "Soltar archivos, carpetas o proyectos aquí",
            "pt" => "Soltar arquivos, pastas ou projetos aqui",
            _ => "Drop files, folders or projects here"
        };
        PostMessage(new JObject
        {
            ["type"] = "vs-file-drop-hint",
            ["text"] = visible ? text : string.Empty
        });
    }

    private void OnFileDragLeave(object sender, DragEventArgs e)
    {
        SetDropHint(false);
    }

    private void OnFileDrop(object sender, DragEventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        SetDropHint(false);
        if (!CanAcceptNativeDrop(e.Data)) return;

        e.Handled = true;
        e.Effects = DragDropEffects.None;
        var preview = CodexFileDrop.GetPreviewEffect(e.AllowedEffects, CodexFileDrop.IsReferenceDrop(e.Data));
        if (preview == DragDropEffects.None) return;
        if (HandleNativeDrop(e.Data) && preview == DragDropEffects.Copy)
            e.Effects = DragDropEffects.Copy;
    }

    private bool CanAcceptNativeDrop(IDataObject data)
    {
        try { return _ready && !_disposed && CodexFileDrop.CanHandleNativeDrop(data); }
        catch (Exception ex)
        {
            ActivityLog.TryLogError("CodexVsix", "[native drag enter] " + ex);
            return false;
        }
    }

    private bool HandleNativeDrop(IDataObject data)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        if (!CanAcceptNativeDrop(data)) return false;
        try
        {
            var content = CodexFileDrop.GetNativeContent(data);
            var attached = AttachDroppedPaths(content.Files);
            if (content.Names.Count == 0) return attached;
            PostMessage(new JObject
            {
                ["type"] = "add-context-names",
                ["names"] = new JArray(content.Names)
            });
            return true;
        }
        catch (Exception ex)
        {
            ActivityLog.TryLogError("CodexVsix", "[native file drop] " + ex);
            return false;
        }
    }

    private bool AttachDroppedPaths(IEnumerable<string> paths)
    {
        var files = CodexFileDrop.ExistingFiles(paths)
            .Select(CodexOfficialWebViewBridge.ToPickedFile).ToArray();
        if (files.Length == 0) return false;
        foreach (var file in files)
        {
            PostMessage(new JObject
            {
                ["type"] = "add-context-file",
                ["image"] = CodexFileDrop.IsSupportedImage(file["fsPath"]!.Value<string>()!),
                ["file"] = file
            });
        }
        return true;
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        HandleWebMessageReceivedAsync(e).FileAndForget("CodexVsix/OfficialWebViewMessage");
    }

    private async Task HandleWebMessageReceivedAsync(CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var envelope = JObject.Parse(e.WebMessageAsJson);
            if (_recovering || _disposed)
            {
                return;
            }

            var type = envelope["message"]?["type"]?.Value<string>();
            if (type == "attach-dropped-files")
            {
                if (_ready && !_isSettingsSurface
                    && Uri.TryCreate(e.Source, UriKind.Absolute, out var source)
                    && source.Scheme == Uri.UriSchemeHttps
                    && source.Host == CodexOfficialWebViewShell.ShellHostName)
                {
                    AttachDroppedPaths(e.AdditionalObjects.OfType<CoreWebView2File>().Select(file => file.Path));
                }
                return;
            }
            if (string.Equals(type, "webview-ready", StringComparison.Ordinal)
                || string.Equals(type, "ready", StringComparison.Ordinal))
            {
                CancelReadySignalTimeout();
                _ready = true;
                _statusLayer.Visibility = Visibility.Collapsed;
                FlushQueuedMessages();
                _bridge.EnableInteractiveServerRequests();
                ReportReadyOnce();
            }

            await _bridge.HandleEnvelopeAsync(envelope, _lifetimeCts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ActivityLog.TryLogError("CodexVsix", "[official webview message] " + ex);
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_externalNavigationIds.Remove(e.NavigationId))
        {
            CodexDiagnosticLogger.Shared.Write(
                "webview.navigation.external-completed",
                new JObject { ["navigationId"] = e.NavigationId.ToString(CultureInfo.InvariantCulture) });
            return;
        }

        if (!e.IsSuccess)
        {
            ShowFailure("navigation", new InvalidOperationException(
                "The Codex webview navigation failed: " + e.WebErrorStatus));
            return;
        }

        _nativeDropTarget?.Refresh();
        CodexDiagnosticLogger.Shared.Write(
            "webview.navigation.completed",
            CreateHostDiagnosticDetails());
        if (!_ready && !_recovering && !_disposed)
        {
            StartReadySignalTimeout(_initializationGeneration, _webViewControl);
        }
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)
            || string.Equals(uri.Host, CodexOfficialWebViewShell.AssetHostName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Host, CodexOfficialWebViewShell.ShellHostName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(uri.Scheme, "about", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        e.Cancel = true;
        _externalNavigationIds.Add(e.NavigationId);
        OpenExternalUri(e.Uri);
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        OpenExternalUri(e.Uri);
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        ShowFailure("process", new InvalidOperationException(
            "The Codex webview process failed: " + e.ProcessFailedKind));
    }

    private void SubscribeToThemeChanges()
    {
        if (_themeSubscribed)
        {
            return;
        }

        VSColorTheme.ThemeChanged += OnVisualStudioThemeChanged;
        _themeSubscribed = true;
    }

    private void OnVisualStudioThemeChanged(ThemeChangedEventArgs e)
    {
        _bridge.PostTheme();
    }

    private void PostMessage(JObject message)
    {
        if (_disposed)
        {
            return;
        }

        if (!Dispatcher.CheckAccess())
        {
            PostMessageOnUiThreadAsync((JObject)message.DeepClone())
                .FileAndForget("CodexVsix/OfficialWebViewPostMessage");
            return;
        }

        if (WebView.CoreWebView2 is null || !_ready)
        {
            if (_queuedMessages.Count >= MaxQueuedMessages)
            {
                _queuedMessages.RemoveAt(0);
            }

            _queuedMessages.Add((JObject)message.DeepClone());
            return;
        }

        WebView.CoreWebView2.PostWebMessageAsJson(message.ToString(Formatting.None));
    }

    private async Task PostMessageOnUiThreadAsync(JObject message)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_lifetimeCts.Token);
        PostMessage(message);
    }

    private void FlushQueuedMessages()
    {
        if (!_ready || WebView.CoreWebView2 is null)
        {
            return;
        }

        foreach (var message in _queuedMessages)
        {
            WebView.CoreWebView2.PostWebMessageAsJson(message.ToString(Formatting.None));
        }

        _queuedMessages.Clear();
    }

    private void UnsubscribeAndDispose(CodexOfficialWebViewControl webViewControl)
    {
        _nativeDropTarget?.Dispose();
        _nativeDropTarget = null;
        var webView = webViewControl.WebView;
        webView.ZoomFactorChanged -= OnChatZoomFactorChanged;
        try
        {
            var core = webView.CoreWebView2;
            if (core is not null)
            {
                core.WebMessageReceived -= OnWebMessageReceived;
                core.NavigationCompleted -= OnNavigationCompleted;
                core.NavigationStarting -= OnNavigationStarting;
                core.NewWindowRequested -= OnNewWindowRequested;
                core.ProcessFailed -= OnProcessFailed;
            }
        }
        catch (InvalidOperationException)
        {
        }

        try
        {
            webViewControl.Dispose();
        }
        catch (Exception ex)
        {
            CodexDiagnosticLogger.Shared.Write(
                "webview.control.dispose-failed",
                new JObject { ["error"] = ex.Message });
        }
    }

    public void PrefillComposer(string text)
    {
        _bridge.HideHistoryWindow();
        _bridge.PostSharedObject(
            "composer_prefill",
            new JObject
            {
                ["text"] = text ?? string.Empty,
                ["cwd"] = ResolveWorkingDirectory()
            });
        NavigateTo("/", focusComposer: true);
    }

    internal async Task<bool> AttachDocumentAsync(string path)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_lifetimeCts.Token);
        const string hasComposer = """
            [...document.querySelectorAll('[data-codex-composer="true"][contenteditable="true"]')]
                .some(editor => editor.getClientRects().length > 0)
            """;
        // The WebView ready signal can precede mounting the restored chat's composer.
        for (var attempt = 0; attempt < 150 && !_disposed && !_isSettingsSurface; attempt++)
        {
            if (_ready && !_recovering && WebView.CoreWebView2 is { } core &&
                await core.ExecuteScriptAsync(hasComposer) == "true" && core == WebView.CoreWebView2)
                return AttachDroppedPaths(new[] { path });
            await Task.Delay(100, _lifetimeCts.Token);
        }
        return false;
    }

    internal async Task<bool> AppendComposerAsync(string text)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_lifetimeCts.Token);
        if (!_ready && !_disposed)
        {
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnReady(object sender, CodexOfficialWebViewReadyEventArgs args) => ready.TrySetResult(true);
            Ready += OnReady;
            try
            {
                await Task.WhenAny(ready.Task, Task.Delay(ReadySignalTimeout, _lifetimeCts.Token));
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            }
            finally
            {
                Ready -= OnReady;
            }
        }
        if (!_ready || _disposed || WebView.CoreWebView2 is not { } browser) return false;
        var literal = new JValue(text).ToString(Formatting.None);
        var result = await browser.ExecuteScriptAsync("""
            (text => {
                const editors = [...document.querySelectorAll('[data-codex-composer="true"][contenteditable="true"]')]
                    .filter(editor => editor.getClientRects().length > 0);
                if (editors.length !== 1) return false;
                const editor = editors[0];
                editor.focus();
                if (document.activeElement !== editor) return false;
                const selection = document.getSelection();
                if (!selection) return false;
                const range = document.createRange();
                range.selectNodeContents(editor);
                range.collapse(false);
                selection.removeAllRanges();
                selection.addRange(range);
                return document.execCommand('insertText', false, (editor.textContent ? '\n\n' : '') + text);
            })
            """ + "(" + literal + ")").ConfigureAwait(false);
        return result == "true";
    }

    public void StartNewConversation()
    {
        _bridge.HideHistoryWindow();
        NavigateTo("/", focusComposer: true);
    }

    public void ShowSettings(string section = "")
    {
        var normalized = (section ?? string.Empty).Trim().Trim('/');
        if (!_isSettingsSurface)
        {
            global::CodexVsix.CodexToolWindowManager.ShowSettingsToolWindow(normalized);
            return;
        }

        NavigateTo(string.IsNullOrWhiteSpace(normalized) ? "/settings" : "/settings/" + normalized, focusComposer: false);
    }

    internal void PostQueryCacheInvalidation(JToken queryKey)
    {
        PostMessage(CodexOfficialWebViewBridge.CreateQueryInvalidationNotification(queryKey));
    }

    public void FocusComposer()
    {
        NavigateTo(_currentRoute, focusComposer: true);
    }

    private void NavigateTo(string path, bool focusComposer)
    {
        UpdateCurrentRoute(path);
        var state = new JObject();
        if (focusComposer)
        {
            state["focusComposerNonce"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        PostMessage(new JObject
        {
            ["type"] = "navigate-to-route",
            ["path"] = _currentRoute,
            ["state"] = state
        });
    }

    private void ShowFailure(string? failureKind, Exception exception)
    {
        if (_disposed || _fallbackRequested)
        {
            return;
        }

        if (!Dispatcher.CheckAccess())
        {
            ShowFailureOnUiThreadAsync(failureKind, exception)
                .FileAndForget("CodexVsix/OfficialWebViewFailure");
            return;
        }

        if (_recovering)
        {
            return;
        }

        ActivityLog.TryLogError("CodexVsix", "[official webview] " + exception);
        _recovering = true;
        _initializationGeneration++;
        CancelReadySignalTimeout();
        _bridge.DisableInteractiveServerRequests();
        _ready = false;
        _readyReported = false;
        _statusText.Text = "Recovering the Codex interface…\n\n" + exception.Message;
        _statusLayer.Visibility = Visibility.Visible;
        CodexDiagnosticLogger.Shared.Write(
            "webview.failure",
            new JObject
            {
                ["failureKind"] = failureKind ?? string.Empty,
                ["error"] = exception.Message,
                ["hostingMode"] = HostingModeName,
                ["profile"] = ProfileName,
                ["attemptNumber"] = _recoveryPlan.AttemptNumber,
                ["attemptCount"] = _recoveryPlan.AttemptCount,
                ["settingsSurface"] = _isSettingsSurface
            });

        if (_recoveryPlan.TryAdvance(out var nextAttempt))
        {
            CodexDiagnosticLogger.Shared.Write(
                "webview.recovery.attempt",
                new JObject
                {
                    ["triggerFailureKind"] = failureKind ?? string.Empty,
                    ["triggerReason"] = exception.Message,
                    ["nextHostingMode"] = CodexOfficialWebViewControlFactory.Format(nextAttempt.HostingMode),
                    ["nextProfile"] = CodexOfficialWebViewRecoveryPlan.FormatProfile(nextAttempt.ProfileKind),
                    ["attemptNumber"] = _recoveryPlan.AttemptNumber,
                    ["attemptCount"] = _recoveryPlan.AttemptCount,
                    ["settingsSurface"] = _isSettingsSurface
                });
            RetryAfterFailureAsync(failureKind ?? "official-failure")
                .FileAndForget("CodexVsix/OfficialWebViewRecovery");
            return;
        }

        _recovering = false;
        _statusText.Text = "The official Codex interface could not be loaded.\n\n"
            + exception.Message
            + "\n\nThe classic Visual Studio interface remains available.";
        CodexDiagnosticLogger.Shared.Write(
            "webview.recovery.exhausted",
            new JObject
            {
                ["failureKind"] = failureKind ?? string.Empty,
                ["reason"] = exception.Message,
                ["attemptCount"] = _recoveryPlan.AttemptCount,
                ["settingsSurface"] = _isSettingsSurface
            });
        RequestFallback(failureKind ?? "official-failure", exception.Message);
    }

    private void RequestFallback(string failureKind, string reason)
    {
        var handler = FallbackRequested;
        if (_fallbackRequested || handler is null)
        {
            return;
        }

        _fallbackRequested = true;
        handler(this, new CodexOfficialWebViewFallbackEventArgs(failureKind, reason));
    }

    private async Task ShowFailureOnUiThreadAsync(string? failureKind, Exception exception)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_lifetimeCts.Token);
        ShowFailure(failureKind, exception);
    }

    private async Task RetryAfterFailureAsync(string triggerFailureKind)
    {
        try
        {
            await Task.Yield();
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(_lifetimeCts.Token);
            if (_disposed || !_recovering)
            {
                return;
            }

            RecreateWebView(
                "recovery-" + triggerFailureKind,
                (PresentationSource.FromVisual(this) as HwndSource)?.Handle ?? IntPtr.Zero);
            _recovering = false;
            if (IsLoaded)
            {
                ScheduleHostObservation();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _recovering = false;
            ShowFailure("recovery-construction", ex);
        }
    }

    private void RecreateWebViewForHostChange(IntPtr currentRootWindow)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        RecreateWebView("host-window-changed", currentRootWindow);
    }

    private void RecreateWebView(string reason, IntPtr currentRootWindow)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        var previousControl = _webViewControl;
        var replacementControl = CodexOfficialWebViewControlFactory.Create(CurrentAttempt.HostingMode);
        CancelReadySignalTimeout();
        _initializationGeneration++;
        _initialized = false;
        _ready = false;
        _showingDropHint = false;
        _readyReported = false;
        _bridge.DisableInteractiveServerRequests();
        _statusText.Text = "Loading Codex…";
        _statusLayer.Visibility = Visibility.Visible;

        _nativeDropTarget?.Dispose();
        _nativeDropTarget = null;
        Children.Remove(previousControl.Element);
        UnsubscribeAndDispose(previousControl);
        _webViewControl = replacementControl;
        Children.Insert(0, _webViewControl.Element);
        _hostAttachmentTracker.ResetAfterRecreation(
            currentRootWindow,
            _webViewControl.NativeHostHandle);
        CodexDiagnosticLogger.Shared.Write(
            "webview.host.recreated",
            new JObject
            {
                ["reason"] = reason,
                ["hostingMode"] = HostingModeName,
                ["profile"] = ProfileName,
                ["attemptNumber"] = _recoveryPlan.AttemptNumber,
                ["attemptCount"] = _recoveryPlan.AttemptCount,
                ["rootHwnd"] = FormatHandle(currentRootWindow),
                ["route"] = _currentRoute
            });
    }

    private void ReportReadyOnce()
    {
        if (_readyReported)
        {
            return;
        }

        _readyReported = true;
        _initializationStopwatch.Stop();
        CodexDiagnosticLogger.Shared.Write(
            "webview.ready",
            new JObject
            {
                ["hostingMode"] = HostingModeName,
                ["profile"] = ProfileName,
                ["attemptNumber"] = _recoveryPlan.AttemptNumber,
                ["attemptCount"] = _recoveryPlan.AttemptCount,
                ["durationMilliseconds"] = _initializationStopwatch.ElapsedMilliseconds,
                ["route"] = _currentRoute,
                ["width"] = Math.Round(ActualWidth, 1),
                ["height"] = Math.Round(ActualHeight, 1)
            });
        Ready?.Invoke(
            this,
            new CodexOfficialWebViewReadyEventArgs(
                _initializationStopwatch.Elapsed,
                HostingModeName));
    }

    private void WriteShell(string shellPath, string resourceRoot)
    {
        var html = CodexOfficialWebViewShell.Build(
            resourceRoot,
            _webviewId,
            ResolveLocale(),
            CodexVisualStudioTheme.Capture(),
            _currentRoute,
            _viewModel.Settings.EnableDiagnosticLogging,
            _viewModel.TooltipsEnabled,
            _viewModel.FollowUpSuggestionsEnabled,
            _viewModel.AiFollowUpSuggestionsEnabled);
        File.WriteAllText(shellPath, html);
    }

    private void OnWorkspaceRouteChanged(string route)
    {
        ThreadHelper.ThrowIfNotOnUIThread();
        UpdateCurrentRoute(route);
        if (_disposed || WebView.CoreWebView2 is not { } core) return;
        // The renderer caches inbox items and draft attachments independently of host RPC queries.
        var directory = ResolveUserDataDirectory(CurrentAttempt.ProfileKind);
        WriteShell(Path.Combine(directory, "shell", "shell-" + _webviewId + ".html"), ResolveResourceRoot());
        // A reload can reuse the previous HTML, including its initial route.
        var address = new UriBuilder(core.Source)
        {
            Query = "webviewId=" + Uri.EscapeDataString(_webviewId) + "&revision=" + Guid.NewGuid().ToString("N")
        };
        core.Navigate(address.Uri.AbsoluteUri);
    }

    private void UpdateCurrentRoute(string route)
    {
        _initialRouteResolved = true;
        _currentRoute = NormalizeRoute(route);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CodexToolWindowViewModel.TooltipsEnabled))
        {
            PostMessage(new JObject
            {
                ["type"] = "tooltip-settings-state",
                ["enabled"] = _viewModel.TooltipsEnabled
            });
        }
        else if (e.PropertyName == nameof(CodexToolWindowViewModel.FollowUpSuggestionsEnabled))
        {
            PostMessage(new JObject
            {
                ["type"] = "follow-up-suggestions-settings-state",
                ["enabled"] = _viewModel.FollowUpSuggestionsEnabled
            });
        }
        else if (e.PropertyName == nameof(CodexToolWindowViewModel.AiFollowUpSuggestionsEnabled))
        {
            PostMessage(new JObject
            {
                ["type"] = "ai-follow-up-suggestions-settings-state",
                ["enabled"] = _viewModel.AiFollowUpSuggestionsEnabled
            });
        }
    }

    private void OnDiagnosticLoggingChanged(
        object? sender,
        CodexDiagnosticLoggingChangedEventArgs e)
    {
        PostMessage(new JObject
        {
            ["type"] = "diagnostic-logging-changed",
            ["enabled"] = e.Enabled
        });
    }

    private JObject CreateHostDiagnosticDetails()
    {
        var rootWindow = (PresentationSource.FromVisual(this) as HwndSource)?.Handle ?? IntPtr.Zero;
        return new JObject
        {
            ["hostingMode"] = HostingModeName,
            ["profile"] = ProfileName,
            ["attemptNumber"] = _recoveryPlan.AttemptNumber,
            ["attemptCount"] = _recoveryPlan.AttemptCount,
            ["settingsSurface"] = _isSettingsSurface,
            ["rootHwnd"] = FormatHandle(rootWindow),
            ["nativeHwnd"] = FormatHandle(_webViewControl.NativeHostHandle),
            ["loaded"] = IsLoaded,
            ["visible"] = IsVisible,
            ["width"] = Math.Round(ActualWidth, 1),
            ["height"] = Math.Round(ActualHeight, 1)
        };
    }

    private static string FormatHandle(IntPtr handle)
    {
        return "0x" + handle.ToInt64().ToString("X", CultureInfo.InvariantCulture);
    }

    private static string NormalizeRoute(string? route)
    {
        var value = string.IsNullOrWhiteSpace(route) ? "/" : route!.Trim();
        return value[0] == '/' ? value : "/" + value;
    }

    private static string ResolveUserDataDirectory(CodexOfficialWebViewProfileKind profileKind)
    {
        var directoryName = profileKind == CodexOfficialWebViewProfileKind.Recovery
            ? "WebView2-Recovery"
            : "WebView2";
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CodexVsix",
            directoryName);
    }

    private string ResolveWorkingDirectory()
    {
        var path = _viewModel.Settings.WorkingDirectory;
        return !string.IsNullOrWhiteSpace(path) && Directory.Exists(path)
            ? Path.GetFullPath(path)
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    private string ResolveLocale()
    {
        return string.IsNullOrWhiteSpace(_viewModel.Settings.LanguageOverride)
            ? CultureInfo.CurrentUICulture.Name
            : _viewModel.Settings.LanguageOverride;
    }

    private static string ResolveResourceRoot()
    {
        var assemblyDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)
            ?? AppDomain.CurrentDomain.BaseDirectory;
        var root = Path.Combine(assemblyDirectory, "UI", "CodexWebview");
        if (!File.Exists(Path.Combine(root, "webview", "index.html")))
        {
            throw new DirectoryNotFoundException(
                "The official Codex webview assets were not found at " + root);
        }

        return root;
    }

    private static void OpenExternalUri(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = uri,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ActivityLog.TryLogError("CodexVsix", "[official webview external navigation] " + ex);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_zoomWrite is { IsCompleted: false })
        {
            try { _zoomWrite.Join(); }
            catch (Exception ex) { ActivityLog.TryLogError("CodexVsix", "[chat zoom save] " + ex); }
        }
        Loaded -= OnLoaded;
        Unloaded -= OnUnloaded;
        SizeChanged -= OnSizeChanged;
        LayoutUpdated -= OnLayoutUpdated;
        PresentationSource.RemoveSourceChangedHandler(this, OnPresentationSourceChanged);
        CodexDiagnosticLogger.Shared.EnabledChanged -= OnDiagnosticLoggingChanged;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.WorkspaceRouteChanged -= OnWorkspaceRouteChanged;
        _hostLoadGeneration++;
        _initializationGeneration++;
        CancelReadySignalTimeout();
        _lifetimeCts.Cancel();
        _lifetimeCts.Dispose();
        _bridge.Dispose();
        CodexOfficialWebViewHostRegistry.Unregister(this);
        if (_themeSubscribed)
        {
            VSColorTheme.ThemeChanged -= OnVisualStudioThemeChanged;
            _themeSubscribed = false;
        }

        UnsubscribeAndDispose(_webViewControl);
        foreach (CodexOfficialWebViewProfileKind profile in Enum.GetValues(typeof(CodexOfficialWebViewProfileKind)))
            ShellFiles.Delete(Path.Combine(ResolveUserDataDirectory(profile), "shell"), "shell-" + _webviewId + ".html", TimeSpan.Zero);
    }
}

internal static class CodexOfficialWebViewHostRegistry
{
    private static readonly object SyncRoot = new();
    private static readonly List<WeakReference<CodexOfficialWebViewHost>> Hosts = new();
    private static WeakReference<CodexOfficialWebViewHost>? _primary;

    public static void Register(CodexOfficialWebViewHost host, bool isPrimary)
    {
        lock (SyncRoot)
        {
            RemoveDeadHosts();
            if (!Hosts.Any(reference => reference.TryGetTarget(out var existing) && ReferenceEquals(existing, host)))
            {
                Hosts.Add(new WeakReference<CodexOfficialWebViewHost>(host));
            }

            if (isPrimary)
            {
                _primary = new WeakReference<CodexOfficialWebViewHost>(host);
            }
        }
    }

    public static void Unregister(CodexOfficialWebViewHost host)
    {
        lock (SyncRoot)
        {
            Hosts.RemoveAll(reference => !reference.TryGetTarget(out var existing) || ReferenceEquals(existing, host));
            if (_primary is not null
                && (!_primary.TryGetTarget(out var primary) || ReferenceEquals(primary, host)))
            {
                _primary = null;
            }
        }
    }

    public static void BroadcastQueryInvalidation(CodexOfficialWebViewHost source, JToken queryKey)
    {
        List<CodexOfficialWebViewHost> targets;
        lock (SyncRoot)
        {
            RemoveDeadHosts();
            targets = Hosts
                .Select(reference => reference.TryGetTarget(out var host) ? host : null)
                .Where(host => host is not null && !ReferenceEquals(host, source))
                .Cast<CodexOfficialWebViewHost>()
                .ToList();

            if (_primary is not null
                && _primary.TryGetTarget(out var primary)
                && !ReferenceEquals(primary, source)
                && !targets.Contains(primary))
            {
                targets.Add(primary);
            }
        }

        foreach (var target in targets)
        {
            target.PostQueryCacheInvalidation(queryKey);
        }
    }

    public static bool TryPrefillComposer(string text)
    {
        if (!TryGet(out var host))
        {
            return false;
        }

        RunOnUiThreadAsync(() => host.PrefillComposer(text), "PrefillComposer")
            .FileAndForget("CodexVsix/OfficialWebViewPrefillComposer");
        return true;
    }

    internal static Task<bool?> TryAppendComposerAsync(string text)
        => TryEditComposerAsync(host => host.AppendComposerAsync(text));

    internal static Task<bool?> TryAttachDocumentAsync(string path)
        => TryEditComposerAsync(host => host.AttachDocumentAsync(path));

    private static async Task<bool?> TryEditComposerAsync(Func<CodexOfficialWebViewHost, Task<bool>> edit)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        if (!TryGet(out var host))
            return CodexRendererCoordinator.Shared.CurrentRenderer == CodexRendererKind.ClassicWpf ? (bool?)null : false;
        try
        {
            return await edit(host);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or OperationCanceledException)
        {
            return false;
        }
    }

    public static bool TryStartNewConversation()
    {
        if (!TryGet(out var host))
        {
            return false;
        }

        RunOnUiThreadAsync(host.StartNewConversation, "StartNewConversation")
            .FileAndForget("CodexVsix/OfficialWebViewStartNewConversation");
        return true;
    }

    public static bool TryFocusComposer()
    {
        if (!TryGet(out var host))
        {
            return false;
        }

        RunOnUiThreadAsync(host.FocusComposer, "FocusComposer")
            .FileAndForget("CodexVsix/OfficialWebViewFocusComposer");
        return true;
    }

    private static async Task RunOnUiThreadAsync(Action action, string operationName)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ActivityLog.TryLogError("CodexVsix", operationName + Environment.NewLine + ex);
        }
    }

    private static bool TryGet(out CodexOfficialWebViewHost host)
    {
        lock (SyncRoot)
        {
            host = null!;
            return _primary is not null
                && _primary.TryGetTarget(out host)
                && host.Visibility == Visibility.Visible;
        }
    }

    private static void RemoveDeadHosts()
    {
        Hosts.RemoveAll(reference => !reference.TryGetTarget(out _));
    }
}
