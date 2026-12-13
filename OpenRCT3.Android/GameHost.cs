// GameHost
//
// Runs the original OpenRCT3.Game on the Android activity. The game loop
// executes on its own thread; GDK render calls marshal back to the UI thread
// through the Looper-backed SynchronizationContext installed by the activity.

using System;
using System.Threading;

namespace OpenRCT3.Android;

/// <summary>Owns the original game instance and its loop thread.</summary>
public sealed class GameHost : IDisposable {
  private readonly OpenRCT3.Game game;
  private readonly Thread thread;

  public GameHost() {
    game = new OpenRCT3.Game();
    thread = new Thread(game.Run) { IsBackground = true, Name = "OpenRCT3 Game" };
  }

  /// <summary>The hosted game.</summary>
  public OpenRCT3.Game Game => game;

  public void Start() => thread.Start();

  public void Stop() {
    game.Quit();
    if (thread.IsAlive) thread.Join(TimeSpan.FromSeconds(2));
  }

  public void Dispose() {
    Stop();
    game.Dispose();
  }
}
