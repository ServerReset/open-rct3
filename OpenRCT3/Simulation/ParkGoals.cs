// Park Goals
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Checks the scenario objectives against the live park and marks them complete.
/// </summary>
/// <remarks>
/// A condition is met when the current value reaches its target; conditions with
/// a hold time must stay met for that many in-game months. Each difficulty's
/// objective completes once all of its conditions are met at the same time.
/// </remarks>
public class ParkGoals(Park park, ParkClock clock, ParkGuests guests, ParkRides rides,
  ParkRating rating, ParkEconomy economy) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  private readonly Dictionary<ParkObjective, int[]> heldMonths = [];
  private int lastMonth = -1;

  /// <summary>Objectives that have been met.</summary>
  public List<ParkObjective> Completed { get; } = [];
  /// <summary>Raised with the objective when it is completed.</summary>
  public event Action<ParkObjective>? CompletedObjective;

  /// <summary>The current value a condition compares against, or null when the type is unknown.</summary>
  public long? CurrentFor(ParkGoalCondition condition) => condition.Type switch {
    "ParkGuestsCondition" => guests.Count,
    "ParkRatingCondition" => (long)rating.Rating,
    "RideIncomeCondition" => rides.Income,
    "ParkValueCondition" => economy.Cash,
    // Repaying the loan takes no value field: -1 while anything is owed, 0 after.
    "RepayLoanCondition" => economy.Loan <= 0 ? 0 : -1,
    // The stalls' takings stand in for the shops' profit.
    "ShopProfitCondition" => ShopIncome(),
    // Coasters means tracked rides; its target comes from CmpVal, read as Value.
    "CoasterCondition" => park.Rides.Count(ride => ride.Kind == "coaster"),
    _ => null
  };

  // Money the park's stalls have taken since the park loaded.
  private long ShopIncome() {
    var income = 0L;
    for (var i = 0; i < park.Rides.Count; i++)
      if (park.Rides[i].Kind == "stall") income += rides.StatsFor(i).Income;
    return income;
  }

  /// <summary>Whether one condition's target is reached right now.</summary>
  public bool IsMet(ParkGoalCondition condition) =>
    CurrentFor(condition) is { } current && current >= condition.Value;

  /// <summary>How many months of the hold time a condition has accumulated.</summary>
  public int HeldFor(ParkObjective objective, ParkGoalCondition condition) {
    if (!heldMonths.TryGetValue(objective, out var held)) return 0;
    var index = objective.Conditions.IndexOf(condition);
    return index >= 0 && index < held.Length ? held[index] : 0;
  }

  public override void Update(TimeSpan delta) {
    var now = clock.Now;
    var month = (now.Year * 12) + now.Month;
    if (lastMonth < 0) lastMonth = month;
    var monthPassed = month != lastMonth;
    lastMonth = month;

    foreach (var objective in park.Objectives) {
      if (Completed.Contains(objective)) continue;
      // An objective with no conditions has nothing to achieve; it never completes.
      if (objective.Conditions.Count == 0) continue;
      if (!heldMonths.TryGetValue(objective, out var held)) {
        held = new int[objective.Conditions.Count];
        heldMonths[objective] = held;
      }
      var allMet = true;
      for (var i = 0; i < objective.Conditions.Count; i++) {
        var condition = objective.Conditions[i];
        if (!IsMet(condition)) {
          held[i] = 0;
          allMet = false;
          continue;
        }
        // Conditions with a hold time only count a month once it has passed.
        if (condition.HeldMonths > 0) {
          if (monthPassed) held[i]++;
          if (held[i] < condition.HeldMonths) allMet = false;
        }
      }
      if (!allMet) continue;
      Completed.Add(objective);
      CompletedObjective?.Invoke(objective);
    }
  }
}
