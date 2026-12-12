// Park Guests
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;
using System.Collections.Generic;
using System.Linq;

namespace OpenRCT3.Simulation;

/// <summary>
/// One guest in the park.
/// </summary>
/// <param name="Id">Unique guest number.</param>
/// <param name="ArrivedAt">In-game minute the guest entered.</param>
/// <param name="StayMinutes">How long the guest stays, drawn around <see cref="ParkGuests.StayMinutes"/>.</param>
/// <param name="Spent">Money the guest has spent in the park.</param>
public sealed record ParkGuest(long Id, double ArrivedAt, double StayMinutes, long Spent = 0) {
  /// <summary>In-game minute the guest leaves.</summary>
  public double LeavesAt => ArrivedAt + StayMinutes;
}

/// <summary>
/// Moves the park's guest population: arrivals attracted by the park's rides, departures
/// after each guest's stay, per-guest spending, and the entrance fee each arriving guest pays.
/// </summary>
/// <remarks>
/// Guests are individual entities with a randomized stay; arrivals scale with the ride
/// count and the initial population from the park file is spread across the stay window.
/// </remarks>
public class ParkGuests(Park park, ParkClock clock, ParkEconomy economy) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>Average in-game minutes a guest stays.</summary>
  public const double StayMinutes = 120;
  /// <summary>In-game minutes between arrivals per ride.</summary>
  public const double MinutesPerArrivalPerRide = 30;

  private readonly List<ParkGuest> inPark = [];
  private double gameMinutes;
  private double arrivalCredit;
  private long nextId;
  private int nextSpender;
  private uint random = 0x9E3779B9;
  private bool seeded;
  private TimeSpan lastGameTime;

  /// <summary>Guests currently in the park.</summary>
  public IReadOnlyList<ParkGuest> Guests => inPark;
  /// <summary>Guests currently in the park.</summary>
  public int Count => inPark.Count;
  /// <summary>Guests that have entered since the park loaded.</summary>
  public long Arrivals { get; private set; }
  /// <summary>Guests that have left since the park loaded.</summary>
  public long Departures { get; private set; }
  /// <summary>Entrance fees collected since the park loaded.</summary>
  public long EntranceIncome { get; private set; }
  /// <summary>Money the guests in the park have spent since the park loaded.</summary>
  public long GuestSpending { get; private set; }
  /// <summary>Average planned stay of the guests in the park, in in-game minutes.</summary>
  public double AverageStay => inPark.Count == 0 ? 0 : inPark.Average(guest => guest.StayMinutes);
  /// <summary>Average money spent per guest in the park.</summary>
  public double AverageSpent => inPark.Count == 0 ? 0 : inPark.Average(guest => guest.Spent);

  // Deterministic xorshift so runs are reproducible.
  private double NextStay() {
    random ^= random << 13;
    random ^= random >> 17;
    random ^= random << 5;
    return StayMinutes * (0.5 + (random % 1000) / 1000.0);
  }

  private void Arrive() {
    inPark.Add(new ParkGuest(nextId++, gameMinutes, NextStay()));
    Arrivals++;
    if (park.EntranceFee <= 0) return;
    economy.Collect(park.EntranceFee);
    EntranceIncome += park.EntranceFee;
  }

  /// <summary>
  /// Charges <paramref name="amount"/> to the next guest in turn.
  /// </summary>
  /// <returns>False when the park has no guests.</returns>
  public bool TrySpend(long amount, out ParkGuest guest) {
    if (inPark.Count == 0) {
      guest = null!;
      return false;
    }
    var index = nextSpender++ % inPark.Count;
    guest = inPark[index] = inPark[index] with { Spent = inPark[index].Spent + amount };
    GuestSpending += amount;
    return true;
  }

  public override void Update(TimeSpan delta) {
    // Follow the park clock, so the clock's speed (and pausing) applies to the guests too.
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0) return;
    gameMinutes += minutes;

    if (!seeded) {
      seeded = true;
      // Spread the guests the park file starts with across the stay window.
      for (var i = 0; i < park.Guests; i++)
        inPark.Add(new ParkGuest(nextId++, gameMinutes - (StayMinutes * i / Math.Max(park.Guests, 1)), NextStay()));
    }

    arrivalCredit += minutes * park.Rides.Count / MinutesPerArrivalPerRide;
    while (arrivalCredit >= 1) {
      arrivalCredit -= 1;
      Arrive();
    }

    for (var i = inPark.Count - 1; i >= 0; i--) {
      if (inPark[i].LeavesAt > gameMinutes) continue;
      inPark.RemoveAt(i);
      Departures++;
    }
  }
}
