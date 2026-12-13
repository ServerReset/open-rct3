// AndroidInputAdapter
//
// Translates Android touch events into the original input State model
// (OpenRCT3.Platforms.Input.MouseState), which is what the game's input
// handling consumes on the desktop heads.

using Android.Views;
using OpenRCT3.Platforms.Input;
using Silk.NET.Input;
using System.Numerics;

namespace OpenRCT3.Android;

/// <summary>Maintains the original input state from touch events.</summary>
internal sealed class AndroidInputAdapter {
  /// <summary>The current mouse state (touch position and the left button).</summary>
  internal MouseState Mouse { get; private set; } = new();

  /// <summary>Updates the state from one touch event.</summary>
  internal void OnTouch(MotionEvent e) {
    var position = new Vector2(e.GetX(), e.GetY());
    Mouse = e.ActionMasked switch {
      MotionEventActions.Down => Mouse.WithPosition(position).WithButton(MouseButton.Left, true),
      MotionEventActions.Move => Mouse.WithPosition(position),
      MotionEventActions.Up => Mouse.WithPosition(position).WithButton(MouseButton.Left, false),
      MotionEventActions.Cancel => Mouse.WithButton(MouseButton.Left, false),
      _ => Mouse
    };
  }
}
