// AndroidWindow
//
// GDK platform layer for Android: implements OpenCobra.GDK.Platform.IWindow
// (Silk.NET IView + IInputPlatform) on top of the EGL/GLES surface owned by
// AndroidGLSurface. Mirrors the role of the Windows GameWindow.

using System;
using OpenCobra.GDK.Platform;
using Silk.NET.Core;
using Silk.NET.Core.Contexts;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Windowing;

using IWindow = OpenCobra.GDK.Platform.IWindow;

namespace OpenRCT3.Android;

/// <summary>
/// Android implementation of GDK's window abstraction over an EGL surface.
/// </summary>
public sealed class AndroidWindow : IWindow, IDisposable {
  private readonly AndroidGLSurface gl;
  private readonly float density;
  private readonly AndroidGLContext glContext;
  private readonly AndroidNativeWindow native;
  private readonly AndroidInputContext input;
  private readonly long startTicks = Environment.TickCount64;
  private Vector2D<int> size;

  public AndroidWindow(AndroidGLSurface gl, float density = 1f) {
    this.gl = gl;
    this.density = density;
    size = new(gl.Width, gl.Height);
    glContext = new(gl);
    native = new(gl);
    input = new(gl.ContextHandle, new AndroidMouse());
  }

  // --- IView -----------------------------------------------------------------

  public nint Handle => gl.ContextHandle;
  public bool IsClosing { get; set; }
  public double Time => (Environment.TickCount64 - startTicks) / 1000.0;
  public Vector2D<int> FramebufferSize => new(gl.Width, gl.Height);
  public bool IsInitialized { get; private set; }

  public event Action<Vector2D<int>>? Resize;
  public event Action<Vector2D<int>>? FramebufferResize;
  public event Action? Closing;
  public event Action<bool>? FocusChanged;
  public event Action? Load;
  public event Action<double>? Update;
  public event Action<double>? Render;

  public void Initialize() {
    if (IsInitialized) return;
    IsInitialized = true;
    Load?.Invoke();
  }

  public void DoUpdate() => Update?.Invoke(Time);
  public void DoRender() => Render?.Invoke(Time);
  public void DoEvents() { }
  public void ContinueEvents() { }
  public void Reset() => IsClosing = false;
  public void Focus() => FocusChanged?.Invoke(true);

  public void Close() {
    if (IsClosing) return;
    IsClosing = true;
    Closing?.Invoke();
  }

  public Vector2D<int> PointToClient(Vector2D<int> point) => point;
  public Vector2D<int> PointToScreen(Vector2D<int> point) => point;
  public Vector2D<int> PointToFramebuffer(Vector2D<int> point) => point;

  public object Invoke(Delegate d, params object[] args) => d.DynamicInvoke(args)!;

  public void Run(Action onFrame) {
    while (!IsClosing) {
      DoUpdate();
      onFrame();
      DoRender();
    }
  }

  // --- IViewProperties -------------------------------------------------------

  public Silk.NET.Windowing.GraphicsAPI API =>
    new() { API = Silk.NET.Windowing.ContextAPI.OpenGLES };
  public double FramesPerSecond { get; set; } = 60;
  // The activity owns the EGL context and frame loop.
  public bool IsContextControlDisabled { get; set; } = true;
  public bool IsEventDriven { get; set; }
  public Vector4D<int>? PreferredBitDepth => null;
  public int? PreferredDepthBufferBits => null;
  public int? PreferredStencilBufferBits => null;
  public int? Samples => null;
  public bool ShouldSwapAutomatically { get; set; }
  public Vector2D<int> Size {
    get => size;
    set => size = value;
  }
  public double UpdatesPerSecond { get; set; } = 60;
  public VideoMode VideoMode => default;
  public bool VSync { get; set; } = true;

  // --- IWindowProperties -----------------------------------------------------

  public bool IsVisible { get; set; } = true;
  public Vector2D<int> Position { get; set; }
  public IGLContext SharedContext => glContext;
  public string Title { get; set; } = "OpenRCT3";
  public bool TopMost { get; set; }
  public bool TransparentFramebuffer => false;
  public WindowBorder WindowBorder { get; set; } = WindowBorder.Hidden;
  public string WindowClass => "OpenRCT3";
  public WindowState WindowState { get; set; } = WindowState.Normal;

  // --- IWindow ---------------------------------------------------------------

  public Rectangle<int> BorderSize => default;
#pragma warning disable CS0067 // Part of IWindow; nothing on Android drops files or moves the window.
  public event Action<string[]>? FileDrop;
  public event Action<Vector2D<int>>? Move;
#pragma warning restore CS0067
  public IMonitor Monitor { get; set; } = null!;
#pragma warning disable CS0067 // Part of IWindow; the window state never changes on Android.
  public event Action<WindowState>? StateChanged;
#pragma warning restore CS0067
  public IWindowHost Parent => null!;
  public void SetWindowIcon(ReadOnlySpan<RawImage> icons) { }

  // --- Context sources -------------------------------------------------------

  public IGLContext GLContext => glContext;
  public IVkSurface VkSurface => null!;
  public INativeWindow Native => native;

  // --- IInputPlatform --------------------------------------------------------

  public bool IsApplicable(IView view) => view is AndroidWindow;
  public IInputContext CreateInput(IView view) => input;

  /// <summary>The touch-backed mouse fed by the activity.</summary>
  public AndroidMouse Mouse => input.Mouse;

  // --- GDK -------------------------------------------------------------------

  // GDK's Controller treats Dpi.X as a UI scale factor (mdpi = 1), not raw DPI.
  public Dpi Dpi => new(density, density);

  public void Start() => Initialize();

  /// <summary>Raises resize events after the EGL surface changes size.</summary>
  internal void NotifyResize(int width, int height) {
    size = new(width, height);
    Resize?.Invoke(size);
    FramebufferResize?.Invoke(size);
  }

  public void Dispose() => Close();
}
