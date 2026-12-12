// Game Loop
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

namespace OpenCobra.GDK.Game;

/// <summary>
/// Drives a <see cref="World"/>'s systems once per frame.
/// </summary>
/// <remarks>
/// Platform hosts own the frame source (a window event loop, an Android handler, a fixed
/// timer) and call <see cref="Tick"/> with the elapsed time; the loop schedules the world's
/// systems and raises <see cref="Updated"/> for host-side work such as rendering.
/// </remarks>
public sealed class GameLoop(World world) {
  /// <summary>The world whose systems this loop schedules.</summary>
  public World World { get; } = world;

  /// <summary>Whether the loop is running; set by <see cref="Start"/> and <see cref="Stop"/>.</summary>
  public bool IsRunning { get; private set; }

  /// <summary>Time covered by the last <see cref="Tick"/>.</summary>
  public TimeSpan LastDelta { get; private set; }

  /// <summary>Number of ticks since the loop started.</summary>
  public long Ticks { get; private set; }

  /// <summary>Raised after the systems ran, for host-side frame work.</summary>
  public event Action<TimeSpan>? Updated;

  public void Start() => IsRunning = true;
  public void Stop() => IsRunning = false;

  /// <summary>
  /// Runs one frame: schedules every world system with <paramref name="delta"/> and raises
  /// <see cref="Updated"/>.
  /// </summary>
  /// <param name="delta">Time since the previous tick.</param>
  public void Tick(TimeSpan delta) {
    if (!IsRunning) return;
    LastDelta = delta;
    Ticks++;
    Scheduler.Execute(World.Systems, delta);
    Updated?.Invoke(delta);
  }
}
