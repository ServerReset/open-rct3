// AndroidGraphicsSurface
//
// GDK platform layer for Android: adapts the EGL/GLES window surface to
// OpenCobra.GDK.Platform.IGraphicsSurface so the engine can render through the
// same abstraction the Windows (WGL) and macOS heads use.

using System;
using OpenCobra.GDK.Numerics;
using OpenCobra.GDK.Platform;

namespace OpenRCT3.Android;

/// <summary>Surface settings for the Android EGL/OpenGL ES head.</summary>
public sealed class AndroidSurfaceSettings : ISurfaceSettings {
  public GraphicsAPI API => GraphicsAPI.OpenGL;

  public ISurfaceSettings Clone() => new AndroidSurfaceSettings();

  public override string ToString() => "Android EGL/OpenGL ES";
}

/// <summary>
/// Bridges <see cref="AndroidGLSurface"/> to GDK's platform abstraction.
/// </summary>
public sealed class AndroidGraphicsSurface(AndroidGLSurface gl) : IGraphicsSurface, IDisposable {
  public event SurfaceCreated? SurfaceCreated;
  public event SurfaceChanged? SurfaceChanged;

  public ISurfaceSettings Settings { get; } = new AndroidSurfaceSettings();
  public bool IsValid => gl.IsValid;
  public Size FrameBufferSize => new((uint)gl.Width, (uint)gl.Height);
  public float AspectRatio => gl.AspectRatio;

  /// <summary>Raises <see cref="SurfaceCreated"/> once a renderer is available.</summary>
  internal void NotifySurfaceCreated(IRenderer renderer) => SurfaceCreated?.Invoke(this, renderer);

  /// <summary>Raises <see cref="SurfaceChanged"/> after the EGL surface is resized.</summary>
  internal void NotifySurfaceChanged() => SurfaceChanged?.Invoke(this);

  public void Dispose() => gl.Dispose();
}
