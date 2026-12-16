// Park Mechanics
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Hires and pays mechanics. They walk to broken rides and repair them, and
/// inspect the rides that are due so they break down less often.
/// </summary>
public class ParkMechanics(Park park, ParkClock clock, ParkEconomy economy,
  ParkRides rides) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>Monthly wage of one mechanic, in game units.</summary>
  public const int WagePerMonth = 6000;
  /// <summary>One-time cost of hiring a mechanic (one month's wage).</summary>
  public const int HireCost = WagePerMonth;
  /// <summary>In-game minutes a mechanic takes to walk from one path tile to the next.</summary>
  public const double MinutesPerTile = 1;
  /// <summary>In-game minutes between two inspections of one ride.</summary>
  public const double InspectionInterval = 120;

  private sealed class Mechanic {
    public int X;
    public int Y;
    public double WalkCredit;
    public uint Random = 0x85EBCA6B;
  }

  private readonly List<Mechanic> mechanics = [];
  private static readonly (int X, int Y)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1)];
  private int lastMonth = -1;
  private TimeSpan lastGameTime;
  private double gameMinutes;
  // Distance from every path tile to the nearest broken ride, rebuilt when the broken set changes.
  private Dictionary<(int X, int Y), int>? repairField;
  // The path tile closest to each broken ride, with the ride it serves.
  private Dictionary<(int X, int Y), int> repairTargets = [];
  private string repairFieldKey = "";
  // The same field for the rides that are due for an inspection.
  private Dictionary<(int X, int Y), int>? inspectField;
  private Dictionary<(int X, int Y), int> inspectTargets = [];
  private string inspectFieldKey = "";
  // In-game minute each ride is next due for an inspection (0 means now).
  private readonly double[] nextInspection = new double[park.Rides.Count];

  /// <summary>Mechanics currently employed.</summary>
  public int Mechanics => mechanics.Count;
  /// <summary>Where the mechanics are standing.</summary>
  public IReadOnlyList<(int X, int Y)> Positions => mechanics.Select(man => (man.X, man.Y)).ToList();
  /// <summary>Every mechanic on the payroll, with position and wage (mechanics have no patrol).</summary>
  public IReadOnlyList<StaffMember> Staff => mechanics.Select((man, index) =>
    new StaffMember("Mechanic", man.X, man.Y, WagePerMonth: WagePerMonth,
      Service: "Mechanics", Index: index)).ToList();
  /// <summary>Rides repaired by mechanics since the park loaded.</summary>
  public int Repaired { get; private set; }
  /// <summary>Rides inspected by mechanics since the park loaded.</summary>
  public int Inspections { get; private set; }
  /// <summary>Wages paid since the park loaded.</summary>
  public long Wages { get; private set; }

  private uint NextRandom(Mechanic man) {
    man.Random ^= man.Random << 13;
    man.Random ^= man.Random >> 17;
    man.Random ^= man.Random << 5;
    return man.Random;
  }

  /// <summary>Hires a mechanic, charging the hiring cost.</summary>
  public bool Hire() {
    if (park.Paths.Count == 0 || economy.Cash < HireCost) return false;
    economy.Charge(HireCost);
    var tile = park.Paths.Keys.ElementAt(mechanics.Count % park.Paths.Count);
    mechanics.Add(new Mechanic { X = tile.X, Y = tile.Y });
    return true;
  }

  /// <summary>Puts a mechanic the park file already has on the payroll, at no cost.</summary>
  public void Adopt(int x, int y) => mechanics.Add(new Mechanic { X = x, Y = y });

  /// <summary>Lets the newest mechanic go.</summary>
  public bool Fire() {
    if (mechanics.Count == 0) return false;
    mechanics.RemoveAt(mechanics.Count - 1);
    return true;
  }

  /// <summary>Lets the mechanic at the index go.</summary>
  /// <returns>False when there is no such mechanic.</returns>
  public bool FireAt(int index) {
    if (index < 0 || index >= mechanics.Count) return false;
    mechanics.RemoveAt(index);
    return true;
  }

  /// <summary>
  /// Services a ride on the spot: repairs it when broken, else inspects it. The
  /// walk from the mechanic is skipped, so this is the player's call-a-mechanic
  /// action; it needs one on the payroll.
  /// </summary>
  /// <returns>False when no mechanic is employed or the index is not a ride.</returns>
  public bool ServiceNow(int rideIndex) {
    if (mechanics.Count == 0 || rideIndex < 0 || rideIndex >= park.Rides.Count) return false;
    if (rides.IsBroken(rideIndex)) {
      if (!rides.Repair(rideIndex)) return false;
      Repaired++;
      return true;
    }
    rides.MarkInspected(rideIndex);
    if (rideIndex < nextInspection.Length)
      nextInspection[rideIndex] = gameMinutes + InspectionInterval;
    Inspections++;
    return true;
  }

  // Multi-source breadth-first from the tiles of the given rides, so a
  // mechanic can walk downhill to the nearest one. Returns the distance field
  // and the path tile closest to each ride, with the ride it serves.
  private (Dictionary<(int X, int Y), int> Field, Dictionary<(int X, int Y), int> Targets)
      RideField(IReadOnlyList<int> rideIndexes) {
    var field = new Dictionary<(int X, int Y), int>();
    var targets = new Dictionary<(int X, int Y), int>();
    var queue = new Queue<(int X, int Y)>();
    foreach (var index in rideIndexes) {
      if (index < 0 || index >= park.Rides.Count) continue;
      var ride = park.Rides[index];
      if (ride.Column < 0 || ride.Row < 0) continue;
      var start = park.Paths.ContainsKey((ride.Column, ride.Row))
        ? (X: ride.Column, Y: ride.Row)
        : park.Paths.Keys.OrderBy(tile =>
            Math.Abs(tile.X - ride.Column) + Math.Abs(tile.Y - ride.Row)).FirstOrDefault();
      if (!park.Paths.ContainsKey(start)) continue;
      // Standing on the nearest path tile counts as reaching the ride.
      targets.TryAdd(start, index);
      if (field.TryAdd(start, 0)) queue.Enqueue(start);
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
    return (field, targets);
  }

  // Distance from every path tile to the nearest broken ride, rebuilt when the broken set changes.
  private Dictionary<(int X, int Y), int> RepairField(IReadOnlyList<int> broken) {
    var key = string.Join(",", broken);
    if (repairField != null && repairFieldKey == key) return repairField;
    var (field, targets) = RideField(broken);
    repairField = field;
    repairTargets = targets;
    repairFieldKey = key;
    return field;
  }

  // The same field for the rides that are due for an inspection.
  private Dictionary<(int X, int Y), int> InspectionField(IReadOnlyList<int> due) {
    var key = string.Join(",", due);
    if (inspectField != null && inspectFieldKey == key) return inspectField;
    var (field, targets) = RideField(due);
    inspectField = field;
    inspectTargets = targets;
    inspectFieldKey = key;
    return field;
  }

  // A ride from the list a mechanic standing here can reach, or -1.
  private int RideAt(int x, int y, IReadOnlyList<int> rideIndexes) {
    foreach (var index in rideIndexes) {
      if (index < 0 || index >= park.Rides.Count) continue;
      var ride = park.Rides[index];
      if (Math.Abs(ride.Column - x) + Math.Abs(ride.Row - y) <= 1) return index;
    }
    return -1;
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
      var wages = (long)mechanics.Count * WagePerMonth;
      if (wages > 0) {
        economy.Charge(wages);
        Wages += wages;
      }
    }

    if (mechanics.Count == 0 || park.Paths.Count == 0) return;
    gameMinutes += minutes;
    var broken = rides.BrokenRides;
    var due = new List<int>();
    for (var i = 0; i < nextInspection.Length && i < park.Rides.Count; i++)
      if (gameMinutes >= nextInspection[i]) due.Add(i);
    var repairDistance = RepairField(broken);
    var inspectDistance = InspectionField(due);
    // Broken rides come first; once the park runs, the mechanics inspect.
    var field = broken.Count > 0 ? repairDistance : inspectDistance;
    foreach (var man in mechanics) {
      if (!park.Paths.ContainsKey((man.X, man.Y))) {
        var tile = park.Paths.Keys.First();
        man.X = tile.X;
        man.Y = tile.Y;
      }
      man.WalkCredit += minutes;
      while (man.WalkCredit >= MinutesPerTile) {
        man.WalkCredit -= MinutesPerTile;
        // Repair where we stand first: next to a ride, or on the path tile
        // closest to one.
        var target = RideAt(man.X, man.Y, broken);
        if (target < 0) repairTargets.TryGetValue((man.X, man.Y), out target);
        if (target >= 0 && rides.Repair(target)) {
          Repaired++;
          continue;
        }
        // Then inspect a ride that is due, the same way.
        var inspection = RideAt(man.X, man.Y, due);
        if (inspection < 0) inspectTargets.TryGetValue((man.X, man.Y), out inspection);
        if (inspection >= 0 && gameMinutes >= nextInspection[inspection]) {
          nextInspection[inspection] = gameMinutes + InspectionInterval;
          rides.MarkInspected(inspection);
          Inspections++;
          continue;
        }
        // Walk downhill toward the nearest broken or due ride, or wander when there is none.
        (int X, int Y)? best = null;
        var bestDistance = int.MaxValue;
        foreach (var step in Steps) {
          var neighbour = (X: man.X + step.X, Y: man.Y + step.Y);
          if (!park.Paths.ContainsKey(neighbour)) continue;
          var distance = field.TryGetValue(neighbour, out var d) ? d : int.MaxValue / 2;
          if (distance >= bestDistance) continue;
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
