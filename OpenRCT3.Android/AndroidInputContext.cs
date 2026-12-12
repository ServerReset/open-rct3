// AndroidInputContext
//
// Android input context built on the original OpenRCT3 InputContext base:
// touch events arrive from the activity through AndroidMouse, which is
// registered as the context's mouse device.

using OpenRCT3.Platforms.Input;

namespace OpenRCT3.Android;

/// <summary>Input context exposing the touch-backed mouse.</summary>
public sealed class AndroidInputContext : InputContext {
  public AndroidMouse Mouse { get; }

  public AndroidInputContext(nint handle, AndroidMouse mouse) : base(handle) {
    Mouse = mouse;
    mice.Add(mouse);
  }
}
