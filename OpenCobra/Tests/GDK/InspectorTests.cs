// Inspector Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class InspectorTests {
  // A park with the given rides (optionally broken) and litter, fully wired.
  private sealed class Fixture {
    public Park Park { get; } = new();
    public ParkClock Clock { get; } = new();
    public ParkEconomy Economy { get; }
    public ParkLitter Litter { get; } = new();
    public ParkGuests Guests { get; }
    public ParkRides Rides { get; }
    public ParkStaff Staff { get; }
    public ParkInspector Inspector { get; }

    public Fixture(int rides = 0, bool broken = false, int litterPieces = 0) {
      for (var i = 0; i < rides; i++)
        Park.Rides.Add(new ParkRide("ride", $"Ride {i}", "test:anr", Column: 9, Row: 0,
          ArchiveState: broken ? 2 : 0));
      for (var x = 0; x < 10; x++) Park.Paths[(x, 0)] = new PathTile();
      for (var i = 0; i < litterPieces; i++) Litter.Drop(i, 0);
      Economy = new ParkEconomy(Park, Clock);
      Guests = new ParkGuests(Park, Clock, Economy);
      Rides = new ParkRides(Park, Clock, Guests, Economy);
      Staff = new ParkStaff(Park, Clock, Economy, Litter);
      Inspector = new ParkInspector(Park, Clock, Economy, Staff, Rides, Litter);
    }
  }

  [Test]
  public void Inspector_GradesThePark() {
    var fixture = new Fixture(rides: 1, broken: true, litterPieces: 20);

    Assert.That(fixture.Inspector.Evaluate(), Is.EqualTo(3), fixture.Inspector.Report);

    // Repair the ride, clean the paths and hire a handyman.
    Assert.That(fixture.Rides.Repair(0), Is.True);
    for (var i = 0; i < 20; i++) fixture.Litter.Clean(i, 0);
    fixture.Economy.Collect(ParkStaff.HireCost);
    Assert.That(fixture.Staff.Hire(), Is.True);

    Assert.That(fixture.Inspector.Evaluate(), Is.Zero, fixture.Inspector.Report);
  }

  [Test]
  public void Inspector_FinesOnItsDailyVisit() {
    var fixture = new Fixture(rides: 1, broken: true, litterPieces: 20);
    var cash = fixture.Economy.Cash;

    fixture.Inspector.Update(TimeSpan.Zero); // the day of loading is not inspected
    Assert.That(fixture.Inspector.Failed, Is.Zero);

    // The next day, after the inspector's hour.
    fixture.Clock.Update(TimeSpan.FromHours(25));
    fixture.Inspector.Update(TimeSpan.Zero);

    Assert.That(fixture.Inspector.Failed, Is.EqualTo(1));
    Assert.That(fixture.Inspector.Fines, Is.EqualTo(3 * ParkInspector.FinePerGrade));
    Assert.That(fixture.Economy.Cash, Is.EqualTo(cash - 3 * ParkInspector.FinePerGrade));
  }

  [Test]
  public void Inspector_PassesACleanStaffedPark() {
    var fixture = new Fixture();
    fixture.Economy.Collect(ParkStaff.HireCost);
    Assert.That(fixture.Staff.Hire(), Is.True);

    fixture.Inspector.Update(TimeSpan.Zero);
    fixture.Clock.Update(TimeSpan.FromHours(25));
    fixture.Inspector.Update(TimeSpan.Zero);

    Assert.That(fixture.Inspector.Passed, Is.EqualTo(1), fixture.Inspector.Report);
    Assert.That(fixture.Inspector.Fines, Is.Zero);
  }
}
