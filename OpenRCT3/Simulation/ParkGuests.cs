// Park Guests
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Moves the park's guest population: arrivals attracted by the park's rides, departures
/// after a stay, and the entrance fee each arriving guest pays.
/// </summary>
/// <remarks>
/// A simplified model: the park file gives only a guest count, so each guest is tracked as
/// an arrival time. Arrivals scale with the number of rides, guests stay a fixed time, and
/// the initial population is spread across the stay window so departures begin immediately.
/// </remarks>
public class ParkGuests(Park park, ParkClock clock, ParkEconomy economy) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>In-game minutes a guest stays in the park.</summary>
  public const double StayMinutes = 120;
  /// <summary>In-game minutes between arrivals per ride.</summary>
  public const double MinutesPerArrivalPerRide = 30;

  private readonly Queue<double> stays = [];
  private double gameMinutes;
  private double arrivalCredit;
  private TimeSpan lastGameTime;

  /// <summary>Guests currently in the park.</summary>
  public int Count { get; private set; } = park.Guests;
  /// <summary>Guests that have entered since the park loaded.</summary>
  public long Arrivals { get; private set; }
  /// <summary>Guests that have left since the park loaded.</summary>
  public long Departures { get; private set; }
  /// <summary>Entrance fees collected since the park loaded.</summary>
  public long EntranceIncome { get; private set; }

  public override void Update(TimeSpan delta) {
    // Follow the park clock, so the clock's speed (and pausing) applies to the guests too.
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0) return;
    gameMinutes += minutes;

    // Spread the guests the park file starts with across the stay window.
    if (arrivalCredit == 0 && Arrivals == 0 && stays.Count == 0) {
      for (var i = 0; i < park.Guests; i++)
        stays.Enqueue(gameMinutes - (StayMinutes * i / Math.Max(park.Guests, 1)));
    }

    arrivalCredit += minutes * park.Rides.Count / MinutesPerArrivalPerRide;
    while (arrivalCredit >= 1) {
      arrivalCredit -= 1;
      stays.Enqueue(gameMinutes);
      Count++;
      Arrivals++;
      if (park.EntranceFee > 0) {
        economy.Collect(park.EntranceFee);
        EntranceIncome += park.EntranceFee;
      }
    }

    while (stays.Count > 0 && gameMinutes - stays.Peek() >= StayMinutes) {
      stays.Dequeue();
      Count--;
      Departures++;
    }
  }
}
