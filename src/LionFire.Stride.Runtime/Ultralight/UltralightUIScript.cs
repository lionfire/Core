//#define ULSharp
// Based on https://github.com/makotech222/Ultralight-Stride3d_Integration
//  - See that repo's Readme for instructions

#define TRACE_Touch
#define TRACE_Keyboard
#if Ultralight
using System;
using System.IO;
using System.Linq;
using LionFire.Dependencies;
using Microsoft.Extensions.Logging;
using Stride.Core;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering.Sprites;
using Stride.UI.Controls;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;
using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.Extensions.Hosting;
using LionFire.Stride3D.Inputs;
using System.Diagnostics;
using Keys = Stride.Input.Keys;
using MediatR;
using System.Threading.Tasks;
using System.Threading;
#if LiveSharp
using LiveSharp;
using LionFire.LiveSharp;
#endif
using LionFire.Threading;
using LionFire.Dispatching;
using Stride.Audio;

#if ULSharp
using ImpromptuNinjas.UltralightSharp.Safe;
using MouseButton = ImpromptuNinjas.UltralightSharp.Enums.MouseButton;
using ULMouseEventType = ImpromptuNinjas.UltralightSharp.Enums.MouseEventType;
using ImpromptuString = ImpromptuNinjas.UltralightSharp.String;
using Renderer = ImpromptuNinjas.UltralightSharp.Safe.Renderer;
using ULView = ImpromptuNinjas.UltralightSharp.Safe.View;
using ULSession = ImpromptuNinjas.UltralightSharp.Safe.Session;
#error TODO:
using ULMouseEvent = ;
using ULKeyEvent = ;
using ULScrollEvent = ;
using ULKeyEventType = ImpromptuNinjas.UltralightSharp.Enums.KeyEventType
#elif ULNet
using Renderer = UltralightNet.Renderer;
using UltralightNet.AppCore;
using UltralightNet;
using ULView = UltralightNet.View;
using ULSession = UltralightNet.Session;
//using ULMouseEvent = UltralightNet.ULMouseEvent;
//using ULScrollEvent = UltralightNet.ULScrollEvent;
using System.Drawing;
using Stride.UI;

#endif

namespace LionFire.Stride3D.UI;

// TODO: Analyze for threadsafety.
// Docs:
// The Ultralight API is not thread-safe at this time-- calling the API from multiple threads is not supported and will lead 
// to subtle issues / application instability. The library does not need to run on the main thread though-- you can create 
// the Renderer on another thread and make all calls to the API on that thread.

public class UltralightUIScriptDispatcher
#if LiveSharp
    : INotificationHandler<UpdatedMethodNotification>
    , INotificationHandler<UpdatedResourceNotification>
#endif
{
#if LiveSharp
    Task INotificationHandler<UpdatedMethodNotification>.Handle(UpdatedMethodNotification notification, CancellationToken cancellationToken)
        => UltralightUIScript.Instance?.OnUpdatedMethodNotification(notification);

    Task INotificationHandler<UpdatedResourceNotification>.Handle(UpdatedResourceNotification notification, CancellationToken cancellationToken)
        => UltralightUIScript.Instance?.OnUpdatedResourceNotification(notification);
#endif

}

/// <remarks>
/// Sets up Ultralight to draws to Grid > Image "img"
/// Override Start() and Update() and call the base methods
/// </remarks>
public class UltralightUIScript : SyncScript, ISceneOverlay
{
    #region (Static)

    internal static UltralightUIScript Instance { get; set; } // TODO - avoid the static

    /// <summary>
    /// Should be only one renderer per Game.
    /// </summary>
    protected static Renderer renderer;

    #endregion

    #region Parameters

    [DataMemberIgnore]
    public Keys? ToggleKey { get; set; } = Keys.F10;
    public Keys? InspectorServerKey { get; set; } = Keys.F12;
    public Keys? ExternalBrowserKey { get; set; } = Keys.F9;
    public Keys? RefreshBrowserKey { get; set; } = Keys.F5;

    public bool ShouldPassToBrowser(Keys key)
        => key switch
        {
            Keys.F5 => false,
            Keys.F9 => false,
            Keys.F10 => false,
            _ => true
        };

    /// <summary>
    /// Full path to directory containing html files.
    /// </summary>
    [DataMemberIgnore]
    public string AssetDirectory { get; set; } = Path.Combine(Path.GetDirectoryName(Assembly.GetEntryAssembly().Location), "wwwroot");

