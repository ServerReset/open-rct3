// Park Clock
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Advances the park's in-game calendar from real elapsed time.
/// </summary>
/// <remarks>
/// Added to a <see cref="World"/>'s systems so the game loop schedules it via
/// <see cref="Scheduler.Execute"/>.
/// </remarks>
public class ParkClock : OpenCobra.GDK.Game.System {
  /// <summary>Real seconds per in-game minute at normal speed.</summary>
  public const double SecondsPerGameMinute = 1.0;

  /// <summary>In-game date and time the park opens at.</summary>
  public static readonly DateTime Epoch = new(2004, 3, 1, 8, 0, 0);

  /// <summary>Speed multiplier; 1 is normal speed, 0 pauses the clock.</summary>
  public double Speed { get; set; } = 1;

  /// <summary>In-game time elapsed since <see cref="Epoch"/>.</summary>
  public TimeSpan GameTime { get; private set; }

  /// <summary>The current in-game date and time.</summary>
  public DateTime Now => epoch + GameTime;

  /// <summary>Number of updates applied to the clock.</summary>
  public long Ticks { get; private set; }

  private readonly DateTime epoch;

  /// <param name="start">In-game date and time to start from; defaults to <see cref="Epoch"/>.</param>
  public ParkClock(DateTime? start = null) : base(PipelinePhase.Update) => epoch = start ?? Epoch;

  public override void Update(TimeSpan delta) {
    var gameMinutes = delta.TotalSeconds * Speed / SecondsPerGameMinute;
    GameTime += TimeSpan.FromMinutes(gameMinutes);
    Ticks++;
  }
}
