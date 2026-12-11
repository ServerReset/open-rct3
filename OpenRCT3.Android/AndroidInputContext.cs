// AndroidInputContext
//
// Minimal Silk.NET input context for Android: touch events are delivered by the
// activity's OnTouchEvent, so this only satisfies GDK's IInputPlatform contract.

using System;
using System.Collections.Generic;
using Silk.NET.Input;

namespace OpenRCT3.Android;

/// <summary>Input context with no Silk-managed devices.</summary>
public sealed class AndroidInputContext(nint handle) : IInputContext {
  public nint Handle { get; } = handle;
  public IReadOnlyList<IGamepad> Gamepads { get; } = [];
  public IReadOnlyList<IJoystick> Joysticks { get; } = [];
  public IReadOnlyList<IKeyboard> Keyboards { get; } = [];
  public IReadOnlyList<IMouse> Mice { get; } = [];
  public IReadOnlyList<IInputDevice> OtherDevices { get; } = [];

  public event Action<IInputDevice, bool>? ConnectionChanged;

  public void Dispose() => ConnectionChanged = null;
}
