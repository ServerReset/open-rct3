// AndroidInputContext
//
// Minimal Silk.NET input context for Android: touch events are delivered by the
// activity into AndroidMouse, so this only needs to expose that one device.

using System;
using System.Collections.Generic;
using Silk.NET.Input;

namespace OpenRCT3.Android;

/// <summary>Input context exposing the touch-backed mouse.</summary>
public sealed class AndroidInputContext(nint handle, AndroidMouse mouse) : IInputContext {
  public nint Handle { get; } = handle;
  public AndroidMouse Mouse { get; } = mouse;
  public IReadOnlyList<IGamepad> Gamepads { get; } = [];
  public IReadOnlyList<IJoystick> Joysticks { get; } = [];
  public IReadOnlyList<IKeyboard> Keyboards { get; } = [];
  public IReadOnlyList<IMouse> Mice { get; } = [mouse];
  public IReadOnlyList<IInputDevice> OtherDevices { get; } = [];

  public event Action<IInputDevice, bool>? ConnectionChanged;

  public void Dispose() {
    ConnectionChanged = null;
    Mouse.Dispose();
  }
}
