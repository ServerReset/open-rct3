using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Android.App;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using OpenCobra.OVL;
using OpenCobra.OVL.Files;
using Silk.NET.OpenGL;

namespace OpenRCT3.Android;

[Activity(Label = "OpenRCT3", MainLauncher = true, Theme = "@android:style/Theme.Material.NoActionBar")]
public class MainActivity : Activity, ISurfaceHolderCallback {
  private SurfaceView? view;
  private TextView? overlay;
  private AndroidGLSurface? gl;
  private AndroidGraphicsSurface? gdkSurface;
  private int frames;
  private Handler? loop;
  private float touchX, touchY;

  protected override void OnCreate(Bundle? savedInstanceState) {
    base.OnCreate(savedInstanceState);

    overlay = new TextView(this) { TextSize = 14 };
    overlay.SetTextColor(Color.White);
    view = new SurfaceView(this);
    view.Holder!.AddCallback(this);

    var root = new FrameLayout(this);
    root.AddView(view, new FrameLayout.LayoutParams(
      FrameLayout.LayoutParams.MatchParent, FrameLayout.LayoutParams.MatchParent));
    root.AddView(overlay, new FrameLayout.LayoutParams(
      FrameLayout.LayoutParams.WrapContent, FrameLayout.LayoutParams.WrapContent));
    SetContentView(root);

    var summary = DescribeOvl();
    overlay.Text = summary;
    global::Android.Util.Log.Info("OpenRCT3", summary.Replace('\n', ' '));
  }

  // Runs the OVL + texture decode pipeline on the packaged fixture.
  private string DescribeOvl() {
    try {
      var target = System.IO.Path.Combine(CacheDir!.AbsolutePath, "SkyBeam.common.ovl");
      using (var input = Assets!.Open("SkyBeam.common.ovl"))
      using (var output = File.Create(target))
        input.CopyTo(output);

      using var ovl = Ovl.Load(target);
      var textures = Textures.Extract(ovl);
      foreach (var tex in textures) tex.Dispose();

      return $"OpenCobra on Android\n{ovl.Count} resources parsed\n" +
             $"{textures.Count} textures decoded";
    } catch (Exception e) {
      return $"OVL parse failed:\n{e.Message}";
    }
  }

  public void SurfaceCreated(ISurfaceHolder holder) {
    try {
      gl = new AndroidGLSurface(holder.Surface!);
      var glApi = gl.GL;
      glApi.ClearColor(0.10f, 0.16f, 0.24f, 1f);
      glApi.Clear(ClearBufferMask.ColorBufferBit);
      gl.SwapBuffers();
      var info = $"GLES surface {gl.Width}x{gl.Height} ({gl.AspectRatio:F2}:1)";
      overlay!.Text += "\n" + info;
      global::Android.Util.Log.Info("OpenRCT3", info);
      gdkSurface = new AndroidGraphicsSurface(gl);
      gl.InitQuad();
      StartFrameLoop();
      global::Android.Util.Log.Info("OpenRCT3",
        $"GDK surface: valid={gdkSurface.IsValid} " +
        $"{gdkSurface.FrameBufferSize.Width}x{gdkSurface.FrameBufferSize.Height} " +
        $"aspect={gdkSurface.AspectRatio:F2} api={gdkSurface.Settings.API}");
    } catch (Exception e) {
      overlay!.Text += $"\nGL failed: {e.Message}";
      global::Android.Util.Log.Error("OpenRCT3", "GL failed: " + e);
    }
  }

  // The EGL context is current on the UI thread, so the frame loop must also run there.
  private void StartFrameLoop() {
    loop = new Handler(Looper.MainLooper!);
    void Tick() {
      if (gl == null) return;
      // Touch position tints the clear color (red follows x, green follows y) so the
      // input mapping is visible on screen as well as in logcat.
      gl.GL.ClearColor(0.10f, 0.16f, 0.24f, 1f);
      gl.GL.Clear(ClearBufferMask.ColorBufferBit);
      gl.RenderQuad();
      gl.SwapBuffers();
      frames++;
      if (frames % 120 == 0)
        global::Android.Util.Log.Info("OpenRCT3", $"frame {frames} swapped");
      loop!.PostDelayed(Tick, 16);
    }
    loop.PostDelayed(Tick, 16);
  }

  public override bool OnTouchEvent(MotionEvent? e) {
    if (e == null) return base.OnTouchEvent(e);
    switch (e.ActionMasked) {
      case MotionEventActions.Down:
      case MotionEventActions.Move:
      case MotionEventActions.Up:
        if (gl is { Width: > 0, Height: > 0 }) {
          touchX = e.GetX() / gl.Width;
          touchY = e.GetY() / gl.Height;
          global::Android.Util.Log.Info("OpenRCT3",
            $"touch {e.ActionMasked} at {e.GetX():F0},{e.GetY():F0} -> {touchX:F3},{touchY:F3}");
        }
        break;
    }
    return true;
  }

  public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height) { }
  public void SurfaceDestroyed(ISurfaceHolder holder) { loop?.RemoveCallbacksAndMessages(null); loop = null; gdkSurface?.Dispose(); gdkSurface = null; gl = null; }
}
