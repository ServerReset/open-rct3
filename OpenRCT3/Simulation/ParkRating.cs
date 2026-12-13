// Park Rating
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Tracks the park's reputation on the 0-1000 scale the game shows.
/// </summary>
/// <remarks>
/// A first aggregate model: the target rating rewards the number of rides and penalises
/// crowding beyond what the rides can serve, and the rating drifts toward it over in-game
/// time. It does not yet use guest happiness, litter or ride reliability.
/// </remarks>
public class ParkRating(Park park, ParkGuests guests, ParkClock clock) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  private TimeSpan lastGameTime;
  private long lastUnhappyDepartures;
  private double unhappyPenalty;

  /// <summary>The current rating, 0-1000.</summary>
  public float Rating { get; private set; } = 500;
  /// <summary>The rating the model is drifting toward.</summary>
  public float Target { get; private set; } = 500;

  public override void Update(TimeSpan delta) {
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0) return;

    // Guests who left unhappy drag the rating down; the penalty fades over an hour.
    var unhappy = guests.UnhappyDepartures - lastUnhappyDepartures;
    lastUnhappyDepartures = guests.UnhappyDepartures;
    unhappyPenalty = unhappyPenalty * Math.Exp(-minutes / 60.0) + unhappy * 20;

    var capacity = park.Rides.Count * 20;
    var crowding = Math.Max(0, guests.Count - capacity);
    Target = Math.Clamp(500 + (park.Rides.Count * 15) - (crowding * 2) - (float)unhappyPenalty, 0, 1000);
    // Drift toward the target: about half the gap closes every in-game hour.
    var blend = 1 - Math.Exp(-minutes / 60.0);
    Rating += (Target - Rating) * (float)blend;
  }
}