    /// <summary>
    /// File path to main html file. Should be inside the AssetDirectory folder.
    /// </summary>
    [DataMemberIgnore]
    //public string LoadingUrl { get; set; } = "http://google.com"; // file:///index.html
    public string LoadingUrl { get; set; } = "file:///loading.html";

    [DataMemberIgnore]
    //public string StartUrl { get; set; } = "http://google.com";
    public string StartUrl { get; set; } = "http://localhost:7150/";

    /// <summary>
    /// Optional: supplies the URL to load once the host has started, e.g. from the web server's bound addresses
    /// (the port can move off its default when that one is taken). When it returns a value it overrides <see cref="StartUrl"/>.
    /// Called on the game thread after the host's ApplicationStarted.
    /// </summary>
    public static Func<string?>? StartUrlResolver { get; set; }

    /// <summary>
    /// How many screen pixels a CSS pixel takes. Null: 1 up to a window height of <see cref="AutomaticScaleHeight"/>, growing with
    /// the window from there, so that the page keeps its size relative to a big screen. Can be changed at any time.
    /// </summary>
    public static double? PageScale { get; set; }

    /// <summary>Folder for what the page keeps between runs (cookies, local storage). Null: "Cache" in <see cref="AssetDirectory"/>.</summary>
    public static string? CacheDirectory { get; set; }

    /// <summary>Folder for ultralight.log. Null: the system's temporary folder.</summary>
    public static string? LogDirectory { get; set; }

    public const double AutomaticScaleHeight = 800;

    /// <summary>In CSS pixels. No scale makes the page smaller than this, unless the window itself is: pages are designed to fit in it.</summary>
    public const double MinPageWidth = 1000, MinPageHeight = 600;

    /// <summary>The largest scale at which the page still has its minimum size.</summary>
    public static double GetMaxPageScale(double windowWidth, double windowHeight)
        => Math.Max(1, Math.Min(windowWidth / MinPageWidth, windowHeight / MinPageHeight));

    /// <summary>
    /// Optional: tells from the page's address whether the page wants the keyboard for itself (a menu, as opposed to a
    /// HUD over a running game). A focused text field always does.
    /// </summary>
    public static Func<string, bool>? PageTakesKeyboard { get; set; }

    #endregion

    #region Dependencies

    private ILogger Logger { get; set; }

    private IHostApplicationLifetime HostApplicationLifetime { get; }

    private IDispatcher Dispatcher => StrideDispatcher.Instance;
    //private IDispatcher Dispatcher => dispatcher ??= DependencyContext.Current?.GetService<IDispatcher>();
    //private IDispatcher dispatcher ;

    #endregion

    #region Relationships

    /// <summary>
    /// View created by Ultralight.
    /// </summary>
    protected ULView View { get; set; }
    protected ULSession session;
    protected Texture texture;
    protected SpriteFromTexture sprite;

    #region ImageElement

    private UIComponent UIComponent => Entity.Get<UIComponent>();

    private ImageElement ImageElement
    {
        get => imageElement;
        set
        {
            imageElement = value;
            UpdateImageVisibility();
        }
    }
    private ImageElement imageElement;

    private void UpdateImageVisibility()
    {
        if (imageElement != null)
        {
            imageElement.Visibility = visible ? Stride.UI.Visibility.Visible : Stride.UI.Visibility.Hidden;
            imageElement.CanBeHitByUser = visible;
        }
        if (UIComponent?.Page?.RootElement != null)
        {
            if (UIComponent.Page.RootElement is Stride.UI.Panels.Grid grid)
            {
                grid.CanBeHitByUser = visible;
            }
        }
    }

    #endregion

    #endregion

    //Sound tReloadSound;
    //SoundInstance reloadSound;

    #region Construction and Destruction

    public UltralightUIScript()
    {
        Instance ??= this;
        Logger = DependencyContext.Current?.GetService<ILogger<UltralightUIScript>>() ?? (ILogger)Logging.Null.NullLogger.Instance;
        HostApplicationLifetime = DependencyContext.Current?.GetService<IHostApplicationLifetime>();
    }

