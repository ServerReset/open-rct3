// Park Shops
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Tracks what the park's stalls have in stock. A sale takes one item, and an
/// empty stall serves nobody until it is restocked.
/// </summary>
/// <remarks>
/// Handymen do the restocking: a stall within <see cref="RestockRadius"/> tiles
/// of a handyman gains <see cref="RestockPerMinute"/> items per in-game minute.
/// Rides are not shops and are always open.
/// </remarks>
public class ParkShops(Park park, ParkClock clock, ParkStaff? staff = null) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>Items one stall starts with.</summary>
  public const int InitialStock = 20;
  /// <summary>Items a handyman restocks per in-game minute within reach of a stall.</summary>
  public const int RestockPerMinute = 1;
  /// <summary>How close (tiles, Manhattan) a handyman must be to restock a stall.</summary>
  public const int RestockRadius = 3;

  // Items left per ride index; stays 0 for rides that are not shops.
  private readonly int[] stock = new int[park.Rides.Count];
  private TimeSpan lastGameTime;
  private bool opened;

  /// <summary>Items sold since the park loaded.</summary>
  public long Sold { get; private set; }
  /// <summary>Items restocked by handymen since the park loaded.</summary>
  public long Restocked { get; private set; }

  /// <summary>Items left in a stall, by index into Park.Rides.</summary>
  public int StockOf(int rideIndex) =>
    rideIndex >= 0 && rideIndex < stock.Length ? stock[rideIndex] : 0;

  /// <summary>Items left in all the park's stalls.</summary>
  public int TotalStock => stock.Sum();

  /// <summary>Where stalls short of stock stand, for the handymen to head to.</summary>
  public IReadOnlyList<(int X, int Y)> LowStalls {
    get {
      Open();
      var lows = new List<(int X, int Y)>();
      for (var i = 0; i < stock.Length && i < park.Rides.Count; i++) {
        var ride = park.Rides[i];
        if (ride.Kind != "stall" || stock[i] >= InitialStock || ride.Column < 0) continue;
        lows.Add(Reachable((ride.Column, ride.Row)));
      }
      return lows;
    }
  }

  // The path tile a handyman can stand on to reach a stall.
  private (int X, int Y) Reachable((int X, int Y) stall) {
    if (park.Paths.Count == 0 || park.Paths.ContainsKey(stall)) return stall;
    return park.Paths.Keys.OrderBy(path =>
      Math.Abs(path.X - stall.X) + Math.Abs(path.Y - stall.Y)).First();
  }

  /// <summary>Whether a ride can serve a guest: stalls need stock, rides always can.</summary>
  public bool CanServe(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= park.Rides.Count) return true;
    if (park.Rides[rideIndex].Kind != "stall") return true;
    Open();
    return stock[rideIndex] > 0;
  }

  /// <summary>Counts one item sold at a stall.</summary>
  public void OnSold(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= stock.Length) return;
    if (park.Rides[rideIndex].Kind != "stall") return;
    Open();
    if (stock[rideIndex] <= 0) return;
    stock[rideIndex]--;
    Sold++;
  }

  // Fills every stall on the first use, when the park's rides are known.
  private void Open() {
    if (opened) return;
    opened = true;
    for (var i = 0; i < stock.Length && i < park.Rides.Count; i++)
      if (park.Rides[i].Kind == "stall") stock[i] = InitialStock;
  }

  public override void Update(TimeSpan delta) {
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0) return;
    Open();
    if (staff == null) return;
    var positions = staff.Positions;
    if (positions.Count == 0) return;
    var perMinute = Math.Max(1, (int)(RestockPerMinute * minutes));
    for (var i = 0; i < stock.Length && i < park.Rides.Count; i++) {
      var ride = park.Rides[i];
      if (ride.Kind != "stall" || stock[i] >= InitialStock) continue;
      var spot = Reachable((ride.Column, ride.Row));
      if (!positions.Any(man =>
          Math.Abs(man.X - spot.X) + Math.Abs(man.Y - spot.Y) <= RestockRadius)) continue;
      var added = Math.Min(perMinute, InitialStock - stock[i]);
      stock[i] += added;
      Restocked += added;
    }
  }
}
