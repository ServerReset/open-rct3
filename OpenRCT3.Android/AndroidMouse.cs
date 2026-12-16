// AndroidMouse
//
// Minimal Silk.NET mouse over the tablet's single touch pointer, so GDK's
// ImGui Controller has an input device to read on Android.

using System;
using System.Collections.Generic;
using System.Numerics;
using OpenCobra.GDK.GUI;
using Silk.NET.Core;
using Silk.NET.Input;

namespace OpenRCT3.Android;

/// <summary>Touch-backed implementation of <see cref="IMouse"/>.</summary>
public sealed class AndroidMouse : IMouse {
  // A quick tap must survive the frame boundary; see TouchLatch.
  private readonly TouchLatch latch = new();
  private MouseButton? lastButton;

  public string Name => "Touch";
  public int Index => 0;
  public bool IsConnected { get; private set; } = true;
  public Vector2 Position { get; set; }
  public ICursor Cursor { get; } = new AndroidCursor();
  public int DoubleClickTime { get; set; } = 500;
  public int DoubleClickRange { get; set; } = 16;
  public IReadOnlyList<ScrollWheel> ScrollWheels { get; } = [];
  public IReadOnlyList<MouseButton> SupportedButtons { get; } = [MouseButton.Left];

  public event Action<IMouse, Vector2>? MouseMove;
  public event Action<IMouse, MouseButton>? MouseDown;
  public event Action<IMouse, MouseButton>? MouseUp;
#pragma warning disable CS0067 // Part of IMouse; a touch screen has no scroll wheel or double click.
  public event Action<IMouse, ScrollWheel>? Scroll;
#pragma warning restore CS0067
  public event Action<IMouse, MouseButton, Vector2>? Click;
#pragma warning disable CS0067 // Part of IMouse; taps are delivered as single clicks.
  public event Action<IMouse, MouseButton, Vector2>? DoubleClick;
#pragma warning restore CS0067

  public bool IsButtonPressed(MouseButton button) =>
    button == MouseButton.Left && latch.IsPressed;

  /// <summary>Feeds one touch event into the mouse.</summary>
  public void Touch(bool down, float x, float y) {
    Position = new(x, y);
    MouseMove?.Invoke(this, Position);
    if (!down) {
      latch.OnTouch(false);
      return;
    }
    if (!latch.OnTouch(true)) return;
    lastButton = MouseButton.Left;
    MouseDown?.Invoke(this, MouseButton.Left);
  }

  /// <summary>
  /// Advances the latched press by one rendered frame, reporting the release
  /// (and the click) when it is due.
  /// </summary>
  public void Tick() {
    if (!latch.OnFrame()) return;
    MouseUp?.Invoke(this, MouseButton.Left);
    if (lastButton is { } button) Click?.Invoke(this, button, Position);
  }

  /// <summary>Raises a scroll wheel event, e.g. from a drag over the UI.</summary>
  public void ScrollBy(float x, float y) => Scroll?.Invoke(this, new ScrollWheel(x, y));

  public void Dispose() {
    IsConnected = false;
  }

  /// <summary>Cursor state; Android owns the physical cursor, so this is inert.</summary>
  private sealed class AndroidCursor : ICursor {
    public CursorMode CursorMode { get; set; } = CursorMode.Normal;
    public int HotspotX { get; set; }
    public int HotspotY { get; set; }
    public RawImage Image { get; set; }
    public bool IsConfined { get; set; }
    public StandardCursor StandardCursor { get; set; } = StandardCursor.Default;
    public CursorType Type { get; set; } = CursorType.Standard;
    public bool IsSupported(CursorMode mode) => mode == CursorMode.Normal;
    public bool IsSupported(StandardCursor cursor) => cursor == StandardCursor.Default;
  }
}