    //void InitSound()
    //{
    //    try
    //    {
    //        Sound tReloadSound = Content.Load<Sound>("Audio/Tiny Button Push-SoundBible.com-513260752 [notification]");
    //        reloadSound = tReloadSound.CreateInstance();
    //        reloadSound.Volume = 0.25f;
    //        reloadSound.Play();
    //    }
    //    catch (Exception ex)
    //    {
    //        Logger.LogError(ex, "Failed to init sound");
    //    }
    //}


#if ULNet && false
    void Headless_TOTRIAGE()
    {
        AppCoreMethods.SetPlatformFontLoader();
        var cfg = new ULConfig();
        using Renderer renderer = ULPlatform.CreateRenderer(cfg);
        // --------------

        // Create View
        using View view = renderer.CreateView(1024, 768);

        // Load URL

        bool loaded = false;

        view.OnFinishLoading += (_, _, _) =>
        {
            loaded = true;
        };

        view.URL = "https://ultralig.ht";

        // Update Renderer until page is loaded
        while (!loaded)
        {
            renderer.Update();
            // give time to process network etc.
            Thread.Sleep(10);
        }

        // Render
        renderer.Render();

        // Get Surface
        ULSurface surface = view.Surface ?? throw new Exception("Surface not found, did you perhaps set ViewConfig.IsAccelerated to true?");

        // Get Bitmap
        ULBitmap bitmap = surface.Bitmap;

        // Save bitmap to png file
        var path = Path.GetDirectoryName(typeof(Program).Assembly.Location)!;
        bitmap.WritePng(Path.Combine(path, "OUTPUT12345.png"));
    }
#endif

    protected void InitUltralight()
    {
#if ULSharp
        Ultralight.SetLogger(new Logger { LogMessage = LoggerCallback });
        using var cfg = new Config();

        var cachePath = Path.Combine(AssetDirectory, "Cache");
        cfg.SetCachePath(cachePath);

        var resourcePath = Path.Combine(AssetDirectory, "resources");
        cfg.SetResourcePath(resourcePath);

        cfg.SetUseGpuRenderer(false);
        cfg.SetEnableImages(true);
        cfg.SetEnableJavaScript(true);

        AppCore.EnablePlatformFontLoader();
        AppCore.EnablePlatformFileSystem(AssetDirectory);

        renderer = new Renderer(cfg);
#elif ULNet
        //UltralightNet.Logger.LogMessage = LoggerCallback;    // TODO
        var logPath = Path.Combine(LogDirectory ?? Path.GetTempPath(), "ultralight.log");
        Logger.LogInformation("Ultralight log: {LogPath}", logPath);
        AppCoreMethods.ulEnableDefaultLogger(logPath);
        AppCoreMethods.SetPlatformFontLoader();
        AppCoreMethods.ulEnablePlatformFileSystem(AssetDirectory);

        var cfg = new ULConfig();

        cfg.CachePath = (CacheDirectory ?? Path.Combine(AssetDirectory, "Cache")) + Path.DirectorySeparatorChar;
        // Relative to the platform file system root (AssetDirectory) set above. Ultralight exits the process if it
        // can't load resources/icudt67l.dat, and an absolute path here doesn't resolve on Linux.
        cfg.ResourcePathPrefix = "resources/";

        //cfg.UseGpuRenderer = false;
        //cfg.SetEnableImages(true);
        //cfg.SetEnableJavaScript(true);

        renderer = ULPlatform.CreateRenderer(cfg);
#endif

    }

    // No finalizer: all instances share one renderer, which may only be disposed by the thread that made it. Also a headless simulation's
    // scene has an instance, which never starts; when that was collected, its finalizer brought the client down.

    #endregion

    #region State

    #region Settings

    public bool AutoReload { get; set; } = true;

    #endregion

    protected uint width;
    protected uint height;

    private bool loadedLoadingUrl = false;
    private bool IsWebServerAvailable => HostApplicationLifetime.ApplicationStarted.IsCancellationRequested;
    private bool startedLoadingStartUrl = false;
    private bool JavascriptTestComplete = false;

    #region Visible

    [DataMemberIgnore]
    public bool Visible
    {
        get => visible;
        set
        {
            visible = value;
            UpdateImageVisibility();
        }
    }
    private bool visible = true;

    [DataMemberIgnore]
    public bool IsPointerOverPage { get => Visible && isPointerOverPage; private set => isPointerOverPage = value; }
    private bool isPointerOverPage;

    [DataMemberIgnore]
    public bool HasKeyboard => Visible && renderer != null && View != null && (hasTextFocus || isKeyboardPage);
    private bool isKeyboardPage;
    private bool hasTextFocus;

    #endregion

    ComponentUI pendingInputEvents = new ComponentUI();

    #endregion

