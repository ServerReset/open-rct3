// Park Attraction Type
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

namespace OpenRCT3.Simulation;

/// <summary>
/// One attraction type the park knows about, from the park file's AIDDatabaseEntry.
/// </summary>
/// <param name="Symbol">The attraction symbol, e.g. <c>CocnutStall</c>.</param>
/// <param name="Overlay">The archive path the model lives under.</param>
/// <param name="Available">Whether the type can be built at all.</param>
/// <param name="Hidden">Whether the type is hidden from the player.</param>
/// <param name="Invented">Whether the park has researched the type.</param>
/// <param name="AttributeType">The archive's attraction type: 4 for shops and stalls, 1 for flat rides.</param>
public sealed record ParkAttractionType(string Symbol, string Overlay = "",
  bool Available = false, bool Hidden = false, bool Invented = false, int AttributeType = 0);
