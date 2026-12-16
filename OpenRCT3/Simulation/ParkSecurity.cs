// Park Security
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Hires and pays the park's security guards. They patrol the paths, and an
/// unhappy guest covered by a guard does not vandalize the park.
/// </summary>
/// <remarks>
/// A guest is covered when a guard stands within <see cref="GuardRadius"/> path
/// tiles (Manhattan distance) of it. Wages are charged once per in-game month,
/// like the other staff.
/// </remarks>
public class ParkSecurity(Park park, ParkClock clock, ParkEconomy economy) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>Monthly wage of one guard, in game units.</summary>
  public const int WagePerMonth = 4000;
  /// <summary>One-time cost of hiring a guard (one month's wage).</summary>
  public const int HireCost = WagePerMonth;
  /// <summary>In-game minutes a guard takes to walk from one path tile to the next.</summary>
  public const double MinutesPerTile = 1;
  /// <summary>How far (in path tiles, Manhattan) a guard watches over the park.</summary>
  public const int GuardRadius = 6;
  /// <summary>Path tiles (Manhattan) a guard stays within around its patrol tile.</summary>
  public const int PatrolRadius = 8;

  private sealed class Guard {
    public int X;
    public int Y;
    public int PatrolX = -1;
    public int PatrolY = -1;
    public double WalkCredit;
    public uint Random = 0xC2B2AE35;
  }

  private readonly List<Guard> guards = [];
  private static readonly (int X, int Y)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1)];
  private int lastMonth = -1;
  private TimeSpan lastGameTime;

  /// <summary>Guards currently employed.</summary>
  public int Guards => guards.Count;
  /// <summary>Where the guards are standing.</summary>
  public IReadOnlyList<(int X, int Y)> Positions => guards.Select(guard => (guard.X, guard.Y)).ToList();
  /// <summary>Wages paid since the park loaded.</summary>
  public long Wages { get; private set; }
  /// <summary>Guards with a patrol area assigned.</summary>
  public int Patrols => guards.Count(guard => guard.PatrolX >= 0);

  /// <summary>Every guard on the payroll, with position, patrol area and wage.</summary>
  public IReadOnlyList<StaffMember> Staff => guards.Select((guard, index) =>
    new StaffMember("Guard", guard.X, guard.Y, guard.PatrolX, guard.PatrolY, WagePerMonth,
      Service: "Security", Index: index)).ToList();

  /// <summary>
  /// Moves a guard's patrol area to the tile, keeping it within
  /// <see cref="PatrolRadius"/> of there.
  /// </summary>
  /// <returns>False when there is no such guard.</returns>
  public bool SetPatrol(int index, int x, int y) {
    if (index < 0 || index >= guards.Count) return false;
    guards[index].PatrolX = x;
    guards[index].PatrolY = y;
    return true;
  }

  private uint NextRandom(Guard guard) {
    guard.Random ^= guard.Random << 13;
    guard.Random ^= guard.Random >> 17;
    guard.Random ^= guard.Random << 5;
    return guard.Random;
  }

  /// <summary>Hires a guard, charging the hiring cost.</summary>
  /// <returns>False when there is no path to patrol or the park cannot pay.</returns>
  public bool Hire() {
    if (park.Paths.Count == 0 || economy.Cash < HireCost) return false;
    economy.Charge(HireCost);
    var tile = park.Paths.Keys.ElementAt(guards.Count % park.Paths.Count);
    guards.Add(new Guard { X = tile.X, Y = tile.Y });
    return true;
  }

  /// <summary>Puts a guard the park file already has on the payroll, at no cost.</summary>
  public void Adopt(int x, int y) => guards.Add(new Guard { X = x, Y = y });

  /// <summary>Lets the newest guard go.</summary>
  /// <returns>False when there is nobody to fire.</returns>
  public bool Fire() {
    if (guards.Count == 0) return false;
    guards.RemoveAt(guards.Count - 1);
    return true;
  }

  /// <summary>Lets the guard at the index go.</summary>
  /// <returns>False when there is no such guard.</returns>
  public bool FireAt(int index) {
    if (index < 0 || index >= guards.Count) return false;
    guards.RemoveAt(index);
    return true;
  }

  /// <summary>Whether a guard watches the tile, preventing vandalism there.</summary>
  public bool IsGuarded(int x, int y) =>
    guards.Any(guard => Math.Abs(guard.X - x) + Math.Abs(guard.Y - y) <= GuardRadius);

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
      var wages = (long)guards.Count * WagePerMonth;
      if (wages > 0) {
        economy.Charge(wages);
        Wages += wages;
      }
    }

    if (guards.Count == 0 || park.Paths.Count == 0) return;
    foreach (var guard in guards) {
      if (!park.Paths.ContainsKey((guard.X, guard.Y))) {
        var tile = park.Paths.Keys.First();
        guard.X = tile.X;
        guard.Y = tile.Y;
      }
      guard.WalkCredit += minutes;
      while (guard.WalkCredit >= MinutesPerTile) {
        guard.WalkCredit -= MinutesPerTile;
        // Patrol: step to a random neighbouring path tile.
        var start = (int)(NextRandom(guard) % 4);
        for (var attempt = 0; attempt < 4; attempt++) {
          var step = Steps[(start + attempt) % 4];
          var next = (X: guard.X + step.X, Y: guard.Y + step.Y);
          if (!park.Paths.ContainsKey(next)) continue;
          // Stay inside the assigned patrol area, but walk back in when outside it.
          if (guard.PatrolX >= 0) {
            var here = Math.Abs(guard.X - guard.PatrolX) + Math.Abs(guard.Y - guard.PatrolY);
            var there = Math.Abs(next.X - guard.PatrolX) + Math.Abs(next.Y - guard.PatrolY);
            if (there > PatrolRadius && there >= here) continue;
          }
          guard.X = next.X;
          guard.Y = next.Y;
          break;
        }
      }
    }
  }
}
