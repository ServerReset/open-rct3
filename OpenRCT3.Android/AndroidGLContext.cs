// AndroidGLContext
//
// Adapts the EGL context owned by AndroidGLSurface to Silk.NET's IGLContext so
// GDK's IWindow contract is satisfied on Android.

using System;
using Silk.NET.Core.Contexts;

namespace OpenRCT3.Android;

/// <summary>Silk.NET GL context view over <see cref="AndroidGLSurface"/>.</summary>
public sealed class AndroidGLContext(AndroidGLSurface gl) : IGLContext {
  public nint Handle => gl.ContextHandle;
  // The EGL context is made current on the UI thread when the surface is created.
  public bool IsCurrent => gl.IsValid;
  public IGLContextSource Source => null!;

  public void Clear() { }
  public void MakeCurrent() { }
  private int swaps;

  public void SwapBuffers() {
    gl.SwapBuffers();
    // Visible in logcat as evidence that the hosted game's render path runs.
    if (++swaps % 120 == 0)
      global::Android.Util.Log.Info("OpenRCT3", $"host frame {swaps} swapped");
  }
  public void SwapInterval(int interval) { }

  public nint GetProcAddress(string proc, int? slot = null) => gl.GetProcAddress(proc);

  public bool TryGetProcAddress(string proc, out nint addr, int? slot = null) {
    addr = gl.GetProcAddress(proc);
    return addr != nint.Zero;
  }

  public void Dispose() { }
}
