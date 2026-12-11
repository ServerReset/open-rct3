// AndroidGLSurface
//
// EGL + OpenGL ES window surface for the Android platform head. Mirrors the role of
// OpenRCT3/OpenGL/GLContext.windows.cs: owns the native GL context lifecycle, exposes
// the current surface size and lets GDK load GL entry points through a custom resolver.

using System;
using System.IO;
using System.Runtime.InteropServices;
using Android.Runtime;
using global::Android.Views;
using Silk.NET.OpenGL;

namespace OpenRCT3.Android;

/// <summary>
/// Owns an EGL display/config/context/window-surface triple bound to an Android
/// <see cref="Surface"/>, and loads OpenGL ES function pointers for Silk.NET.
/// </summary>
public sealed class AndroidGLSurface : IDisposable {
  private const string EGL = "libEGL.so";
  private const string GLES = "libGLESv2.so";
  private const string Android = "libandroid.so";

  private const int EGL_SURFACE_TYPE = 0x3033, EGL_WINDOW_BIT = 0x0004;
  private const int EGL_RENDERABLE_TYPE = 0x3040, EGL_OPENGL_ES2_BIT = 0x0004;
  private const int EGL_RED_SIZE = 0x3024, EGL_GREEN_SIZE = 0x3023;
  private const int EGL_BLUE_SIZE = 0x3022, EGL_ALPHA_SIZE = 0x3021;
  private const int EGL_DEPTH_SIZE = 0x3025, EGL_STENCIL_SIZE = 0x3026;
  private const int EGL_NONE = 0x3038;
  private const int EGL_CONTEXT_CLIENT_VERSION = 0x3098;
  private const int EGL_WIDTH = 0x3057, EGL_HEIGHT = 0x3056;

  [DllImport(EGL)] private static extern nint eglGetDisplay(nint nativeDisplay);
  [DllImport(EGL)] private static extern bool eglInitialize(nint display, out int major, out int minor);
  [DllImport(EGL)] private static extern bool eglChooseConfig(nint display, int[] attribs, nint[] configs, int configSize, out int numConfig);
  [DllImport(EGL)] private static extern nint eglCreateContext(nint display, nint config, nint shareContext, int[] attribs);
  [DllImport(EGL)] private static extern nint eglCreateWindowSurface(nint display, nint config, nint nativeWindow, nint attribs);
  [DllImport(EGL)] private static extern bool eglMakeCurrent(nint display, nint draw, nint read, nint context);
  [DllImport(EGL)] private static extern bool eglSwapBuffers(nint display, nint surface);
  [DllImport(EGL)] private static extern bool eglQuerySurface(nint display, nint surface, int attribute, out int value);
  [DllImport(EGL)] private static extern nint eglGetProcAddress(string procname);
  [DllImport(EGL)] private static extern bool eglDestroySurface(nint display, nint surface);
  [DllImport(EGL)] private static extern bool eglDestroyContext(nint display, nint context);
  [DllImport(EGL)] private static extern bool eglTerminate(nint display);
  [DllImport(Android)] private static extern nint ANativeWindow_fromSurface(nint env, nint surface);

  private readonly nint window;
  private nint display, surface, context;

  /// <summary>The Silk.NET GL entry points, resolved against GLESv2.</summary>
  public GL GL { get; }

  public bool IsValid => context != nint.Zero;
  public int Width { get; private set; }
  public int Height { get; private set; }
  public float AspectRatio => Height == 0 ? 1f : (float)Width / Height;

  public AndroidGLSurface(global::Android.Views.Surface androidSurface) {
    var env = JniEnvironment.EnvironmentPointer;
    window = ANativeWindow_fromSurface(env, androidSurface.Handle);
    if (window == nint.Zero) throw new InvalidOperationException("Could not get ANativeWindow from Surface.");

    display = eglGetDisplay(nint.Zero);
    if (display == nint.Zero || !eglInitialize(display, out _, out _))
      throw new InvalidOperationException("Could not initialize EGL display.");

    int[] attribs = [
      EGL_RENDERABLE_TYPE, EGL_OPENGL_ES2_BIT,
      EGL_SURFACE_TYPE, EGL_WINDOW_BIT,
      EGL_RED_SIZE, 8, EGL_GREEN_SIZE, 8, EGL_BLUE_SIZE, 8, EGL_ALPHA_SIZE, 8,
      EGL_DEPTH_SIZE, 24, EGL_STENCIL_SIZE, 8,
      EGL_NONE
    ];
    if (!eglChooseConfig(display, attribs, new nint[1], 1, out var numConfig) || numConfig == 0)
      throw new InvalidOperationException("Could not choose an EGL config.");

    var configs = new nint[1];
    eglChooseConfig(display, attribs, configs, 1, out _);

    surface = eglCreateWindowSurface(display, configs[0], window, nint.Zero);
    if (surface == nint.Zero) throw new InvalidOperationException("Could not create EGL window surface.");

    context = eglCreateContext(display, configs[0], nint.Zero, [EGL_CONTEXT_CLIENT_VERSION, 2, EGL_NONE]);
    if (context == nint.Zero) throw new InvalidOperationException("Could not create EGL context.");
    if (!eglMakeCurrent(display, surface, surface, context))
      throw new InvalidOperationException("Could not make the EGL context current.");

    eglQuerySurface(display, surface, EGL_WIDTH, out var w);
    eglQuerySurface(display, surface, EGL_HEIGHT, out var h);
    Width = w;
    Height = h;

    GL = GL.GetApi(Resolve);
  }

  /// <summary>Resolves a GL function through GLESv2, falling back to EGL's proc lookup.</summary>
  private static nint Resolve(string name) {
    var lib = NativeLibrary.Open(GLES);
    if (NativeLibrary.TryGetExport(lib, name, out var addr)) return addr;
    return eglGetProcAddress(name);
  }

  public void SwapBuffers() => eglSwapBuffers(display, surface);

  public void Dispose() {
    if (context != nint.Zero) {
      eglMakeCurrent(display, nint.Zero, nint.Zero, nint.Zero);
      eglDestroyContext(display, context);
      context = nint.Zero;
    }
    if (surface != nint.Zero) {
      eglDestroySurface(display, surface);
      surface = nint.Zero;
    }
    if (display != nint.Zero) {
      eglTerminate(display);
      display = nint.Zero;
    }
  }
}
