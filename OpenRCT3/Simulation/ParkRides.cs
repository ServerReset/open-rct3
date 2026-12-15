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
/// A simplified aggregate model: guests board rides over time, spread round-robin across the
/// park's rides so each ride's own ticket price applies.
/// </remarks>
public class ParkRides : OpenCobra.GDK.Game.System {
  private readonly Park park;
  private readonly ParkClock clock;
  private readonly ParkGuests guests;
  private readonly ParkEconomy economy;

  private TimeSpan lastGameTime;
  // Per-ride counters, aligned with Park.Rides order.
  private long[] rideRiders;
  private long[] rideIncome;
  private double[] brokenUntil;
  private double[] downMinutes;
  private long[] rideBreakdowns;
  private double gameMinutes;
  private double totalMinutes;
  private uint random = 0x2545F491;

  public ParkRides(Park park, ParkClock clock, ParkGuests guests, ParkEconomy economy)
    : base(PipelinePhase.Update) {
    this.park = park;
    this.clock = clock;
    this.guests = guests;
    this.economy = economy;
    rideRiders = new long[park.Rides.Count];
    rideIncome = new long[park.Rides.Count];
    brokenUntil = new double[park.Rides.Count];
    downMinutes = new double[park.Rides.Count];
    rideBreakdowns = new long[park.Rides.Count];
    // Nothing has been inspected yet.
    inspectedAt = new double[park.Rides.Count];
    Array.Fill(inspectedAt, double.NegativeInfinity);
    // Rides the archive stored as down start out broken for one repair period.
    for (var i = 0; i < park.Rides.Count; i++)
      if (park.Rides[i].ArchiveState != 0) brokenUntil[i] = RepairMinutes;
    // Guests board rides when they reach them; that is what fills the rides.
    guests.RideBoarded += OnBoarded;
  }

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

  /// <summary>Ride indexes that are broken down right now.</summary>
  public IReadOnlyList<int> BrokenRides {
    get {
      var broken = new List<int>();
      for (var i = 0; i < brokenUntil.Length; i++)
        if (IsBroken(i)) broken.Add(i);
      return broken;
    }
  }

  /// <summary>
  /// Repairs a broken ride at once, as a mechanic would.
  /// </summary>
  /// <returns>False when the ride was not broken.</returns>
  public bool Repair(int rideIndex) {
    if (!IsBroken(rideIndex)) return false;
    brokenUntil[rideIndex] = 0;
    Repairs++;
    RideRepaired?.Invoke(rideIndex);
    return true;
  }

  /// <summary>Raised with a ride's index when it breaks down; hosts use it for messages.</summary>
  public event Action<int>? RideBrokeDown;
  /// <summary>Raised with a ride's index when it is repaired.</summary>
  public event Action<int>? RideRepaired;

  /// <summary>Rides repaired by staff since the park loaded.</summary>
  public long Repairs { get; private set; }

  /// <summary>In-game minutes a mechanic's inspection keeps a ride's breakdown chance low.</summary>
  public const double InspectionFreshMinutes = 90;

  private double[] inspectedAt;

  // Rides can be built after this system starts; its per-ride state grows to
  // match, and a new ride the archive stored as down starts broken.
  private void EnsureRide(int rideIndex) {
    if (rideIndex < brokenUntil.Length) return;
    var old = brokenUntil.Length;
    var size = Math.Max(rideIndex + 1, park.Rides.Count);
    Array.Resize(ref rideRiders, size);
    Array.Resize(ref rideIncome, size);
    Array.Resize(ref brokenUntil, size);
    Array.Resize(ref downMinutes, size);
    Array.Resize(ref rideBreakdowns, size);
    Array.Resize(ref inspectedAt, size);
    Array.Fill(inspectedAt, double.NegativeInfinity, old, size - old);
    for (var i = old; i < size && i < park.Rides.Count; i++)
      if (park.Rides[i].ArchiveState != 0) brokenUntil[i] = RepairMinutes;
  }

  /// <summary>Marks a ride as just inspected by a mechanic.</summary>
  public void MarkInspected(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= inspectedAt.Length) return;
    inspectedAt[rideIndex] = gameMinutes;
  }

  /// <summary>Whether a ride was inspected within the last <paramref name="withinMinutes"/> in-game minutes.</summary>
  public bool WasInspected(int rideIndex, double withinMinutes) =>
    rideIndex >= 0 && rideIndex < inspectedAt.Length &&
    gameMinutes - inspectedAt[rideIndex] <= withinMinutes;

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
    if (minutes <= 0) return;

    gameMinutes += minutes;
    totalMinutes += minutes;
    if (park.Rides.Count > 0) EnsureRide(park.Rides.Count - 1);
    // Ride downtime, for the percent the archive stores.
    for (var i = 0; i < downMinutes.Length; i++)
      if (gameMinutes < brokenUntil[i]) downMinutes[i] += minutes;
  }

  /// <summary>Share of the elapsed time a ride has been broken (0-100), by index into Park.Rides.</summary>
  public float DownTimePercent(int rideIndex) =>
    rideIndex >= 0 && rideIndex < downMinutes.Length && totalMinutes > 0
      ? (float)(downMinutes[rideIndex] / totalMinutes * 100)
      : 0;

  // One guest boarded a ride: count it, maybe break the ride, and charge the ticket.
  private void OnBoarded(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= park.Rides.Count) return;
    EnsureRide(rideIndex);
    // A broken ride serves nobody until it is repaired.
    if (gameMinutes < brokenUntil[rideIndex]) return;
    Riders++;
    rideRiders[rideIndex]++;
    if (rideRiders[rideIndex] % RidersPerBreakdownRoll == 0 &&
        NextRandom() % 1000 <
          (WasInspected(rideIndex, InspectionFreshMinutes) ? BreakdownChancePerMille / 2 : BreakdownChancePerMille)) {
      brokenUntil[rideIndex] = gameMinutes + RepairMinutes;
      rideBreakdowns[rideIndex]++;
      RideBrokeDown?.Invoke(rideIndex);
    }
    var income = (long)park.PriceFor(rideIndex);
    if (income <= 0) return;
    // Only guests in the park can pay; the ride income is their spending.
    if (!guests.TrySpend(income, out _)) return;
    economy.Collect(income);
    Income += income;
    rideIncome[rideIndex] += income;
  }
}
