// Mechanics Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class MechanicsTests {
  private static Park NewPark() {
    var park = new Park();
    // A ride stored as down starts broken, and it stands at the end of the path.
    park.Rides.Add(new ParkRide("ride", "Ride 0", "test:anr", RunningCost: 80,
      Column: 9, Row: 0, TicketPrice: 100, ArchiveState: 2));
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new PathTile();
    return park;
  }

  [Test]
  public void Mechanic_RepairsABrokenRide() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var mechanics = new ParkMechanics(park, clock, economy, rides);

    Assert.That(rides.IsBroken(0), Is.True);
    economy.Collect(ParkMechanics.HireCost);
    Assert.That(mechanics.Hire(), Is.True);
    Assert.That(mechanics.Mechanics, Is.EqualTo(1));
    Assert.That(economy.Cash, Is.Zero, "hiring costs one month's wage");

    // The mechanic walks the path to the ride and repairs it.
    clock.Update(TimeSpan.FromSeconds(30));
    mechanics.Update(TimeSpan.Zero);

    Assert.That(rides.IsBroken(0), Is.False);
    Assert.That(mechanics.Repaired, Is.EqualTo(1));
    Assert.That(rides.Repairs, Is.EqualTo(1));
  }

  [Test]
  public void Mechanic_RepairsFromTheNearestPathTile() {
    var park = new Park();
    // The ride stands away from the path; the path tile closest to it is the repair spot.
    park.Rides.Add(new ParkRide("ride", "Ride 0", "test:anr", RunningCost: 80,
      Column: 9, Row: 5, TicketPrice: 100, ArchiveState: 2));
    for (var x = 0; x < 6; x++) park.Paths[(x, 0)] = new PathTile();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var mechanics = new ParkMechanics(park, clock, economy, rides);

    economy.Collect(ParkMechanics.HireCost);
    Assert.That(mechanics.Hire(), Is.True);
    // Five tiles to (5,0), then one minute to repair there.
    clock.Update(TimeSpan.FromSeconds(6));
    mechanics.Update(TimeSpan.Zero);

    Assert.That(mechanics.Repaired, Is.EqualTo(1));
    Assert.That(rides.IsBroken(0), Is.False);
  }

  [Test]
  public void Mechanic_InspectsARide() {
    var park = new Park();
    // A healthy ride at the end of the path still needs inspecting now and then.
    park.Rides.Add(new ParkRide("ride", "Ride 0", "test:anr", RunningCost: 80,
      Column: 9, Row: 0, TicketPrice: 100));
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new PathTile();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var mechanics = new ParkMechanics(park, clock, economy, rides);

    economy.Collect(ParkMechanics.HireCost);
    Assert.That(mechanics.Hire(), Is.True);
    // Walk the nine tiles to the ride, then one minute to inspect it.
    clock.Update(TimeSpan.FromSeconds(10));
    mechanics.Update(TimeSpan.Zero);

    Assert.That(mechanics.Inspections, Is.EqualTo(1));
    Assert.That(rides.WasInspected(0, ParkRides.InspectionFreshMinutes), Is.True);
  }

  [Test]
  public void Ride_InspectionGoesStale() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);

    Assert.That(rides.WasInspected(0, ParkRides.InspectionFreshMinutes), Is.False, "never inspected");
    rides.MarkInspected(0);
    Assert.That(rides.WasInspected(0, ParkRides.InspectionFreshMinutes), Is.True);

    clock.Update(TimeSpan.FromSeconds(ParkRides.InspectionFreshMinutes + 1));
    rides.Update(TimeSpan.Zero);
    Assert.That(rides.WasInspected(0, ParkRides.InspectionFreshMinutes), Is.False, "the inspection is old");
  }

  [Test]
  public void Mechanic_ServicesARideOnRequest() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var mechanics = new ParkMechanics(park, clock, economy, rides);

    // No mechanic on the payroll, no service.
    Assert.That(mechanics.ServiceNow(0), Is.False);
    Assert.That(rides.IsBroken(0), Is.True);

    economy.Collect(ParkMechanics.HireCost);
    Assert.That(mechanics.Hire(), Is.True);
    Assert.That(mechanics.ServiceNow(0), Is.True);
    Assert.That(rides.IsBroken(0), Is.False, "the broken ride is repaired");
    Assert.That(mechanics.Repaired, Is.EqualTo(1));
    Assert.That(mechanics.Inspections, Is.Zero, "a repair is not an inspection");

    // A healthy ride is inspected instead.
    Assert.That(mechanics.ServiceNow(0), Is.True);
    Assert.That(mechanics.Inspections, Is.EqualTo(1));
    Assert.That(rides.WasInspected(0, ParkRides.InspectionFreshMinutes), Is.True);
  }

  [Test]
  public void Mechanic_IsPaidMonthly() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var mechanics = new ParkMechanics(park, clock, economy, rides);

    economy.Collect(ParkMechanics.HireCost);
    Assert.That(mechanics.Hire(), Is.True);
    var cashAfterHire = economy.Cash;
    mechanics.Update(TimeSpan.Zero);

    // One real second is one in-game minute: a game day is 1440 seconds.
    clock.Update(TimeSpan.FromSeconds(1440));
    mechanics.Update(TimeSpan.Zero);
    Assert.That(mechanics.Wages, Is.Zero, "wages wait for the month boundary");

    clock.Update(TimeSpan.FromSeconds(44160));   // the rest of March, into April
    mechanics.Update(TimeSpan.Zero);

    Assert.That(mechanics.Wages, Is.EqualTo(ParkMechanics.WagePerMonth));
    Assert.That(economy.Cash, Is.EqualTo(cashAfterHire - ParkMechanics.WagePerMonth));
  }
}
