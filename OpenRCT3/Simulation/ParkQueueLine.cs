// Park Queue Line
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
namespace OpenRCT3.Simulation;

/// <summary>
/// A ride's queue line, as the park archive stores it.
/// </summary>
/// <param name="RideIndex">Index into <see cref="Park.Rides"/> of the ride the queue serves.</param>
/// <param name="Head">Tile at the front of the queue, by the ride.</param>
/// <param name="Size">Guests the queue line holds.</param>
/// <param name="Tiles">Every queue path tile in the line, ordered from the head back to the entrance.</param>
public sealed record ParkQueueLine(int RideIndex, (int X, int Y) Head, int Size,
  IReadOnlyList<(int X, int Y)> Tiles);
