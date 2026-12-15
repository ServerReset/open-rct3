// Queue Line Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class QueueLineTests {
  // A path leading to a queue line, whose head is next to the ride.
  private static Park NewPark() {
    var park = new Park();
    park.Rides.Add(new ParkRide("ride", "Ride", "test:anr", Column: 9, Row: 0, TicketPrice: 100));
    for (var x = 0; x < 3; x++) park.Paths[(x, 0)] = new PathTile();
    var tiles = new List<(int X, int Y)>();
    for (var x = 8; x >= 3; x--) {
      tiles.Add((x, 0));
      park.Paths[(x, 0)] = new PathTile { IsQueue = true };
    }
    park.QueueLines.Add(new ParkQueueLine(0, tiles[0], tiles.Count, tiles));
    return park;
  }

  [Test]
  public void Guests_JoinTheQueueLineOnItsTiles() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy) { Access = (_, _) => RideAccess.Wait };

    for (var i = 0; i < 120; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
    }

    var inLine = guests.Guests.Where(guest => guest.QueueRide == 0).ToList();
    Assert.That(inLine, Is.Not.Empty, "guests walk to the queue and join it");
    Assert.That(inLine.All(guest => park.QueueLines[0].Tiles.Contains((guest.TileX, guest.TileY))),
      Is.True, "queued guests stand on queue tiles");
    Assert.That(inLine.Count, Is.LessThanOrEqualTo(park.QueueLines[0].Size),
      "the line holds no more guests than its size");
  }

  [Test]
  public void Guests_AtTheHeadBoard() {
    var park = NewPark();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var queue = new RideQueue(park, clock);
    guests.Access = (rideIndex, waiting) => queue.Access(rideIndex, waiting);
    guests.RideBoarded += rideIndex => queue.OnBoarded(rideIndex);

    for (var i = 0; i < 120; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
      queue.Update(TimeSpan.Zero);
      rides.Update(TimeSpan.Zero);
    }

    Assert.That(rides.StatsFor(0).Riders, Is.GreaterThan(0), "the head of the line boards");
    Assert.That(queue.Boardings, Is.GreaterThan(0));
  }
}