    #region Event Handlers

    #region MediatR

    public bool IsWebUI(Type type) => type.FullName.Contains("Blazor") || type.BaseType == typeof(Microsoft.AspNetCore.Components.ComponentBase);

#if LiveSharp
    internal Task OnUpdatedMethodNotification(UpdatedMethodNotification notification)
    {
        //Logger.LogInformation($"OnUpdatedMethodNotification -- " + notification.UpdatedMethod.DeclaringType.BaseType.BaseType.FullName);
        if (AutoReload)
        {
            if (IsWebUI(notification.UpdatedMethod.DeclaringType))
            {
                Logger.LogInformation($"AutoReloading due to method change: {notification.UpdatedMethod.DeclaringType.FullName}.{notification.UpdatedMethod.MethodIdentifier}");
                return Dispatcher.BeginInvoke(() =>
                {
                    //try
                    //{
                    //    reloadSound.Play();
                    //}
                    //catch (Exception ex)
                    //{
                    //    Logger.LogError(ex, "Error playing sound");
                    //}
                    View.Reload();
                });
            }
            else
            {
                Logger.LogDebug($"Ignorning non-web UI code change in {notification.UpdatedMethod.DeclaringType}");
            }
        }
        return Task.CompletedTask;
    }

    internal Task OnUpdatedResourceNotification(UpdatedResourceNotification notification)
    {
        var path = notification?.Path;
        if (path != null &&
            (path.EndsWith(".css"))
            )
        {
            Dispatcher.BeginInvoke(() =>
            {
                View?.Reload();
            });
        }
        return Task.CompletedTask;

    }
#endif

    #endregion

    private void OnPrivateWebServerStarted()
    {
        if (startedLoadingStartUrl) return;

        startedLoadingStartUrl = true;
        var url = StartUrlResolver?.Invoke() ?? StartUrl;
        Logger.LogInformation($"Loading: {url}");
        SetUrl(url);
        renderer.Render();
    }

    private void SetUrl(string url)
    {
#if ULSharp
        View.LoadUrl(LoadingUrl); // TEMP commented
#else
        View.URL = url;
#endif
        loaded = false;

    }
    private bool loaded = false;
    public async Task WaitForLoaded()
    {
        while (!loaded)
        {
            renderer.Update();
            await Task.Delay(10);
        }
        renderer.Render();
        TakeScreenshot();
    }

    #region Diag

