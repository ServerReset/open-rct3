// Park Track Piece
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
namespace OpenRCT3.Simulation;

/// <summary>
/// One piece of a tracked ride's track.
/// </summary>
/// <param name="Symbol">The piece symbol, e.g. <c>Tightcurve:tks</c>.</param>
/// <param name="RideId">Object id of the ride the piece belongs to, or 0.</param>
/// <param name="Column">Tile column.</param>
/// <param name="Row">Tile row.</param>
/// <param name="Height">Height in metres.</param>
/// <param name="Direction">Quarter-turn direction, 0-3.</param>
/// <param name="Corner">Corner within the tile.</param>
public sealed record ParkTrackPiece(string Symbol, ulong RideId,
  int Column, int Row, float Height, int Direction, int Corner);
