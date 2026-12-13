// Park Objective
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
using System.Collections.Generic;
namespace OpenRCT3.Simulation;

/// <summary>
/// One condition of a park's scenario goal.
/// </summary>
/// <param name="Type">Condition type, e.g. <c>ParkGuestsCondition</c>.</param>
/// <param name="Value">The target value.</param>
/// <param name="HeldMonths">Months the value must be sustained, or 0.</param>
public sealed record ParkGoalCondition(string Type, long Value, int HeldMonths);

/// <summary>
/// A scenario goal for one difficulty, with its prize and conditions.
/// </summary>
/// <param name="Difficulty">0 apprentice, 1 entrepreneur, 2 tycoon.</param>
/// <param name="Prize">Prize id.</param>
/// <param name="Conditions">The conditions to meet.</param>
public sealed record ParkObjective(int Difficulty, int Prize, List<ParkGoalCondition> Conditions);
