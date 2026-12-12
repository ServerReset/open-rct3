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
  // Per-ride counters, aligned with Park.Rides order.
  private readonly long[] rideRiders = new long[park.Rides.Count];
  private readonly long[] rideIncome = new long[park.Rides.Count];
  private readonly double[] brokenUntil = new double[park.Rides.Count];
  private readonly long[] rideBreakdowns = new long[park.Rides.Count];
  private double gameMinutes;
  private uint random = 0x2545F491;

  /// <summary>In-game minutes a ride stays broken after a breakdown.</summary>
  public const double RepairMinutes = 60;
  /// <summary>Riders served between breakdown rolls for a ride.</summary>
  public const long RidersPerBreakdownRoll = 100;
  /// <summary>Chance (in 1/1000) a roll breaks the ride.</summary>
  public const int BreakdownChancePerMille = 50;

  /// <summary>Ticket income collected since the park loaded.</summary>
  public long Income { get; private set; }
  /// <summary>Rides taken since the park loaded.</summary>
  public long Riders { get; private set; }

  /// <summary>Riders served and ticket income for one ride, by index into Park.Rides.</summary>
  public (long Riders, long Income) StatsFor(int rideIndex) =>
    rideIndex >= 0 && rideIndex < rideRiders.Length ? (rideRiders[rideIndex], rideIncome[rideIndex]) : (0, 0);

  /// <summary>Breakdowns a ride has had, by index into Park.Rides.</summary>
  public long BreakdownsFor(int rideIndex) =>
    rideIndex >= 0 && rideIndex < rideBreakdowns.Length ? rideBreakdowns[rideIndex] : 0;

  /// <summary>Whether a ride is broken down right now, by index into Park.Rides.</summary>
  public bool IsBroken(int rideIndex) =>
    rideIndex >= 0 && rideIndex < brokenUntil.Length && gameMinutes < brokenUntil[rideIndex];

  /// <summary>In-game minutes until a broken ride is repaired again.</summary>
  public double RepairRemaining(int rideIndex) =>
    IsBroken(rideIndex) ? brokenUntil[rideIndex] - gameMinutes : 0;

  // Deterministic xorshift so breakdowns are reproducible.
  private uint NextRandom() {
    random ^= random << 13;
    random ^= random >> 17;
    random ^= random << 5;
    return random;
  }

  public override void Update(TimeSpan delta) {
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0 || park.Rides.Count == 0) return;

    gameMinutes += minutes;
    riderCredit += minutes * guests.Count / MinutesPerGuestRide;
    while (riderCredit >= 1) {
      riderCredit -= 1;
      var rideIndex = nextRide % park.Rides.Count;
      var ride = park.Rides[rideIndex];
      nextRide++;
      // A broken ride serves nobody until it is repaired.
      if (gameMinutes < brokenUntil[rideIndex]) continue;
      Riders++;
      rideRiders[rideIndex]++;
      if (rideRiders[rideIndex] % RidersPerBreakdownRoll == 0 &&
          NextRandom() % 1000 < BreakdownChancePerMille) {
        brokenUntil[rideIndex] = gameMinutes + RepairMinutes;
        rideBreakdowns[rideIndex]++;
      }
      var income = (long)ride.TicketPrice;
      if (income <= 0) continue;
      // Only guests in the park can pay; the ride income is their spending.
      if (!guests.TrySpend(income, out _)) continue;
      economy.Collect(income);
      Income += income;
      rideIncome[rideIndex] += income;
    }
  }
}
