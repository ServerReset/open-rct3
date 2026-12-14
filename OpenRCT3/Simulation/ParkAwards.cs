// Park Awards
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Hands out the park's awards, re-checked every in-game hour from the live park.
/// </summary>
/// <remarks>
/// A simplified take on the original park awards: one per aspect of the park
/// (thrill, cleanliness, popularity, reputation). An award is held while its
/// condition holds and lost when it stops.
/// </remarks>
public class ParkAwards(Park park, ParkClock clock, ParkGuests guests, ParkRating rating,
  ParkLitter? litter = null) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>Average ride excitement a park needs for the thrill award.</summary>
  public const float ThrillExcitement = 5;
  /// <summary>Guests a park needs for the popularity award.</summary>
  public const int PopularGuests = 100;
  /// <summary>Rating a park needs for the park of the month award.</summary>
  public const float MonthlyRating = 800;
  /// <summary>Pieces of litter per guest above which the park is not clean.</summary>
  public const double LitterPerGuest = 1;

  private readonly List<string> held = [];
  private int lastHour = -1;

  /// <summary>Names of the awards the park holds right now.</summary>
  public IReadOnlyList<string> Held => held;
  /// <summary>Awards handed out since the park loaded.</summary>
  public int Gained { get; private set; }
  /// <summary>Awards lost since the park loaded.</summary>
  public int Lost { get; private set; }

  /// <summary>Re-checks every award against the park's current state.</summary>
  public void Evaluate() {
    var thrilling = park.Rides.Where(ride => ride.Excitement > 0)
      .Select(ride => ride.Excitement).DefaultIfEmpty(0).Average() >= ThrillExcitement;
    var clean = guests.Count > 0 && (litter?.Total ?? 0) <= guests.Count * LitterPerGuest;
    var popular = guests.Count >= PopularGuests;
    var monthly = rating.Rating >= MonthlyRating;
    var wanted = new List<string>();
    if (thrilling) wanted.Add("Thrilling Park");
    if (clean) wanted.Add("Cleanest Park");
    if (popular) wanted.Add("Popular Park");
    if (monthly) wanted.Add("Park of the Month");
    Lost += held.Count(name => !wanted.Contains(name));
    Gained += wanted.Count(name => !held.Contains(name));
    held.Clear();
    held.AddRange(wanted);
  }

  public override void Update(TimeSpan delta) {
    var hour = (int)Math.Floor(clock.GameTime.TotalHours);
    if (hour == lastHour) return;
    lastHour = hour;
    Evaluate();
  }
}
