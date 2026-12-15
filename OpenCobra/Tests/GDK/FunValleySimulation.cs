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

  // The park as the Android head wires it: guests, rides and the ride queue.
  private static (ParkClock Clock, ParkGuests Guests, ParkRides Rides, RideQueue Queue)
    SystemsFor(Park park) {
    // Midday, inside the park's 07:00-02:00 opening hours.
    var clock = new ParkClock(new DateTime(2004, 3, 1, 12, 0, 0));
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var queue = new RideQueue(park, clock);
    guests.Access = (rideIndex, waiting) => queue.Access(rideIndex, waiting);
    guests.RideBoarded += rideIndex => queue.OnBoarded(rideIndex);
    guests.QueueAbandoned += rideIndex => queue.OnAbandoned(rideIndex);
    return (clock, guests, rides, queue);
  }

  // Runs the systems for a number of in-game hours (one real second is one
  // in-game minute, stepped in twos) and returns a signature of the end state.
  private static string Run(Park park, int hours) {
    var (clock, guests, rides, queue) = SystemsFor(park);
    for (var step = 0; step < hours * 30; step++) {
      clock.Update(TimeSpan.FromSeconds(2));
      guests.Update(TimeSpan.Zero);
      rides.Update(TimeSpan.Zero);
      queue.Update(TimeSpan.Zero);
    }
    return $"guests={guests.Guests.Count} riders={rides.Riders} income={rides.Income} " +
      $"onRide={guests.OnRides} leaving={guests.Leaving} " +
      $"wallet={guests.Guests.Sum(g => g.Wallet)} sat={guests.Guests.Sum(g => g.Satisfaction):F2}";
  }

  [Test]
  public void FunValley_GuestsRideItsRides() {
    using var dat = LoadFunValley();
    var park = new Park();
    park.LoadFrom(dat, Terrain.FromDat(dat));
    var (clock, guests, rides, queue) = SystemsFor(park);

    // Six in-game hours.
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

  [Test]
  public void FunValley_StaysConsistentForHalfADay() {
    using var dat = LoadFunValley();
    var park = new Park();
    park.LoadFrom(dat, Terrain.FromDat(dat));
    var (clock, guests, rides, queue) = SystemsFor(park);

    var problems = new List<string>();
    // Half a day, sampled every ten in-game minutes.
    for (var step = 0; step < 12 * 30; step++) {
      clock.Update(TimeSpan.FromSeconds(2));
      guests.Update(TimeSpan.Zero);
      rides.Update(TimeSpan.Zero);
      queue.Update(TimeSpan.Zero);
      if (step % 5 != 0) continue;
      foreach (var guest in guests.Guests) {
        if (!double.IsFinite(guest.Satisfaction) || !double.IsFinite(guest.Wallet) ||
            !double.IsFinite(guest.QueueMinutes) || !double.IsFinite(guest.OnRide))
          problems.Add($"guest {guest.Id} has a non-finite field");
        if (guest.Satisfaction is < 0 or > 100)
          problems.Add($"guest {guest.Id} satisfaction {guest.Satisfaction}");
        if (guest.QueueMinutes < 0) problems.Add($"guest {guest.Id} queue minutes {guest.QueueMinutes}");
        if (guest.Wallet < 0) problems.Add($"guest {guest.Id} wallet {guest.Wallet}");
      }
    }

    Assert.That(problems, Is.Empty, string.Join("; ", problems.Take(5)));
    Assert.That(guests.Guests, Is.Not.Empty);
    Assert.That(rides.Riders, Is.GreaterThan(0));
  }

  [Test]
  public void FunValley_HasNoInstantGoals() {
    using var dat = LoadFunValley();
    var park = new Park();
    park.LoadFrom(dat, Terrain.FromDat(dat));
    var clock = new ParkClock(new DateTime(2004, 3, 1, 12, 0, 0));
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var rating = new ParkRating(park, guests, clock);
    var goals = new ParkGoals(park, clock, guests, rides, rating, economy);

    clock.Update(TimeSpan.FromSeconds(60));
    goals.Update(TimeSpan.Zero);

    // The park's objectives carry no conditions, so there is nothing to complete.
    Assert.That(goals.Completed, Is.Empty);
  }

  [Test]
  public void FunValley_ItsMechanicsRepairDownRides() {
    using var dat = LoadFunValley();
    var park = new Park();
    park.LoadFrom(dat, Terrain.FromDat(dat));
    var (clock, guests, rides, queue) = SystemsFor(park);
    var mechanics = new ParkMechanics(park, clock, new ParkEconomy(park, clock), rides);
    foreach (var tile in park.Mechanics) mechanics.Adopt(tile.X, tile.Y);

    var down = Enumerable.Range(0, park.Rides.Count).Count(rides.IsBroken);
    Assert.That(mechanics.Mechanics, Is.EqualTo(20), "the park file's mechanics are on duty");
    Assert.That(down, Is.GreaterThan(0), "the park file has down rides");

    for (var step = 0; step < 180; step++) {
      clock.Update(TimeSpan.FromSeconds(2));
      guests.Update(TimeSpan.Zero);
      rides.Update(TimeSpan.Zero);
      queue.Update(TimeSpan.Zero);
      mechanics.Update(TimeSpan.Zero);
    }

    Assert.That(mechanics.Repaired, Is.GreaterThan(0),
      $"the park's mechanics repaired rides (got {mechanics.Repaired} of {down} down)");
  }

  [Test]
  public void FunValley_SavingDoesNotChangeTheSimulation() {
    using var dat = LoadFunValley();
    var park = new Park();
    park.LoadFrom(dat, Terrain.FromDat(dat));
    var direct = Run(park, 2);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      var reloaded = new Park();
      using (var saved = DatArchive.Load(path))
        reloaded.LoadFrom(saved, Terrain.FromDat(saved));
      Assert.That(Run(reloaded, 2), Is.EqualTo(direct),
        "a saved and reloaded park behaves exactly like the original");
    } finally {
      File.Delete(path);
    }
  }
}