    private void TakeScreenshot()
    {
        ULSurface surface = View.Surface ?? throw new Exception("Surface not found, did you perhaps set ViewConfig.IsAccelerated to true?");

        ULBitmap bitmap = surface.Bitmap;
        var path = Path.GetDirectoryName(@"z:\log\"); // TEMP
        bitmap.WritePng(Path.Combine(path, $"Snapshot-{SnapshotId++}.png"));
    }
    static int SnapshotId = 0;

    #endregion

    #region Event Handlers: Stride UI

    #region Mouse / Touch

    private void ImageElement_MouseOverStateChanged(object sender, Stride.UI.PropertyChangedArgs<Stride.UI.MouseOverState> e)
    {
        Logger.LogDebug($"MouseOverStateChanged {e.NewValue}");
    }

    private void ImageElement_TouchEnter(object sender, Stride.UI.TouchEventArgs e)
    {
        Logger.LogDebug("TouchEnter " + e.ScreenPosition);
    }

    private void ImageElement_TouchDown(object sender, Stride.UI.TouchEventArgs e)
    {
#if TRACE_Touch
        Logger.LogTrace($"TouchDown {e.ScreenPosition} ({(int)(e.ScreenPosition.X * width)},{(int)(e.ScreenPosition.Y * height)}) {(Input.Mouse.DownButtons.Any() ? Input.Mouse.DownButtons.Select(m => m.ToString()).Aggregate((x, y) => $"{x},{y}") : "")}");
#endif

#if ULNet
        // The page needs the pointer over the target before the press.
        EnqueueMouse(ULMouseEventType.MouseMoved, e.ScreenPosition, ULMouseEventButton.None);
        EnqueueMouse(ULMouseEventType.MouseDown, e.ScreenPosition, ULMouseEventButton.Left);
#endif
        e.Handled = false;
    }

    private void ImageElement_TouchUp(object sender, Stride.UI.TouchEventArgs e)
    {
#if TRACE_Touch
        Logger.LogTrace($"TouchUp {e.ScreenPosition} ({(int)(e.ScreenPosition.X * width)},{(int)(e.ScreenPosition.Y * height)})");
#endif

#if ULSharp
        pendingInputEvents.MouseEvents.Enqueue(new ULMouseEvent(ULMouseEventType.MouseUp, (int)(e.ScreenPosition.X * width), (int)(e.ScreenPosition.Y * height), ULMouseButton.Left));
#else
        EnqueueMouse(ULMouseEventType.MouseUp, e.ScreenPosition, ULMouseEventButton.Left);
#endif
    }

#if ULNet
    /// <summary>Ultralight takes the mouse's position in CSS pixels, not the window's, which differ unless the page's scale is 1.</summary>
    private void EnqueueMouse(ULMouseEventType type, Stride.Core.Mathematics.Vector2 screenPosition, ULMouseEventButton button)
        => pendingInputEvents.MouseEvents.Enqueue(new ULMouseEvent
        {
            Type = type,
            X = (int)(screenPosition.X * width / scale),
            Y = (int)(screenPosition.Y * height / scale),
            Button = button,
        });

    private Stride.Core.Mathematics.Vector2 lastMousePosition;

    /// <summary>Forwards hovering and the wheel, which Stride UI's touch events don't cover.</summary>
    private void ForwardMouse()
    {
        if (!Visible || !Input.HasMouse) return;

        var position = Input.MousePosition;
        if (position != lastMousePosition)
        {
            lastMousePosition = position;
            var button = Input.IsMouseButtonDown(Stride.Input.MouseButton.Left) ? ULMouseEventButton.Left : ULMouseEventButton.None;
            EnqueueMouse(ULMouseEventType.MouseMoved, position, button);
        }
        // Not a press on the 3D view, which has uses of its own for this button.
        if (Input.IsMouseButtonPressed(Stride.Input.MouseButton.Right) && IsPointerOverPage)
        {
            isRightDown = true;
            EnqueueMouse(ULMouseEventType.MouseDown, position, ULMouseEventButton.Right);
        }
        if (isRightDown && !Input.IsMouseButtonDown(Stride.Input.MouseButton.Right))
        {
            isRightDown = false;
            EnqueueMouse(ULMouseEventType.MouseUp, position, ULMouseEventButton.Right);
        }
        // An event for each notch, as in browsers: a page may count them. (Input.MouseWheelDelta only knows the largest turn of a frame.)
        foreach (var turn in Input.Events)
        {
            if (turn is not Stride.Input.MouseWheelEvent { WheelDelta: var rest }) continue;
            while (rest != 0)
            {
                var notch = Math.Clamp(rest, -1, 1);
                rest -= notch;
                pendingInputEvents.ScrollEvents.Enqueue(new ULScrollEvent { Type = ULScrollEventType.ByPixel, DeltaY = (int)(notch * WheelPixels) });
            }
        }
    }
    private bool isRightDown;
    private const float WheelPixels = 60;
#endif

    #endregion

    #region Keyboard

#if ULNet
    /// <summary>
    /// Asks the page where it is. Ultralight tells of a page that was loaded, but neither OnChangeURL nor View.URL of one that a script
    /// has changed to (history.pushState), as Blazor does.
    /// </summary>
    private void UpdateKeyboardPage()
    {
        if (PageTakesKeyboard is not { } takesKeyboard || Stopwatch.GetElapsedTime(pageAddressReadAt) < PageAddressInterval) return;
        pageAddressReadAt = Stopwatch.GetTimestamp();

        var address = View.EvaluateScript("location.href", out _);
        if (string.IsNullOrEmpty(address) || address == pageAddress) return;
        pageAddress = address;
        isKeyboardPage = takesKeyboard(address);
    }
    private static readonly TimeSpan PageAddressInterval = TimeSpan.FromMilliseconds(100);
    private long pageAddressReadAt;
    private string? pageAddress;

    /// <summary>
    /// Forwards the frame's keys: the key itself, for shortcuts and moving the focus, and, while a text field has the focus,
    /// the text the player's keyboard layout makes of it.
    /// </summary>
    private void ForwardKeyboard()
    {
        if (!Visible || !Input.HasKeyboard) return;

        UpdateKeyboardPage();

        var textFocus = View.HasInputFocus;
        if (textFocus != hasTextFocus)
        {
            hasTextFocus = textFocus;
            if (textFocus) Input.TextInput?.EnabledTextInput();
            else Input.TextInput?.DisableTextInput();
        }

        foreach (var inputEvent in Input.Events)
        {
            switch (inputEvent)
            {
                case Stride.Input.KeyEvent key when ShouldPassToBrowser(key.Key): ForwardKey(key); break;
                case Stride.Input.TextInputEvent { Type: Stride.Input.TextInputEventType.Input, Text.Length: > 0 } text when textFocus: EnqueueCharacters(text.Text); break;
            }
        }
    }

    private void ForwardKey(Stride.Input.KeyEvent key)
    {
        var code = key.Key.ToWindowsVirtualKeyCode();
        if (code == 0) return;

        ULKeyEventModifiers modifiers = 0;
        if (Input.IsKeyDown(Keys.LeftShift) || Input.IsKeyDown(Keys.RightShift)) modifiers |= ULKeyEventModifiers.ShiftKey;
        if (Input.IsKeyDown(Keys.LeftCtrl) || Input.IsKeyDown(Keys.RightCtrl)) modifiers |= ULKeyEventModifiers.CtrlKey;
        if (Input.IsKeyDown(Keys.LeftAlt) || Input.IsKeyDown(Keys.RightAlt)) modifiers |= ULKeyEventModifiers.AltKey;

        // Alt+Enter is for the window (fullscreen). A page would take it for Enter, and press a button.
        if (modifiers.HasFlag(ULKeyEventModifiers.AltKey) && key.Key is Keys.Enter or Keys.NumPadEnter) return;

        pendingInputEvents.KeyboardEvents.Enqueue(ULKeyEvent.Create(key.IsDown ? ULKeyEventType.RawKeyDown : ULKeyEventType.KeyUp,
            modifiers, code, 0, "", "", isKeypad: false, isAutoRepeat: key.RepeatCount > 0, isSystemKey: false));

        // Enter presses the focused button, or starts a new line, through its character; no text event comes with it.
        if (key.IsDown && key.Key == Keys.Enter) EnqueueCharacters("\r");
    }

    private void EnqueueCharacters(string text)
        => pendingInputEvents.KeyboardEvents.Enqueue(ULKeyEvent.Create(ULKeyEventType.Char, 0, 0, 0, text, text, false, false, false));
#endif

    #endregion

    #endregion

    #endregion

    #region Stride Component Overrides

    public override void Start()
    {
        base.Start();

        //InitSound();

        #region UIComponent

        var uiComponent = UIComponent;
        if (uiComponent == null) { Logger.LogError($"{this.GetType().FullName} script must be installed on the same Entity as UIComponent"); return; }

        #endregion

        #region ImageElement

        //var gridElement = uiComponent.Page.RootElement.VisualChildren.FirstOrDefault() as Stride.UI.Panels.Grid;

        imageElement = uiComponent.Page.RootElement.VisualChildren.OfType<ImageElement>().FirstOrDefault() as ImageElement;
        if (imageElement == null) { Logger.LogError($"Failed to find image element.  The first ImageElement in VisualChildren will be used."); return; }

        #region Events

        imageElement.TouchUp += ImageElement_TouchUp;
        imageElement.TouchDown += ImageElement_TouchDown;
        imageElement.TouchEnter += ImageElement_TouchEnter;
        imageElement.MouseOverStateChanged += ImageElement_MouseOverStateChanged;

        #endregion

        Logger.LogDebug($"Drawing to image: {imageElement.Name}");

        #endregion

        #region Ultralight setup

        (width, height, scale) = GetPageSize();
        CreateTexture();
        sprite = new SpriteFromTexture();

        if (renderer == null)
        {
            // An exception escaping a script stops the whole Stride game; a broken HTML overlay shouldn't take the
            // 3D view down with it. Update() is a no-op while renderer is null.
            try { InitUltralight(); }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Ultralight failed to initialize; the HTML UI overlay is disabled.");
                renderer = null;
                return;
            }
        }

#if ULNet
        session = renderer.DefaultSession;
        var viewConfig = new ULViewConfig()
        {
            EnableImages = true,
            EnableJavaScript = true,
            //FontFamilyFixed =
            //FontFamilySansSerif = 
            //FontFamilySerif = 
            //FontFamilyStandard = 
            //IsAccelerated = true,
            IsTransparent = true,
            InitialDeviceScale = scale,
            InitialFocus = true,
            //UserAgent = "Valor",
        };
        View = renderer.CreateView(width, height, viewConfig, session);
        // REVIEW - what was the true parameter in ULView?
#else
        session = new ULSession(renderer, false, "");
        View = new ULView(renderer, width, height, true, session);
#endif


#if ULSharp
        View.SetFinishLoadingCallback((data, caller, frameId, isMainFrame, url) =>
        {
            loadedLoadingUrl = true;
            Logger.LogInformation($"Finished loading: {url}");
        }, default);
#elif ULNet
        View.OnFinishLoading += View_OnFinishLoading;
        View.OnAddConsoleMessage += (source, level, message, line, column, sourceId) => Logger.Log(
            level switch { ULMessageLevel.Error => LogLevel.Error, ULMessageLevel.Warning => LogLevel.Warning, _ => LogLevel.Information },
            "[page] {Message} ({Source}:{Line}:{Column})", message, sourceId, line, column);
#endif

        #endregion

        #region LoadUrl

        if (!IsWebServerAvailable)
        {
            Logger.LogInformation("Web server not available yet.  Loading LoadingUrl.");
            SetUrl(LoadingUrl);

            //Task.Run(async () =>
            //{
            //    //await HostApplicationLifetime.ApplicationStarted;
            //    while(!IsWebServerAvailable)
            //    {
            //        Logger.LogInformation("Waiting for web server to start... ");
            //        await Task.Delay(250);
            //    }
            //    Logger.LogInformation("Waiting for web server to start...done.");
            //    OnPrivateWebServerStarted();
            //});
        }
        else
        {
            Logger.LogInformation("Web server already available.  (Skipping LoadingUrl.)");
            loadedLoadingUrl = true;
            OnPrivateWebServerStarted();
        }

        #endregion
    }

#if ULNet
    private void View_OnFinishLoading(ulong frameId, bool isMainFrame, string url)
    {
        loadedLoadingUrl = true;
        Logger.LogInformation("Finished loading: {url}.  (IsMainFrame: {IsMainFrame})", url, isMainFrame);
    }
#endif

