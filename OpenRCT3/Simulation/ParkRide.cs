// Park Ride
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
namespace OpenRCT3.Simulation;

/// <summary>
/// A ride, stall or attraction placed in the park.
/// </summary>
/// <param name="Kind">One of <c>coaster</c>, <c>ride</c>, <c>attraction</c> or <c>stall</c>.</param>
/// <param name="Name">The ride's display name.</param>
/// <param name="Type">The ride type symbol, e.g. <c>Tumbler:trr</c>.</param>
/// <param name="RunningCost">Monthly running cost, in the units the game stores.</param>
/// <param name="Column">Tile column of the ride's placement, or -1 when unknown.</param>
/// <param name="Row">Tile row of the ride's placement, or -1 when unknown.</param>
/// <param name="Height">Placement height in metres.</param>
/// <param name="TicketPrice">Price per rider, in the units the game stores.</param>
/// <param name="ModelSymbol">A scenery symbol standing in for the ride's model (platform, else entrance), or empty.</param>
public sealed record ParkRide(string Kind, string Name, string Type, int RunningCost = 0,
  int Column = -1, int Row = -1, float Height = 0, int TicketPrice = 0, string ModelSymbol = "");
