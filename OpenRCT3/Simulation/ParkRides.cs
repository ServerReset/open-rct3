// Park Rides
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Operates the park's rides: each in-game minute every ride serves riders from the guest
/// population and collects their ticket price.
/// </summary>
/// <remarks>
/// A simplified model: a fixed number of riders per ride per minute, capped by the guest
/// count, each paying the ride's own ticket price.
/// </remarks>
public class ParkRides(Park park, ParkClock clock, ParkGuests guests, ParkEconomy economy)
  : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>Riders one ride serves per in-game minute.</summary>
  public const int RidersPerRidePerMinute = 40;

  private TimeSpan lastGameTime;
  private double minuteCredit;

  /// <summary>Ticket income collected since the park loaded.</summary>
  public long Income { get; private set; }
  /// <summary>Riders served since the park loaded.</summary>
  public long Riders { get; private set; }

  public override void Update(TimeSpan delta) {
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0 || park.Rides.Count == 0) return;

    minuteCredit += minutes;
    while (minuteCredit >= 1) {
      minuteCredit -= 1;
      foreach (var ride in park.Rides) {
        var riders = Math.Min(guests.Count, RidersPerRidePerMinute);
        Riders += riders;
        var income = (long)riders * ride.TicketPrice;
        if (income <= 0) continue;
        economy.Collect(income);
        Income += income;
      }
    }
  }
}
