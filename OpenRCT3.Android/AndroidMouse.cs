// AndroidMouse
//
// Minimal Silk.NET mouse over the tablet's single touch pointer, so GDK's
// ImGui Controller has an input device to read on Android.

using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Core;
using Silk.NET.Input;

namespace OpenRCT3.Android;

/// <summary>Touch-backed implementation of <see cref="IMouse"/>.</summary>
public sealed class AndroidMouse : IMouse {
  private readonly HashSet<MouseButton> pressed = [];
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

  public bool IsButtonPressed(MouseButton button) => pressed.Contains(button);

  private bool releasePending;
  private bool pressSeen;

  /// <summary>Feeds one touch event into the mouse.</summary>
  public void Touch(bool down, float x, float y) {
    Position = new(x, y);
    MouseMove?.Invoke(this, Position);
    if (down) {
      releasePending = false;
      if (pressed.Add(MouseButton.Left)) {
        lastButton = MouseButton.Left;
        MouseDown?.Invoke(this, MouseButton.Left);
      }
    } else if (pressed.Contains(MouseButton.Left)) {
      releasePending = true;
    }
  }

  /// <summary>
  /// Advances a latched touch press by one rendered frame. A quick tap that
  /// starts and ends between frames would otherwise never be seen as a click,
  /// because ImGui samples the button once per frame; holding the press for at
  /// least one frame before releasing it makes every tap a click.
  /// </summary>
  public void Tick() {
    if (pressed.Count == 0) return;
    if (!pressSeen) {
      pressSeen = true;
      return;
    }
    if (!releasePending) return;
    releasePending = false;
    pressSeen = false;
    pressed.Remove(MouseButton.Left);
    MouseUp?.Invoke(this, MouseButton.Left);
    if (lastButton is { } button) Click?.Invoke(this, button, Position);
  }

  public void Dispose() {
    IsConnected = false;
    pressed.Clear();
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
