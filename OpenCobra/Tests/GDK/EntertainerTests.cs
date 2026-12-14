// Entertainer Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class EntertainerTests {
  private static Park NewPark() {
    var park = new Park();
    for (var x = 0; x < 20; x++) park.Paths[(x, 0)] = new PathTile();
    return park;
  }

  [Test]
  public void Entertainer_HiresAndCheersNearbyGuests() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var entertainers = new ParkEntertainers(park, clock, economy);

    economy.Collect(ParkEntertainers.HireCost);
    Assert.That(entertainers.Hire(), Is.True);
    Assert.That(entertainers.Entertainers, Is.EqualTo(1));
    Assert.That(economy.Cash, Is.Zero, "hiring costs one month's wage");
    Assert.That(entertainers.BonusAt(0, 0), Is.EqualTo(ParkEntertainers.BonusPerMinute));
    Assert.That(entertainers.BonusAt(ParkEntertainers.Radius, 0),
      Is.EqualTo(ParkEntertainers.BonusPerMinute), "the edge is covered");
    Assert.That(entertainers.BonusAt(ParkEntertainers.Radius + 1, 0), Is.Zero, "beyond the radius is not");
  }

  [Test]
  public void Entertainer_IsPaidMonthly() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var entertainers = new ParkEntertainers(park, clock, economy);

    economy.Collect(ParkEntertainers.HireCost);
    Assert.That(entertainers.Hire(), Is.True);
    var cashAfterHire = economy.Cash;
    entertainers.Update(TimeSpan.Zero);

    // One real second is one in-game minute: a game day is 1440 seconds.
    clock.Update(TimeSpan.FromSeconds(1440));
    entertainers.Update(TimeSpan.Zero);
    Assert.That(entertainers.Wages, Is.Zero, "wages wait for the month boundary");

    clock.Update(TimeSpan.FromSeconds(44160));   // the rest of March, into April
    entertainers.Update(TimeSpan.Zero);

    Assert.That(entertainers.Wages, Is.EqualTo(ParkEntertainers.WagePerMonth));
    Assert.That(economy.Cash, Is.EqualTo(cashAfterHire - ParkEntertainers.WagePerMonth));
  }
}
