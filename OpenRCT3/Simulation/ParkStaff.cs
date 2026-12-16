// Park Staff
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Hires and pays the park's staff. Handymen walk the paths and clean up litter.
/// </summary>
/// <remarks>
/// A handyman heads for the nearest litter tile (breadth-first over the path
/// network), cleans it when he gets there and wanders otherwise. Wages are
/// charged once per in-game month, like ride upkeep.
/// </remarks>
public class ParkStaff(Park park, ParkClock clock, ParkEconomy economy, ParkLitter litter) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>One-time cost of hiring a handyman, in game units (one month's wage).</summary>
  public const int HireCost = WagePerMonth;
  /// <summary>Monthly wage of one handyman, in game units.</summary>
  public const int WagePerMonth = 4500;
  /// <summary>In-game minutes a handyman takes to walk from one path tile to the next.</summary>
  public const double MinutesPerTile = 1;
  /// <summary>Path tiles (Manhattan) a handyman stays within around its patrol tile.</summary>
  public const int PatrolRadius = 8;

  private sealed class Handyman {
    public int X;
    public int Y;
    public int PatrolX = -1;
    public int PatrolY = -1;
    public double WalkCredit;
    public uint Random = 0x9E3779B9;
  }

  private readonly List<Handyman> handymen = [];
  private static readonly (int X, int Y)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1)];
  private int lastMonth = -1;
  private TimeSpan lastGameTime;
  // Distance from every path tile to the nearest duty (litter or a stall short
  // of stock), rebuilt when the duties change.
  private Dictionary<(int X, int Y), int>? dutyField;
  private string dutyFieldKey = "";
  /// <summary>Stalls that need restocking; hosts wire this to the shops.</summary>
  public Func<IReadOnlyList<(int X, int Y)>>? RestockTiles;

  /// <summary>Handymen currently employed.</summary>
  public int Handymen => handymen.Count;
  /// <summary>Vendors currently employed, one per staffed attraction.</summary>
  public int Vendors => park.VendorStalls.Count;
  /// <summary>Whether an attraction has a vendor to run it.</summary>
  public bool HasVendor(int rideIndex) => park.VendorStalls.Contains(rideIndex);
  /// <summary>Where the handymen are standing.</summary>
  public IReadOnlyList<(int X, int Y)> Positions => handymen.Select(man => (man.X, man.Y)).ToList();
  /// <summary>Pieces of litter cleaned up since the park loaded.</summary>
  public int Cleaned { get; private set; }
  /// <summary>Wages paid since the park loaded.</summary>
  public long Wages { get; private set; }
  /// <summary>Handymen with a patrol area assigned.</summary>
  public int Patrols => handymen.Count(man => man.PatrolX >= 0);

  /// <summary>One staff member as the inspector sees them.</summary>
  /// <param name="Role">What the member does, e.g. <c>Handyman</c> or <c>Vendor</c>.</param>
  /// <param name="X">Tile column, or -1 when the role has no position of its own.</param>
  /// <param name="Y">Tile row, or -1.</param>
  /// <param name="PatrolX">Patrol tile column, or -1 when no patrol is assigned.</param>
  /// <param name="PatrolY">Patrol tile row, or -1.</param>
  /// <param name="WagePerMonth">Monthly wage of the role, in game units.</param>
  /// <param name="RideIndex">Attraction the member works, for vendors; else -1.</param>
  public sealed record StaffMember(string Role, int X = -1, int Y = -1, int PatrolX = -1,
    int PatrolY = -1, int WagePerMonth = 0, int RideIndex = -1);

  /// <summary>Everyone on the payroll right now: handymen first, then vendors.</summary>
  public IReadOnlyList<StaffMember> Staff {
    get {
      var list = handymen.Select(man =>
        new StaffMember("Handyman", man.X, man.Y, man.PatrolX, man.PatrolY, WagePerMonth)).ToList();
      foreach (var ride in park.VendorStalls) {
        var valid = ride >= 0 && ride < park.Rides.Count;
        list.Add(new StaffMember("Vendor", valid ? park.Rides[ride].Column : -1,
          valid ? park.Rides[ride].Row : -1, WagePerMonth: WagePerMonth, RideIndex: ride));
      }
      return list;
    }
  }

  /// <summary>
  /// Moves a handyman's patrol area to the tile, keeping it within
  /// <see cref="PatrolRadius"/> of there.
  /// </summary>
  /// <returns>False when there is no such handyman.</returns>
  public bool SetPatrol(int index, int x, int y) {
    if (index < 0 || index >= handymen.Count) return false;
    handymen[index].PatrolX = x;
    handymen[index].PatrolY = y;
    return true;
  }

  private uint NextRandom(Handyman man) {
    man.Random ^= man.Random << 13;
    man.Random ^= man.Random >> 17;
    man.Random ^= man.Random << 5;
    return man.Random;
  }

  /// <summary>Hires a handyman, charging the hiring cost.</summary>
  /// <returns>False when there is no path to work on or the park cannot pay.</returns>
  public bool Hire() {
    if (park.Paths.Count == 0 || economy.Cash < HireCost) return false;
    economy.Charge(HireCost);
    var tile = park.Paths.Keys.ElementAt(handymen.Count % park.Paths.Count);
    handymen.Add(new Handyman { X = tile.X, Y = tile.Y });
    return true;
  }

  /// <summary>Puts a handyman the park file already has on the payroll, at no cost.</summary>
  public void Adopt(int x, int y) => handymen.Add(new Handyman { X = x, Y = y });

  /// <summary>Lets the newest handyman go.</summary>
  /// <returns>False when there is nobody to fire.</returns>
  public bool Fire() {
    if (handymen.Count == 0) return false;
    handymen.RemoveAt(handymen.Count - 1);
    return true;
  }

  /// <summary>
  /// Hires a vendor for an attraction that has none, charging the hiring cost.
  /// </summary>
  /// <returns>False when the ride already has a vendor or the park cannot pay.</returns>
  public bool HireVendor(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= park.Rides.Count) return false;
    if (park.VendorStalls.Contains(rideIndex) || economy.Cash < HireCost) return false;
    economy.Charge(HireCost);
    park.VendorStalls.Add(rideIndex);
    return true;
  }

  /// <summary>Lets an attraction's vendor go.</summary>
  /// <returns>False when the attraction has no vendor.</returns>
  public bool FireVendor(int rideIndex) => park.VendorStalls.Remove(rideIndex);

  // Multi-source breadth-first from every litter tile and every stall that
  // needs stock, so each handyman can walk downhill to the nearest duty.
  private Dictionary<(int X, int Y), int> DutyField(IReadOnlyList<(int X, int Y)> restock) {
    var key = $"{litter.Total}|{string.Join(";", restock)}";
    if (dutyField != null && dutyFieldKey == key) return dutyField;
    var field = new Dictionary<(int X, int Y), int>();
    var queue = new Queue<(int X, int Y)>();
    foreach (var tile in litter.Pieces.Keys.Concat(restock)) {
      if (!park.Paths.ContainsKey(tile)) continue;
      field[tile] = 0;
      queue.Enqueue(tile);
    }
    while (queue.Count > 0) {
      var tile = queue.Dequeue();
      var next = field[tile] + 1;
      foreach (var step in Steps) {
        var neighbour = (X: tile.X + step.X, Y: tile.Y + step.Y);
        if (!park.Paths.ContainsKey(neighbour) || field.ContainsKey(neighbour)) continue;
        field[neighbour] = next;
        queue.Enqueue(neighbour);
      }
    }
    dutyField = field;
    dutyFieldKey = key;
    return field;
  }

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
      // Vendors are paid the same monthly wage as handymen.
      var wages = (long)(handymen.Count + park.VendorStalls.Count) * WagePerMonth;
      if (wages > 0) {
        economy.Charge(wages);
        Wages += wages;
      }
    }

    if (handymen.Count == 0 || park.Paths.Count == 0) return;
    var field = DutyField(RestockTiles?.Invoke() ?? []);
    foreach (var man in handymen) {
      if (!park.Paths.ContainsKey((man.X, man.Y))) {
        var tile = park.Paths.Keys.First();
        man.X = tile.X;
        man.Y = tile.Y;
      }
      man.WalkCredit += minutes;
      while (man.WalkCredit >= MinutesPerTile) {
        man.WalkCredit -= MinutesPerTile;
        // Clean up where we stand first.
        if (litter.CountAt(man.X, man.Y) > 0) {
          Cleaned += litter.Clean(man.X, man.Y);
          continue;
        }
        // Pick the neighbouring path tile closest to litter, or wander when there is none.
        (int X, int Y)? best = null;
        var bestDistance = int.MaxValue;
        foreach (var step in Steps) {
          var neighbour = (X: man.X + step.X, Y: man.Y + step.Y);
          if (!park.Paths.ContainsKey(neighbour)) continue;
          // Stay inside the assigned patrol area, but walk back in when outside it.
          if (man.PatrolX >= 0) {
            var here = Math.Abs(man.X - man.PatrolX) + Math.Abs(man.Y - man.PatrolY);
            var there = Math.Abs(neighbour.X - man.PatrolX) + Math.Abs(neighbour.Y - man.PatrolY);
            if (there > PatrolRadius && there >= here) continue;
          }
          var distance = field.TryGetValue(neighbour, out var d) ? d : int.MaxValue / 2;
          if (distance >= bestDistance) continue;
          // Wandering: when there is no duty, prefer a random direction.
          if (field.Count == 0 && NextRandom(man) % 2 == 0) continue;
          bestDistance = distance;
          best = neighbour;
        }
        if (best == null) continue;
        man.X = best.Value.X;
        man.Y = best.Value.Y;
      }
    }
  }
}