    #region Size

    private double scale = 1;

    private (uint width, uint height, double scale) GetPageSize()
    {
        var target = GraphicsDevice.Presenter?.BackBuffer;
        var size = target != null ? new Size(target.Width, target.Height) : new Size((int)UIComponent.Resolution.X, (int)UIComponent.Resolution.Y);
        return ((uint)Math.Max(1, size.Width), (uint)Math.Max(1, size.Height), Math.Min(PageScale ?? Math.Max(1, Math.Round(size.Height / AutomaticScaleHeight, 2)), GetMaxPageScale(size.Width, size.Height)));
    }

    /// <summary>One pixel of the page per pixel of the window.</summary>
    private void CreateTexture()
    {
        texture?.Dispose();
        texture = Texture.New2D(this.GraphicsDevice, (int)width, (int)height, Stride.Graphics.PixelFormat.B8G8R8A8_UNorm_SRgb, TextureFlags.ShaderResource | TextureFlags.RenderTarget);
        UIComponent.Resolution = new Stride.Core.Mathematics.Vector3(width, height, UIComponent.Resolution.Z);
        isTextureStale = true;
    }
    private bool isTextureStale;

    private void FollowWindowSize()
    {
        var size = GetPageSize();
        if (size == (width, height, scale)) return;

        (width, height, scale) = size;
        View.DeviceScale = scale;
        View.Resize(width, height);
        CreateTexture();
        Logger.LogInformation("Page resized to {Width}x{Height}, scale {Scale}.", width, height, scale);
    }

