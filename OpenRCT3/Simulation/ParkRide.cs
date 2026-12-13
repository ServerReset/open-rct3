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
/// <param name="ObjectId">Archive object id of the ride instance, matching <see cref="ParkTrackPiece.RideId"/>.</param>
/// <param name="CarsPerTrain">Cars in one train of the ride.</param>
/// <param name="Trains">Number of trains the ride runs.</param>
/// <param name="ArchiveStatus">
/// The raw FixableStatus the archive stored. It does not encode the ride state: it is constant
/// per ride type in the observed parks (2 for animated rides, 1 for tracked ones) and every ride
/// of a working park is non-zero, so it is not written back.
/// </param>
/// <param name="ArchiveState">
/// The ride's stored State: 0 for operating, 2 for down (the down rides of the observed save
/// also report 48-96% downtime).
/// </param>
public sealed record ParkRide(string Kind, string Name, string Type, int RunningCost = 0,
  int Column = -1, int Row = -1, float Height = 0, int TicketPrice = 0, string ModelSymbol = "",
  ulong ObjectId = 0, int CarsPerTrain = 3, int Trains = 1, int ArchiveStatus = 0,
  int ArchiveState = 0);
