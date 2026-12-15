// Park Scenery Type
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

namespace OpenRCT3.Simulation;

/// <summary>
/// One scenery type the park knows about, from the park file's SIDDatabaseEntry.
/// </summary>
/// <param name="Symbol">The scenery symbol, e.g. <c>Palmtree01</c>.</param>
/// <param name="Overlay">The archive path the model lives under, e.g. <c>Path\Asphalt\Asphalt_Stub</c>.</param>
/// <param name="Available">Whether the type can be placed at all.</param>
/// <param name="Hidden">Whether the type is hidden from the player.</param>
/// <param name="Invented">Whether the park has researched the type.</param>
public sealed record ParkSceneryType(string Symbol, string Overlay = "",
  bool Available = false, bool Hidden = false, bool Invented = false);
