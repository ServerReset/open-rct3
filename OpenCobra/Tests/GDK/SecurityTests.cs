// Security Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class SecurityTests {
  private static Park NewPark() {
    var park = new Park();
    for (var x = 0; x < 20; x++) park.Paths[(x, 0)] = new PathTile();
    return park;
  }

  [Test]
  public void Guard_HiresAndWatchesNearbyTiles() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var security = new ParkSecurity(park, clock, economy);

    economy.Collect(ParkSecurity.HireCost);
    Assert.That(security.Hire(), Is.True);
    Assert.That(security.Guards, Is.EqualTo(1));
    Assert.That(economy.Cash, Is.Zero, "hiring costs one month's wage");
    Assert.That(security.IsGuarded(0, 0), Is.True);
    Assert.That(security.IsGuarded(ParkSecurity.GuardRadius, 0), Is.True, "the edge is covered");
    Assert.That(security.IsGuarded(ParkSecurity.GuardRadius + 1, 0), Is.False, "beyond the radius is not");
  }

  [Test]
  public void Guard_IsPaidMonthly() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var security = new ParkSecurity(park, clock, economy);

    economy.Collect(ParkSecurity.HireCost);
    Assert.That(security.Hire(), Is.True);
    var cashAfterHire = economy.Cash;
    security.Update(TimeSpan.Zero);

    // One real second is one in-game minute: a game day is 1440 seconds.
    clock.Update(TimeSpan.FromSeconds(1440));
    security.Update(TimeSpan.Zero);
    Assert.That(security.Wages, Is.Zero, "wages wait for the month boundary");

    clock.Update(TimeSpan.FromSeconds(44160));   // the rest of March, into April
    security.Update(TimeSpan.Zero);

    Assert.That(security.Wages, Is.EqualTo(ParkSecurity.WagePerMonth));
    Assert.That(economy.Cash, Is.EqualTo(cashAfterHire - ParkSecurity.WagePerMonth));
  }
}
