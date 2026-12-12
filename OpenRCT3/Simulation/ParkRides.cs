// Park Rides
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Operates the park's rides: guests take rides over time, paying each ride's ticket price.
/// </summary>
/// <remarks>
/// A simplified aggregate model: on average a guest takes one ride every
/// <see cref="MinutesPerGuestRide"/> in-game minutes, spread round-robin across the park's
/// rides so each ride's own ticket price applies.
/// </remarks>
public class ParkRides(Park park, ParkClock clock, ParkGuests guests, ParkEconomy economy)
  : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>In-game minutes between one guest's rides.</summary>
  public const double MinutesPerGuestRide = 120;

  private TimeSpan lastGameTime;
  private double riderCredit;
  private int nextRide;

  /// <summary>Ticket income collected since the park loaded.</summary>
  public long Income { get; private set; }
  /// <summary>Rides taken since the park loaded.</summary>
  public long Riders { get; private set; }

  public override void Update(TimeSpan delta) {
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0 || park.Rides.Count == 0) return;

    riderCredit += minutes * guests.Count / MinutesPerGuestRide;
    while (riderCredit >= 1) {
      riderCredit -= 1;
      var ride = park.Rides[nextRide % park.Rides.Count];
      nextRide++;
      Riders++;
      var income = (long)ride.TicketPrice;
      if (income <= 0) continue;
      // Only guests in the park can pay; the ride income is their spending.
      if (!guests.TrySpend(income, out _)) continue;
      economy.Collect(income);
      Income += income;
    }
  }
}
