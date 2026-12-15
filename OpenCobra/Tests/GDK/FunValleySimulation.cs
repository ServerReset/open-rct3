// Fun Valley Simulation
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
//
// Runs the real Fun Valley park through the guest and ride systems, the way
// the Android head wires them, and checks the park actually operates.

using NUnit.Framework;
using OpenCobra.OVL.Files;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class FunValleySimulation {
  private static DatArchive LoadFunValley() {
    var assembly = typeof(FunValleySimulation).Assembly;
    var resource = assembly.GetManifestResourceNames()
      .First(name => name.EndsWith("Fun Valley Amusment park.dat"));
    var path = Path.GetTempFileName();
    using (var file = File.Create(path)) assembly.GetManifestResourceStream(resource)!.CopyTo(file);
    return DatArchive.Load(path);
  }

  [Test]
  public void FunValley_GuestsRideItsRides() {
    using var dat = LoadFunValley();
    var park = new Park();
    park.LoadFrom(dat, Terrain.FromDat(dat));
    // Midday, inside the park's 07:00-02:00 opening hours.
    var clock = new ParkClock(new DateTime(2004, 3, 1, 12, 0, 0));
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var queue = new RideQueue(park, clock);
    guests.Access = (rideIndex, waiting) => queue.Access(rideIndex, waiting);
    guests.RideBoarded += rideIndex => queue.OnBoarded(rideIndex);
    guests.QueueAbandoned += rideIndex => queue.OnAbandoned(rideIndex);

    // Six in-game hours: one real second is one in-game minute, stepped in twos.
    for (var step = 0; step < 180; step++) {
      clock.Update(TimeSpan.FromSeconds(2));
      guests.Update(TimeSpan.Zero);
      rides.Update(TimeSpan.Zero);
      queue.Update(TimeSpan.Zero);
    }

    Assert.That(guests.Guests, Is.Not.Empty, "the park keeps its guests");
    Assert.That(rides.Riders, Is.GreaterThan(100),
      $"the park's rides served riders (got {rides.Riders})");
    Assert.That(rides.Income, Is.GreaterThan(0), "riders pay for their rides");
    Assert.That(guests.OnRides, Is.GreaterThan(0), "some guests are on a ride right now");
    Assert.That(guests.Guests.Where(g => g.QueueRide < 0).All(g => g.QueueMinutes == 0), Is.True,
      "queue time only counts while queuing");
  }
}
