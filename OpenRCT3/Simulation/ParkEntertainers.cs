// Park Entertainers
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Hires and pays the park's entertainers. They roam the paths, cheering up
/// the guests they pass.
/// </summary>
/// <remarks>
/// A guest within <see cref="Radius"/> tiles of an entertainer gains
/// <see cref="BonusPerMinute"/> satisfaction per in-game minute. Wages are
/// charged once per in-game month, like the other staff.
/// </remarks>
public class ParkEntertainers(Park park, ParkClock clock, ParkEconomy economy) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>Monthly wage of one entertainer, in game units.</summary>
  public const int WagePerMonth = 3500;
  /// <summary>One-time cost of hiring an entertainer (one month's wage).</summary>
  public const int HireCost = WagePerMonth;
  /// <summary>In-game minutes an entertainer takes to walk from one path tile to the next.</summary>
  public const double MinutesPerTile = 1;
  /// <summary>How far (in path tiles, Manhattan) an entertainer's show reaches.</summary>
  public const int Radius = 4;
  /// <summary>Satisfaction per in-game minute a guest near an entertainer gains.</summary>
  public const double BonusPerMinute = 0.5;
  /// <summary>Path tiles (Manhattan) an entertainer stays within around its patrol tile.</summary>
  public const int PatrolRadius = 8;

  private sealed class Entertainer {
    public int X;
    public int Y;
    public int PatrolX = -1;
    public int PatrolY = -1;
    public double WalkCredit;
    public uint Random = 0x7F4A7C15;
  }

  private readonly List<Entertainer> entertainers = [];
  private static readonly (int X, int Y)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1)];
  private int lastMonth = -1;
  private TimeSpan lastGameTime;

  /// <summary>Entertainers currently employed.</summary>
  public int Entertainers => entertainers.Count;
  /// <summary>Where the entertainers are standing.</summary>
  public IReadOnlyList<(int X, int Y)> Positions => entertainers.Select(e => (e.X, e.Y)).ToList();
  /// <summary>Wages paid since the park loaded.</summary>
  public long Wages { get; private set; }
  /// <summary>Entertainers with a patrol area assigned.</summary>
  public int Patrols => entertainers.Count(e => e.PatrolX >= 0);

  /// <summary>Every entertainer on the payroll, with position, patrol area and wage.</summary>
  public IReadOnlyList<StaffMember> Staff => entertainers.Select((e, index) =>
    new StaffMember("Entertainer", e.X, e.Y, e.PatrolX, e.PatrolY, WagePerMonth,
      Service: "Entertainers", Index: index)).ToList();

  /// <summary>
  /// Moves an entertainer's patrol area to the tile, keeping it within
  /// <see cref="PatrolRadius"/> of there.
  /// </summary>
  /// <returns>False when there is no such entertainer.</returns>
  public bool SetPatrol(int index, int x, int y) {
    if (index < 0 || index >= entertainers.Count) return false;
    entertainers[index].PatrolX = x;
    entertainers[index].PatrolY = y;
    return true;
  }

  private uint NextRandom(Entertainer entertainer) {
    entertainer.Random ^= entertainer.Random << 13;
    entertainer.Random ^= entertainer.Random >> 17;
    entertainer.Random ^= entertainer.Random << 5;
    return entertainer.Random;
  }

  /// <summary>Hires an entertainer, charging the hiring cost.</summary>
  /// <returns>False when there is no path to perform on or the park cannot pay.</returns>
  public bool Hire() {
    if (park.Paths.Count == 0 || economy.Cash < HireCost) return false;
    economy.Charge(HireCost);
    var tile = park.Paths.Keys.ElementAt(entertainers.Count % park.Paths.Count);
    entertainers.Add(new Entertainer { X = tile.X, Y = tile.Y });
    return true;
  }

  /// <summary>Lets the newest entertainer go.</summary>
  /// <returns>False when there is nobody to fire.</returns>
  public bool Fire() {
    if (entertainers.Count == 0) return false;
    entertainers.RemoveAt(entertainers.Count - 1);
    return true;
  }

  /// <summary>Lets the entertainer at the index go.</summary>
  /// <returns>False when there is no such entertainer.</returns>
  public bool FireAt(int index) {
    if (index < 0 || index >= entertainers.Count) return false;
    entertainers.RemoveAt(index);
    return true;
  }

  /// <summary>Satisfaction per minute a guest at the tile gains from nearby entertainers; 0 when none is in reach.</summary>
  public double BonusAt(int x, int y) =>
    entertainers.Any(e => Math.Abs(e.X - x) + Math.Abs(e.Y - y) <= Radius) ? BonusPerMinute : 0;

  public override void Update(TimeSpan delta) {
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0) return;

    // Monthly wages, on the same month boundaries as the economy.
    var now = clock.Now;
    var month = (now.Year * 12) + now.Month;
    if (lastMonth < 0) lastMonth = month;
    else if (month != lastMonth) {
      lastMonth = month;
      var wages = (long)entertainers.Count * WagePerMonth;
      if (wages > 0) {
        economy.Charge(wages);
        Wages += wages;
      }
    }

    if (entertainers.Count == 0 || park.Paths.Count == 0) return;
    foreach (var entertainer in entertainers) {
      if (!park.Paths.ContainsKey((entertainer.X, entertainer.Y))) {
        var tile = park.Paths.Keys.First();
        entertainer.X = tile.X;
        entertainer.Y = tile.Y;
      }
      entertainer.WalkCredit += minutes;
      while (entertainer.WalkCredit >= MinutesPerTile) {
        entertainer.WalkCredit -= MinutesPerTile;
        // Roam: step to a random neighbouring path tile.
        var start = (int)(NextRandom(entertainer) % 4);
        for (var attempt = 0; attempt < 4; attempt++) {
          var step = Steps[(start + attempt) % 4];
          var next = (X: entertainer.X + step.X, Y: entertainer.Y + step.Y);
          if (!park.Paths.ContainsKey(next)) continue;
          // Stay inside the assigned patrol area, but walk back in when outside it.
          if (entertainer.PatrolX >= 0) {
            var here = Math.Abs(entertainer.X - entertainer.PatrolX)
              + Math.Abs(entertainer.Y - entertainer.PatrolY);
            var there = Math.Abs(next.X - entertainer.PatrolX)
              + Math.Abs(next.Y - entertainer.PatrolY);
            if (there > PatrolRadius && there >= here) continue;
          }
          entertainer.X = next.X;
          entertainer.Y = next.Y;
          break;
        }
      }
    }
  }
}
