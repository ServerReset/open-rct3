// Park Research
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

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

/// <summary>
/// Advances the park's research: each month the monthly budget buys progress in the
/// park's research categories, and a category's level rises once its item is paid off.
/// </summary>
/// <remarks>
/// The park file stores the per-category level, budget and item cost plus the monthly
/// budget and the priority list, but not the research item catalog, so what comes next
/// after a level is unknown and costs stay as stored: a level advances at most once per
/// category per month, when the saved cost has been paid off. The budget is split
/// between the available categories in proportion to their priority (a priority list
/// entry per category, defaulting to 1), and the money leaves the park's cash.
/// </remarks>
public class ParkResearch(Park park, ParkClock clock, ParkEconomy economy)
  : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  private int lastMonth = -1;
  private TimeSpan lastGameTime;

  /// <summary>Money spent on research since the park loaded, in game units.</summary>
  public long Spent { get; private set; }
  /// <summary>Research levels gained since the park loaded.</summary>
  public int LevelsGained { get; private set; }

  /// <summary>The priority of a category: its entry in the park's priority list, else 1.</summary>
  public int PriorityOf(int categoryIndex) =>
    categoryIndex >= 0 && categoryIndex < park.ResearchPriorities.Count
      ? Math.Clamp(park.ResearchPriorities[categoryIndex], 0, 10) : 1;

  /// <summary>Pays one month of research out of the park's cash.</summary>
  /// <returns>The money spent.</returns>
  public int SpendMonth() {
    var budget = park.ResearchMonthlyBudget;
    // A category with nothing to pay off or no saved cost has nothing to research.
    var researchable = park.ResearchCategories.Select((category, index) => (category, index))
      .Where(pair => pair.category.Available && !pair.category.Hidden && pair.category.DevelopCost > 0)
      .Where(pair => PriorityOf(pair.index) > 0).ToList();
    if (budget <= 0 || researchable.Count == 0) return 0;

    var totalWeight = researchable.Sum(pair => PriorityOf(pair.index));
    var remaining = budget;
    for (var slot = 0; slot < researchable.Count; slot++) {
      var (category, index) = researchable[slot];
      // The last category takes the rounding remainder so the whole budget is spent.
      var share = slot == researchable.Count - 1
        ? remaining
        : (int)((long)budget * PriorityOf(index) / totalWeight);
      remaining -= share;
      var next = category with { Budget = category.Budget + share };
      if (next.Budget >= next.DevelopCost) {
        next = next with { Budget = next.Budget - next.DevelopCost, Level = next.Level + 1, Invented = true };
        LevelsGained++;
        UnlockFor(category.Name);
      }
      park.ResearchCategories[index] = next;
    }
    economy.Charge(budget);
    Spent += budget;
    park.ResearchMoneySpent += budget;
    return budget;
  }

  /// <summary>Scenery items the park's research has invented, since the park loaded.</summary>
  public int Invented { get; private set; }

  // A category names its themed set: "Adventure" covers Style\Themed\Adventure and
  // "FrightNight_Unlockable" covers Themed\FrightNight. A level-up invents the first
  // matching item that is not invented yet, scenery before attractions.
  private void UnlockFor(string categoryName) {
    const string unlockable = "_Unlockable";
    var theme = categoryName.EndsWith(unlockable, StringComparison.OrdinalIgnoreCase)
      ? categoryName[..^unlockable.Length] : categoryName;
    bool Matches(string overlay) =>
      overlay.Contains($"Themed\\{theme}\\", StringComparison.OrdinalIgnoreCase) ||
      overlay.StartsWith($"Style\\{theme}\\", StringComparison.OrdinalIgnoreCase);

    for (var i = 0; i < park.SceneryTypes.Count; i++) {
      var type = park.SceneryTypes[i];
      if (type.Invented || !type.Available || type.Hidden || !Matches(type.Overlay)) continue;
      park.SceneryTypes[i] = type with { Invented = true };
      Invented++;
      return;
    }
    for (var i = 0; i < park.AttractionTypes.Count; i++) {
      var type = park.AttractionTypes[i];
      if (type.Invented || !type.Available || type.Hidden || !Matches(type.Overlay)) continue;
      park.AttractionTypes[i] = type with { Invented = true };
      Invented++;
      return;
    }
  }

  public override void Update(TimeSpan delta) {
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0) return;
    park.ResearchTimeSinceLastSpend += minutes;

    var now = clock.Now;
    var month = (now.Year * 12) + now.Month;
    if (lastMonth < 0) {
      lastMonth = month;
      return;
    }
    if (month == lastMonth) return;
    lastMonth = month;
    if (SpendMonth() > 0) park.ResearchTimeSinceLastSpend = 0;
  }
}
