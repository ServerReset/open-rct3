// Patrol Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class PatrolTests {
  private static Park NewPark() {
    var park = new Park();
    for (var x = 0; x < 30; x++) park.Paths[(x, 0)] = new PathTile();
    return park;
  }

  // Farthest down the path the handyman gets in an hour, with or without an area.
  private static int RunHandyman(int patrolX) {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var staff = new ParkStaff(park, clock, economy, new ParkLitter());
    economy.Collect(ParkStaff.HireCost);
    Assert.That(staff.Hire(), Is.True);
    if (patrolX >= 0) Assert.That(staff.SetPatrol(0, patrolX, 0), Is.True);
    var farthest = 0;
    for (var i = 0; i < 60; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      staff.Update(TimeSpan.Zero);
      farthest = Math.Max(farthest, staff.Positions[0].X);
    }
    return farthest;
  }

  // Farthest down the path the guard gets in an hour, with or without an area.
  private static int RunGuard(int patrolX) {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var security = new ParkSecurity(park, clock, economy);
    economy.Collect(ParkSecurity.HireCost);
    Assert.That(security.Hire(), Is.True);
    if (patrolX >= 0) Assert.That(security.SetPatrol(0, patrolX, 0), Is.True);
    var farthest = 0;
    for (var i = 0; i < 60; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      security.Update(TimeSpan.Zero);
      farthest = Math.Max(farthest, security.Positions[0].X);
    }
    return farthest;
  }

  // Farthest down the path the entertainer gets in an hour, with or without an area.
  private static int RunEntertainer(int patrolX) {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var entertainers = new ParkEntertainers(park, clock, economy);
    economy.Collect(ParkEntertainers.HireCost);
    Assert.That(entertainers.Hire(), Is.True);
    if (patrolX >= 0) Assert.That(entertainers.SetPatrol(0, patrolX, 0), Is.True);
    var farthest = 0;
    for (var i = 0; i < 60; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      entertainers.Update(TimeSpan.Zero);
      farthest = Math.Max(farthest, entertainers.Positions[0].X);
    }
    return farthest;
  }

  [Test]
  public void Handyman_StaysInsideItsPatrolArea() {
    Assert.That(RunHandyman(patrolX: -1), Is.GreaterThan(ParkStaff.PatrolRadius),
      "wandering leaves the area");
    Assert.That(RunHandyman(patrolX: 0), Is.LessThanOrEqualTo(ParkStaff.PatrolRadius));
  }

  [Test]
  public void Staff_SnapshotListsEveryoneOnThePayroll() {
    var park = NewPark();
    park.Rides.Add(new ParkRide("stall", "Burger", "test:shp", Column: 4, Row: 1));
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var staff = new ParkStaff(park, clock, economy, new ParkLitter());
    Assert.That(staff.Staff, Is.Empty);

    economy.Collect(ParkStaff.HireCost * 2);
    Assert.That(staff.Hire(), Is.True);
    Assert.That(staff.SetPatrol(0, 7, 0), Is.True);
    Assert.That(staff.HireVendor(0), Is.True);

    var snapshot = staff.Staff;
    Assert.That(snapshot, Has.Count.EqualTo(2));
    Assert.That(snapshot[0].Role, Is.EqualTo("Handyman"));
    Assert.That(snapshot[0].PatrolX, Is.EqualTo(7));
    Assert.That(snapshot[0].WagePerMonth, Is.EqualTo(ParkStaff.WagePerMonth));
    Assert.That(snapshot[1].Role, Is.EqualTo("Vendor"));
    Assert.That(snapshot[1].RideIndex, Is.Zero);
    Assert.That(snapshot[1].X, Is.EqualTo(4), "the vendor stands at the stall");
  }

  [Test]
  public void Staff_SnapshotsCoverEveryService() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var security = new ParkSecurity(park, clock, economy);
    var entertainers = new ParkEntertainers(park, clock, economy);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var mechanics = new ParkMechanics(park, clock, economy, rides);

    economy.Collect(ParkSecurity.HireCost + ParkEntertainers.HireCost + ParkMechanics.HireCost);
    Assert.That(security.Hire(), Is.True);
    Assert.That(security.SetPatrol(0, 3, 0), Is.True);
    Assert.That(entertainers.Hire(), Is.True);
    Assert.That(mechanics.Hire(), Is.True);

    Assert.That(security.Staff[0].Role, Is.EqualTo("Guard"));
    Assert.That(security.Staff[0].PatrolX, Is.EqualTo(3));
    Assert.That(security.Staff[0].WagePerMonth, Is.EqualTo(ParkSecurity.WagePerMonth));
    Assert.That(security.Staff[0].Service, Is.EqualTo("Security"));
    Assert.That(security.Staff[0].Index, Is.Zero);
    Assert.That(entertainers.Staff[0].Role, Is.EqualTo("Entertainer"));
    Assert.That(entertainers.Staff[0].WagePerMonth, Is.EqualTo(ParkEntertainers.WagePerMonth));
    Assert.That(entertainers.Staff[0].Service, Is.EqualTo("Entertainers"));
    Assert.That(mechanics.Staff[0].Role, Is.EqualTo("Mechanic"));
    Assert.That(mechanics.Staff[0].X, Is.GreaterThanOrEqualTo(0));
    Assert.That(mechanics.Staff[0].WagePerMonth, Is.EqualTo(ParkMechanics.WagePerMonth));
    Assert.That(mechanics.Staff[0].Service, Is.EqualTo("Mechanics"));
  }

  [Test]
  public void Staff_FiresTheChosenMember() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var staff = new ParkStaff(park, clock, economy, new ParkLitter());
    economy.Collect(ParkStaff.HireCost * 2);
    Assert.That(staff.Hire(), Is.True);
    Assert.That(staff.Hire(), Is.True);
    Assert.That(staff.FireAt(1), Is.True, "the second handyman goes");
    Assert.That(staff.Handymen, Is.EqualTo(1));
    Assert.That(staff.FireAt(5), Is.False);
  }

  [Test]
  public void Guard_StaysInsideItsPatrolArea() {
    Assert.That(RunGuard(patrolX: -1), Is.GreaterThan(ParkSecurity.PatrolRadius),
      "wandering leaves the area");
    Assert.That(RunGuard(patrolX: 0), Is.LessThanOrEqualTo(ParkSecurity.PatrolRadius));
  }

  [Test]
  public void Entertainer_StaysInsideItsPatrolArea() {
    Assert.That(RunEntertainer(patrolX: -1), Is.GreaterThan(ParkEntertainers.PatrolRadius),
      "wandering leaves the area");
    Assert.That(RunEntertainer(patrolX: 0), Is.LessThanOrEqualTo(ParkEntertainers.PatrolRadius));
  }
}
