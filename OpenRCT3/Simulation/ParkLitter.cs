// Park Litter
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

namespace OpenRCT3.Simulation;

/// <summary>
/// Litter dropped by guests, per path tile. Handymen clean it up again.
/// </summary>
/// <remarks>
/// Guests drop litter when they finish eating or drinking at a stall, and now
/// and then while walking. The park rating penalises the total, so a park
/// without handymen gets dirtier and less popular over time.
/// </remarks>
public class ParkLitter {
  private readonly Dictionary<(int X, int Y), int> pieces = [];

  /// <summary>Total pieces of litter on the ground.</summary>
  public int Total { get; private set; }
  /// <summary>Litter counts by path tile.</summary>
  public IReadOnlyDictionary<(int X, int Y), int> Pieces => pieces;

  /// <summary>Pieces of litter on one tile.</summary>
  public int CountAt(int x, int y) => pieces.GetValueOrDefault((x, y));

  /// <summary>Drops one piece of litter on a tile.</summary>
  public void Drop(int x, int y) {
    pieces[(x, y)] = CountAt(x, y) + 1;
    Total++;
  }

  /// <summary>Removes every piece of litter from a tile, returning how many were there.</summary>
  public int Clean(int x, int y) {
    var count = CountAt(x, y);
    if (count <= 0) return 0;
    pieces.Remove((x, y));
    Total -= count;
    return count;
  }
}
