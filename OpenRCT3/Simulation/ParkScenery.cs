// Park Scenery
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
namespace OpenRCT3.Simulation;

/// <summary>
/// A scenery item placed in the park.
/// </summary>
/// <param name="Symbol">The scenery symbol, e.g. <c>Tree_Oak:sid</c>.</param>
/// <param name="Column">Tile column.</param>
/// <param name="Row">Tile row.</param>
/// <param name="Height">Height in metres.</param>
/// <param name="Direction">Quarter-turn direction, 0-3.</param>
public sealed record ParkScenery(string Symbol, int Column, int Row, float Height, int Direction);
