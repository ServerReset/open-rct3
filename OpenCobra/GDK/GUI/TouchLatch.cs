// Touch Latch
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

namespace OpenCobra.GDK.GUI;

/// <summary>
/// Turns touch transitions into a press that lasts at least one rendered frame.
/// </summary>
/// <remarks>
/// The GUI samples input once per frame, so a quick tap whose down and up both
/// happen between two frames would never be seen as a click. The latch holds the
/// press until a frame has rendered it, then releases it.
/// </remarks>
public sealed class TouchLatch {
  private bool pressed;
  private bool releasePending;
  private bool pressSeen;

  /// <summary>Whether the button is held, or held back for one more frame.</summary>
  public bool IsPressed => pressed;

  /// <summary>
  /// Applies a touch transition. Returns true when it starts a new press, which
  /// the caller reports as a button-down event.
  /// </summary>
  public bool OnTouch(bool down) {
    if (down) {
      releasePending = false;
      if (pressed) return false;
      pressed = true;
      return true;
    }
    if (pressed) releasePending = true;
    return false;
  }

  /// <summary>
  /// Advances one rendered frame. Returns true when a pending release is due,
  /// which the caller reports as a button-up event.
  /// </summary>
  public bool OnFrame() {
    if (!pressed) return false;
    if (!pressSeen) {
      pressSeen = true;
      return false;
    }
    if (!releasePending) return false;
    releasePending = false;
    pressSeen = false;
    pressed = false;
    return true;
  }
}
