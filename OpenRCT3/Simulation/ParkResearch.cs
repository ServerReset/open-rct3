// Park Research
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

namespace OpenRCT3.Simulation;

/// <summary>
/// One research category's progress, from the park file's ResearchCategoryInstance.
/// </summary>
/// <param name="Name">The category, e.g. <c>Accessories</c> or <c>FlatRides</c>.</param>
/// <param name="Level">How far the park has researched the category.</param>
/// <param name="Budget">Money set aside for the category's next item.</param>
/// <param name="DevelopCost">Cost of the category's next item.</param>
/// <param name="Available">Whether the category can be researched.</param>
/// <param name="Hidden">Whether the category is hidden from the player.</param>
/// <param name="Invented">Whether the category's current item is already invented.</param>
public sealed record ParkResearchCategory(string Name, int Level, int Budget = 0,
  int DevelopCost = 0, bool Available = false, bool Hidden = false, bool Invented = false);
