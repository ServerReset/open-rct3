// AndroidNativeWindow
//
// Exposes the EGL handles owned by AndroidGLSurface through Silk.NET's
// INativeWindow, which GDK's IWindow inherits.

using System;
using Silk.NET.Core.Contexts;

namespace OpenRCT3.Android;

/// <summary>Native EGL handles of the Android GL surface.</summary>
public sealed class AndroidNativeWindow(AndroidGLSurface gl) : INativeWindow {
  public NativeWindowFlags Kind => NativeWindowFlags.EGL;
  public (nint? Display, nint? Surface)? EGL => (gl.DisplayHandle, gl.SurfaceHandle);

  public (nint Window, nint Surface)? Android => null;
  public nint? Cocoa => null;
  public nint? DXHandle => null;
  public nint? Glfw => null;
  public nint? Sdl => null;
  public (nint Hwnd, nint HDC, nint HInstance)? Win32 => null;
  public nint? WinRT => null;
  public (nint Window, uint Framebuffer, uint Colorbuffer, uint ResolveFramebuffer)? UIKit => null;
  public (nint Display, nint Window)? Vivante => null;
  public (nint Display, nint Surface)? Wayland => null;
  public (nint Display, nuint Window)? X11 => null;
}
