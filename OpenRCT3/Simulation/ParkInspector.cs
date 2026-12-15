// Park Inspector
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// The park inspector's daily visit: grades cleanliness, ride upkeep and staffing,
/// and fines the park for each failing grade.
/// </summary>
/// <remarks>
/// Visits once per in-game day at <see cref="VisitHour"/>. A park passes a grade
/// when the paths are not buried in litter, most rides are running, and at least
/// one handyman is employed; every failed grade costs <see cref="FinePerGrade"/>
/// game units. The day of loading is not inspected.
/// </remarks>
public class ParkInspector(Park park, ParkClock clock, ParkEconomy economy,
  ParkStaff staff, ParkRides rides, ParkLitter litter) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>Hour of the day the inspector visits.</summary>
  public const int VisitHour = 9;
  /// <summary>Fine for each failing grade, in game units.</summary>
  public const int FinePerGrade = 5000;
  /// <summary>Litter pieces per path tile above which the park fails its cleanliness grade.</summary>
  public const double LitterPerPath = 1;

  private int lastVisitDay = -1;

  /// <summary>Visits that passed every grade.</summary>
  public int Passed { get; private set; }
  /// <summary>Visits with at least one failing grade.</summary>
  public int Failed { get; private set; }
  /// <summary>Fines charged since the park loaded.</summary>
  public long Fines { get; private set; }
  /// <summary>The last visit's verdict, one grade per part.</summary>
  public string Report { get; private set; } = "not inspected yet";

  /// <summary>Grades the park now: litter, broken rides and handymen.</summary>
  /// <returns>The number of failing grades.</returns>
  public int Evaluate() {
    var dirty = litter.Total > park.Paths.Count * LitterPerPath;
    var broken = 0;
    for (var i = 0; i < park.Rides.Count; i++)
      if (rides.IsBroken(i)) broken++;
    var down = broken > park.Rides.Count / 5;
    var unstaffed = staff.Handymen == 0;
    var grades = new List<string> {
      dirty ? $"dirty ({litter.Total} litter)" : "clean",
      down ? $"rides down ({broken})" : "rides ok",
      unstaffed ? "no handymen" : "staffed"
    };
    Report = string.Join(", ", grades);
    return (dirty ? 1 : 0) + (down ? 1 : 0) + (unstaffed ? 1 : 0);
  }

  public override void Update(TimeSpan delta) {
    var now = clock.Now;
    var day = (now.Year * 400) + now.DayOfYear;
    if (lastVisitDay < 0) {
      lastVisitDay = day;
      return;
    }
    if (now.Hour < VisitHour || day == lastVisitDay) return;
    lastVisitDay = day;
    var failing = Evaluate();
    if (failing == 0) {
      Passed++;
      return;
    }
    Failed++;
    var fine = failing * FinePerGrade;
    economy.Charge(fine);
    Fines += fine;
  }
}