    #endregion

    bool IsInspectorServerStarted = false;

    public override void Update()
    {
        if (renderer == null) return;

        if (!loadedLoadingUrl)
        {
            renderer.Update();
            renderer.Render();
            if (!loadedLoadingUrl) { return; }
        }
        if (!startedLoadingStartUrl && IsWebServerAvailable) { OnPrivateWebServerStarted(); }


        if (!JavascriptTestComplete) { DoJavascriptTest(); }

#if ULNet
        FollowWindowSize();
        ForwardMouse();
        ForwardKeyboard();
#endif
        FireInputs(pendingInputEvents);

        if (RefreshBrowserKey.HasValue && Input.PressedKeys.Contains(RefreshBrowserKey.Value))
        {
            Logger.LogInformation("Refreshing");
            View.Reload();
       }
         if (InspectorServerKey.HasValue && Input.PressedKeys.Contains(InspectorServerKey.Value)) {
            if(!IsInspectorServerStarted)
            {
                Logger.LogInformation("Ultralight Inspector Server starting...");
                IsInspectorServerStarted = renderer.TryStartRemoteInspectorServer("127.0.0.1", 7152); // TODO Make Port HARDCODE configurable
                Logger.LogInformation("Ultralight Inspector Server started.");
            }
            else
            {
                Logger.LogInformation("Ultralight Inspector Server already started.");
            }
        }
        if (ToggleKey.HasValue && Input.PressedKeys.Contains(ToggleKey.Value)) { Visible ^= true; }
        if (ExternalBrowserKey.HasValue && Input.PressedKeys.Contains(ExternalBrowserKey.Value))
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = StartUrlResolver?.Invoke() ?? StartUrl,
                    UseShellExecute = true
                };
                Process.Start(psi);
            }
            catch (System.ComponentModel.Win32Exception noBrowser)
            {
                if (noBrowser.ErrorCode == -2147467259) { Logger.LogError(noBrowser.Message); }
            }
            catch (System.Exception other)
            {
                Logger.LogError(other.Message);
            }
        }

        renderer.Update();
        renderer.Render();

        var surface = View.Surface;
        if (!surface.HasValue)
        {
            Logger.LogError("Ultralight: missing surface");
            return;
        }
        var bitmap = surface.Value.Bitmap;
        unsafe
        {
            var pixels = bitmap.LockPixels();

            // Uploading the whole page takes a while on a big screen, and most frames change nothing.
            if (isTextureStale || !surface.Value.DirtyBounds.IsEmpty)
            {
                isTextureStale = false;
                DataPointer dataPointer = new DataPointer((IntPtr)pixels, (int)bitmap.Height * (int)bitmap.Width * (int)bitmap.Bpp);
                texture.SetData(this.Game.GraphicsContext.CommandList, dataPointer);
                surface.Value.ClearDirtyBounds();
            }
            sprite.Texture = texture;
            imageElement.Source = sprite;

            var x = (int)(Input.MousePosition.X * bitmap.Width);
            var y = (int)(Input.MousePosition.Y * bitmap.Height);
            IsPointerOverPage = x >= 0 && y >= 0 && x < bitmap.Width && y < bitmap.Height
                && ((byte*)pixels)[y * bitmap.RowBytes + x * bitmap.Bpp + 3] != 0; // BGRA

            bitmap.UnlockPixels();
        }
        bitmap.Dispose();

        void FireInputs(ComponentUI ui)
        {
            while (pendingInputEvents.MouseEvents.TryDequeue(out var e)) { View.FireMouseEvent(e); }
            while (pendingInputEvents.ScrollEvents.TryDequeue(out var e)) { View.FireScrollEvent(e); }
            while (pendingInputEvents.KeyboardEvents.TryDequeue(out var e)) { View.FireKeyEvent(e); }
        }
        void DoJavascriptTest()
        {
            JavascriptTestComplete = true;
            try
            {
                var result = View.EvaluateScript($"console.log('hi ' + (2+2)); 2+2;", out string exception);
                Logger.LogInformation("Javascript returned: " + result);
                if (!string.IsNullOrEmpty(exception))
                {
                    Logger.LogError("Javascript returned exception: " + exception);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Javascript threw exception");
            }
        }
    }

    #endregion

    #region Classes

    public class ComponentUI
    {
        public ConcurrentQueue<ULMouseEvent> MouseEvents { get; set; } = new ConcurrentQueue<ULMouseEvent>();
        public ConcurrentQueue<ULKeyEvent> KeyboardEvents { get; set; } = new ConcurrentQueue<ULKeyEvent>();
        public ConcurrentQueue<ULScrollEvent> ScrollEvents { get; set; } = new ConcurrentQueue<ULScrollEvent>();
    }

    #endregion

    #region Logging

#if ULSharp
    private LoggerLogMessageCallback LoggerCallback
        => new LoggerLogMessageCallback((logLevel, msg) =>
        {
            var microsoftLogLevel = logLevel switch
            {
                ImpromptuNinjas.UltralightSharp.Enums.LogLevel.Error => LogLevel.Error,
                ImpromptuNinjas.UltralightSharp.Enums.LogLevel.Warning => LogLevel.Warning,
                ImpromptuNinjas.UltralightSharp.Enums.LogLevel.Info => LogLevel.Information,
                _ => LogLevel.Error,
            };
            Logger.Log(microsoftLogLevel, msg);
        });
#endif
    #endregion
}

#endif