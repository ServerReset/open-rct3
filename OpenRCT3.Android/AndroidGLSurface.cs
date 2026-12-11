// AndroidGLSurface
//
// EGL + OpenGL ES window surface for the Android platform head. Mirrors the role of
// OpenRCT3/OpenGL/GLContext.windows.cs: owns the native GL context lifecycle, exposes
// the current surface size and lets GDK load GL entry points through a custom resolver.

using System;
using System.IO;
using System.Runtime.InteropServices;
using Java.Interop;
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
  private const int EGL_OPENGL_ES3_BIT = 0x0040;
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
  public int ClientVersion { get; private set; }
  public int Width { get; private set; }
  public int Height { get; private set; }
  public float AspectRatio => Height == 0 ? 1f : (float)Width / Height;

  /// <summary>The EGL display handle.</summary>
  public nint DisplayHandle => display;
  /// <summary>The EGL context handle.</summary>
  public nint ContextHandle => context;
  /// <summary>The EGL window surface handle.</summary>
  public nint SurfaceHandle => surface;
  /// <summary>Resolves a GL entry point through GLESv2, falling back to EGL.</summary>
  public nint GetProcAddress(string name) => Resolve(name);

  public AndroidGLSurface(global::Android.Views.Surface androidSurface) {
    var env = JniEnvironment.EnvironmentPointer;
    window = ANativeWindow_fromSurface(env, androidSurface.Handle);
    if (window == nint.Zero) throw new InvalidOperationException("Could not get ANativeWindow from Surface.");

    display = eglGetDisplay(nint.Zero);
    if (display == nint.Zero || !eglInitialize(display, out _, out _))
      throw new InvalidOperationException("Could not initialize EGL display.");

    // Prefer an OpenGL ES 3 config: the GDK mesh path uses vertex array objects and
    // 32-bit indices, both core in ES 3. Fall back to ES 2 for older devices.
    var clientVersion = 3;
    int[] attribs = [
      EGL_RENDERABLE_TYPE, EGL_OPENGL_ES3_BIT,
      EGL_SURFACE_TYPE, EGL_WINDOW_BIT,
      EGL_RED_SIZE, 8, EGL_GREEN_SIZE, 8, EGL_BLUE_SIZE, 8, EGL_ALPHA_SIZE, 8,
      EGL_DEPTH_SIZE, 24, EGL_STENCIL_SIZE, 8,
      EGL_NONE
    ];
    var configs = new nint[1];
    if (!eglChooseConfig(display, attribs, configs, 1, out var numConfig) || numConfig == 0) {
      clientVersion = 2;
      attribs[1] = EGL_OPENGL_ES2_BIT;
      if (!eglChooseConfig(display, attribs, configs, 1, out numConfig) || numConfig == 0)
        throw new InvalidOperationException("Could not choose an EGL config.");
    }
    ClientVersion = clientVersion;

    surface = eglCreateWindowSurface(display, configs[0], window, nint.Zero);
    if (surface == nint.Zero) throw new InvalidOperationException("Could not create EGL window surface.");

    context = eglCreateContext(display, configs[0], nint.Zero, [EGL_CONTEXT_CLIENT_VERSION, clientVersion, EGL_NONE]);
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
  private static nint Resolve(string name) {    var lib = NativeLibrary.Load(GLES);
    if (NativeLibrary.TryGetExport(lib, name, out var addr)) return addr;
    return eglGetProcAddress(name);
  }

  private uint program;
  private uint vbo;

  /// <summary>
  /// Compiles a minimal GLES2 program that draws a fullscreen UV-gradient triangle.
  /// This is the seed of the GDK render pipeline on Android: once it works, the
  /// fragment stage is swapped for GDK's texture/material shaders.
  /// </summary>
  public void InitQuad() {
    const string vertex = """
attribute vec2 pos;
varying vec2 uv;
void main() { uv = pos * 0.5 + 0.5; gl_Position = vec4(pos, 0.0, 1.0); }
""";
    const string fragment = """
precision mediump float;
varying vec2 uv;
void main() { gl_FragColor = vec4(uv.x, uv.y, 0.5, 1.0); }
""";

    uint Compile(ShaderType type, string source) {
      var shader = GL.CreateShader(type);
      GL.ShaderSource(shader, source);
      GL.CompileShader(shader);
      GL.GetShader(shader, ShaderParameterName.CompileStatus, out var status);
      if (status == 0)
        throw new InvalidOperationException($"Shader compile failed: {GL.GetShaderInfoLog(shader)}");
      return shader;
    }

    var vs = Compile(ShaderType.VertexShader, vertex);
    var fs = Compile(ShaderType.FragmentShader, fragment);
    program = GL.CreateProgram();
    GL.AttachShader(program, vs);
    GL.AttachShader(program, fs);
    GL.LinkProgram(program);
    GL.GetProgram(program, ProgramPropertyARB.LinkStatus, out var linked);
    if (linked == 0)
      throw new InvalidOperationException($"Program link failed: {GL.GetProgramInfoLog(program)}");
    GL.DeleteShader(vs);
    GL.DeleteShader(fs);

    // Fullscreen triangle in clip space.
    float[] verts = [-1f, -1f, 3f, -1f, -1f, 3f];
    vbo = GL.GenBuffer();
    GL.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
    unsafe {
      fixed (float* data = verts)
        GL.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(verts.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);
    }
  }

  public unsafe void RenderQuad() {
    GL.UseProgram(program);
    GL.BindBuffer(BufferTargetARB.ArrayBuffer, vbo);
    var loc = GL.GetAttribLocation(program, "pos");
    GL.EnableVertexAttribArray((uint)loc);
    GL.VertexAttribPointer((uint)loc, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), (void*)0);
    GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
  }

  /// <summary>Re-reads the EGL surface dimensions after a resize.</summary>
  public void UpdateSize() {
    if (surface == nint.Zero) return;
    eglQuerySurface(display, surface, EGL_WIDTH, out var w);
    eglQuerySurface(display, surface, EGL_HEIGHT, out var h);
    Width = w;
    Height = h;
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
