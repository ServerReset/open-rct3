// Shops Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class ShopsTests {
  private static Park NewPark() {
    var park = new Park();
    park.Rides.Add(new ParkRide("stall", "Food", "test:anr", Column: 2, Row: 0, TicketPrice: 50));
    park.Rides.Add(new ParkRide("ride", "Ride", "test:anr", Column: 6, Row: 0));
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new PathTile();
    return park;
  }

  [Test]
  public void Shops_StallsStartStockedAndRunOut() {
    var park = NewPark();
    var shops = new ParkShops(park, new ParkClock());

    Assert.That(shops.CanServe(0), Is.True);
    Assert.That(shops.CanServe(1), Is.True, "rides are not shops");
    for (var i = 0; i < ParkShops.InitialStock; i++) shops.OnSold(0);

    Assert.That(shops.Sold, Is.EqualTo(ParkShops.InitialStock));
    Assert.That(shops.StockOf(0), Is.Zero);
    Assert.That(shops.CanServe(0), Is.False, "an empty stall serves nobody");
  }

  [Test]
  public void Shops_StallsRestockOverTime() {
    var park = NewPark();
    var clock = new ParkClock();
    var shops = new ParkShops(park, clock);
    for (var i = 0; i < ParkShops.InitialStock; i++) shops.OnSold(0);
    Assert.That(shops.CanServe(0), Is.False);

    clock.Update(TimeSpan.FromSeconds(5));
    shops.Update(TimeSpan.Zero);

    Assert.That(shops.Restocked, Is.GreaterThan(0));
    Assert.That(shops.CanServe(0), Is.True);
  }

  [Test]
  public void Shops_HandymanNearbyDoublesRestocking() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var staff = new ParkStaff(park, clock, economy, new ParkLitter());
    var lonely = new ParkShops(park, clock);
    var helped = new ParkShops(park, clock, staff);

    economy.Collect(ParkStaff.HireCost);
    Assert.That(staff.Hire(), Is.True); // starts on the first path tile, next to the stall
    for (var i = 0; i < ParkShops.InitialStock; i++) {
      lonely.OnSold(0);
      helped.OnSold(0);
    }

    clock.Update(TimeSpan.FromSeconds(5));
    lonely.Update(TimeSpan.Zero);
    helped.Update(TimeSpan.Zero);

    Assert.That(lonely.Restocked, Is.GreaterThan(0));
    Assert.That(helped.Restocked, Is.GreaterThan(lonely.Restocked), "a handyman nearby doubles it");
  }

  [Test]
  public void Shops_LowStallsUseTheNearestPathTile() {
    var park = new Park();
    // The stall stands four tiles off the path; handymen can only reach the path.
    park.Rides.Add(new ParkRide("stall", "Food", "test:anr", Column: 5, Row: 4));
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new PathTile();
    var shops = new ParkShops(park, new ParkClock());
    shops.OnSold(0);

    Assert.That(shops.LowStalls, Does.Contain((5, 0)));
  }

  [Test]
  public void Shops_HandymanWalksToAStallThatNeedsStock() {
    var park = new Park();
    park.Rides.Add(new ParkRide("stall", "Food", "test:anr", Column: 9, Row: 0, TicketPrice: 50));
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new PathTile();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var staff = new ParkStaff(park, clock, economy, new ParkLitter());
    var shops = new ParkShops(park, clock, staff);
    staff.RestockTiles = () => shops.LowStalls;

    economy.Collect(ParkStaff.HireCost);
    Assert.That(staff.Hire(), Is.True); // starts at (0,0), nine tiles from the stall
    for (var i = 0; i < ParkShops.InitialStock; i++) shops.OnSold(0);

    // The handyman walks the path to the stall.
    var closest = 0;
    for (var i = 0; i < 12; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      staff.Update(TimeSpan.Zero);
      shops.Update(TimeSpan.Zero);
      closest = Math.Max(closest, staff.Positions[0].X);
    }

    Assert.That(closest, Is.EqualTo(9), "the handyman reached the stall");
  }
}
