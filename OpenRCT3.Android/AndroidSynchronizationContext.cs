// AndroidSynchronizationContext
//
// The original Game loop runs on its own thread while all OpenGL work is
// thread-affine to the Android UI thread. A SynchronizationContext backed by
// the main Looper lets GDK's ThreadAffine marshal render calls back there,
// which is what the desktop heads get from WinForms/AppKit for free.

using System;
using System.Threading;
using Android.OS;

namespace OpenRCT3.Android;

/// <summary>Marshals work onto the Android main thread.</summary>
public sealed class AndroidSynchronizationContext(Handler handler) : SynchronizationContext {
  public override void Post(SendOrPostCallback callback, object? state) =>
    handler.Post(() => callback(state));

  public override void Send(SendOrPostCallback callback, object? state) {
    if (Looper.MyLooper() == Looper.MainLooper) {
      callback(state);
      return;
    }
    using var done = new ManualResetEventSlim();
    Exception? error = null;
    handler.Post(() => {
      try {
        callback(state);
      } catch (Exception e) {
        error = e;
      } finally {
        done.Set();
      }
    });
    done.Wait();
    if (error != null) throw new AggregateException(error);
  }

  public override SynchronizationContext CreateCopy() => this;
}
