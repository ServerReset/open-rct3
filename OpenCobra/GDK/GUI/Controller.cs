// Immediate GUI Controller
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using DryIoc;
using Hexa.NET.ImGui;
using Hexa.NET.ImGui.Backends.OpenGL3;
using NLog;
using OpenCobra.GDK.Game;
using OpenCobra.GDK.Threading;
using Silk.NET.Input;
using System.Numerics;

namespace OpenCobra.GDK.GUI;

/// <summary>
/// ImGui rendering abstraction, initialized once per scene.
/// </summary>
public class Controller : ThreadAffine, IDisposable {
  private readonly Logger logger = LogManager.GetCurrentClassLogger();
  private readonly Platform.IWindow window = IGame.IoC.Resolve<Platform.IWindow>();
  private ImGuiContextPtr? context;
  private bool disposed;

  public static bool CaptureMouse => ImGui.GetIO().WantCaptureMouse;
  public static bool CaptureKeyboard => ImGui.GetIO().WantCaptureKeyboard;

  private Vector2 FramebufferSize => (Vector2)window.FramebufferSize.As<float>();

  public Controller(IInputContext input) {
    // Initialize ImGui
    var context = (this.context = ImGui.CreateContext()).Value;
    ImGui.SetCurrentContext(context);

    var io = ImGui.GetIO();
    io.DisplaySize = FramebufferSize;
    io.DisplayFramebufferScale = new Vector2(1);
    unsafe { io.IniFilename = null; }
    io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;
    io.ConfigFlags |= ImGuiConfigFlags.NavEnableGamepad;
    io.ConfigFlags |= ImGuiConfigFlags.DockingEnable;
    // TODO: io.ConfigFlags |= ImGuiConfigFlags.ViewportsEnable;

    var mouse = input.Mice[0];
    mouse.MouseMove += Mouse_Move;
    mouse.MouseDown += Mouse_Down;
    mouse.MouseUp += Mouse_Up;
    mouse.Scroll += Mouse_Scroll;

    // Setup GUI theme
    ImGui.StyleColorsDark();
    var style = ImGui.GetStyle();
    var mainScale = window.Dpi.X;
    style.ScaleAllSizes(mainScale);
    style.FontScaleDpi = mainScale;
    io.ConfigDpiScaleFonts = true;

    // Initialize GUI renderer
    ImGuiImplOpenGL3.SetCurrentContext(context);
    // TODO: Extract these magic numbers to the Materials namespace
    // GLSL ES contexts reject desktop GLSL, so the Android/GLES head gets an ES header.
    var glslVersion = window.API.API == Silk.NET.Windowing.ContextAPI.OpenGLES
      ? "#version 300 es"
      : "#version 150";
    if (!ImGuiImplOpenGL3.Init(glslVersion)) {
      var message = string.Format("Failed to initialize ImGui OpenGL implementation with GLSL v{0}", glslVersion.Split(' ')[1]);
      logger.Fatal(message);
      throw new PlatformNotSupportedException(message);
    }
  }

  /// <summary>Raised with each mouse move before it is queued; hosts use it for diagnostics.</summary>
  public static Action<Vector2>? MouseMoved;

  /// <summary>Raised at the start of each frame, before ImGui processes queued input; hosts use it to advance input state.</summary>
  public static Action? FrameStarting;

  private void Mouse_Move(IMouse mouse, Vector2 pos) => Invoke(() => {
    if (disposed || context is not { } ctx) return;
    ImGui.SetCurrentContext(ctx);
    MouseMoved?.Invoke(pos);
    ImGui.GetIO().AddMousePosEvent(pos.X, pos.Y);
  });

  private void Mouse_Down(IMouse mouse, MouseButton button) => Invoke(() => {
    if (disposed || context is not { } ctx) return;
    ImGui.SetCurrentContext(ctx);
    var index = ToImGuiButton(button);
    if (index is int i) ImGui.GetIO().AddMouseButtonEvent(i, down: true);
  });

  private void Mouse_Up(IMouse mouse, MouseButton button) => Invoke(() => {
    if (disposed || context is not { } ctx) return;
    ImGui.SetCurrentContext(ctx);
    var index = ToImGuiButton(button);
    if (index is int i) ImGui.GetIO().AddMouseButtonEvent(i, down: false);
  });

  private void Mouse_Scroll(IMouse mouse, ScrollWheel wheel) => Invoke(() => {
    if (disposed || context is not { } ctx) return;
    ImGui.SetCurrentContext(ctx);
    ImGui.GetIO().AddMouseWheelEvent(wheel.X, wheel.Y);
  });

  /// <summary>Queues a key press from the host's keyboard.</summary>
  public void KeyDown(ImGuiKey key) => Key(key, down: true);
  /// <summary>Queues a key release from the host's keyboard.</summary>
  public void KeyUp(ImGuiKey key) => Key(key, down: false);

  private void Key(ImGuiKey key, bool down) => Invoke(() => {
    if (disposed || context is not { } ctx) return;
    ImGui.SetCurrentContext(ctx);
    ImGui.GetIO().AddKeyEvent(key, down);
  });

  /// <summary>Queues characters typed on the host's keyboard.</summary>
  public void InputCharacters(string text) => Invoke(() => {
    if (disposed || context is not { } ctx) return;
    ImGui.SetCurrentContext(ctx);
    ImGui.GetIO().AddInputCharactersUTF8(text);
  });

  private static int? ToImGuiButton(MouseButton button) => button switch {
    MouseButton.Left => 0,
    MouseButton.Right => 1,
    MouseButton.Middle => 2,
    _ => null,
  };

  public void Update(double deltaSeconds) => Invoke(() => {
    if (disposed || context is null) return;

    var io = ImGui.GetIO();
    io.DeltaTime = Convert.ToSingle(deltaSeconds);
    var oldSize = io.DisplaySize;
    if (oldSize != FramebufferSize) logger.Trace(FramebufferSize);
    io.DisplaySize = FramebufferSize;
    io.DisplayFramebufferScale = new Vector2(1);
  });

  public void StartFrame() => Invoke(() => {
    // A frame can still be queued when the host tears the GUI down; skip it.
    if (disposed || context is null) return;
    // The hosted game may leave its own context current; process our queued input here.
    ImGui.SetCurrentContext(context.Value);
    // Advance host input (e.g. a latched touch) before this frame consumes it.
    FrameStarting?.Invoke();

    ImGuiImplOpenGL3.NewFrame();
    ImGui.NewFrame();
  });

  /// <summary>Raised after each rendered frame with its draw list and vertex totals; hosts use it for diagnostics.</summary>
  public static Action<int, int>? Rendered;

  public void Render() => Invoke(() => {
    if (disposed || context is null) return;

    ImGui.Render();
    var drawData = ImGui.GetDrawData();
    Rendered?.Invoke(drawData.CmdListsCount, drawData.TotalVtxCount);
    ImGuiImplOpenGL3.RenderDrawData(drawData);
  });

  public void Dispose() => Invoke(() => {
    if (disposed) return;
    Debug.Assert(context is not null);
    GC.SuppressFinalize(this);

    ImGuiImplOpenGL3.Shutdown();
    ImGuiImplOpenGL3.SetCurrentContext(null);
    ImGui.DestroyContext(context.Value);
    context = null;
    disposed = true;
  });
}
