// Park Economy
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;
using System.Linq;

namespace OpenRCT3.Simulation;

/// <summary>
/// Charges the park's monthly costs: loan interest and ride upkeep.
/// </summary>
/// <remarks>
/// Runs once per in-game month, driven by <see cref="ParkClock"/>.
/// Interest is charged monthly at a twelfth of the park file's annual rate.
/// </remarks>
public class ParkEconomy(Park park, ParkClock clock) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  private int lastMonth = -1;

  /// <summary>Game money units per dollar, as the reference tooling displays them.</summary>
  public const int UnitsPerDollar = 100;

  /// <summary>The park's cash after the charges applied so far, in game units.</summary>
  public long Cash { get; private set; } = park.Cash;
  /// <summary>The park's cash in dollars.</summary>
  public double CashDollars => Cash / (double)UnitsPerDollar;
  /// <summary>Outstanding loan principal.</summary>
  public long Loan { get; private set; } = park.Loan;
  /// <summary>Most the park may owe at once.</summary>
  public long MaxLoan => park.MaxLoan;
  /// <summary>The interest charged at the last month boundary.</summary>
  public long LastInterest { get; private set; }
  /// <summary>The ride upkeep charged at the last month boundary.</summary>
  public long LastUpkeep { get; private set; }
  /// <summary>Number of month boundaries processed.</summary>
  public int MonthsProcessed { get; private set; }

  /// <summary>Adds income (e.g. entrance fees) to the park's cash.</summary>
  public void Collect(long amount) => Cash += amount;

  /// <summary>Takes a cost (e.g. staff wages) out of the park's cash.</summary>
  public void Charge(long amount) => Cash -= amount;

  /// <summary>
  /// Borrows against the park's loan limit, adding the money to its cash.
  /// </summary>
  /// <returns>False when the amount is not positive or would exceed <see cref="MaxLoan"/>.</returns>
  public bool TakeLoan(long amount) {
    if (amount <= 0 || Loan + amount > MaxLoan) return false;
    Loan += amount;
    Cash += amount;
    return true;
  }

  /// <summary>
  /// Pays part of the loan back from the park's cash.
  /// </summary>
  /// <returns>False when there is nothing to repay or the park cannot pay it.</returns>
  public bool RepayLoan(long amount) {
    amount = Math.Min(amount, Loan);
    if (amount <= 0 || Cash < amount) return false;
    Loan -= amount;
    Cash -= amount;
    return true;
  }

  public override void Update(TimeSpan delta) {
    var now = clock.Now;
    var month = (now.Year * 12) + now.Month;
    if (lastMonth < 0) {
      lastMonth = month;
      return;
    }
    if (month == lastMonth) return;
    lastMonth = month;
    MonthsProcessed++;

    LastInterest = (long)Math.Round(Loan * (park.InterestRate / 100.0) / 12.0);
    LastUpkeep = park.Rides.Sum(ride => (long)ride.RunningCost);
    Cash -= LastInterest + LastUpkeep;
  }
}
