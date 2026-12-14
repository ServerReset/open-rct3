// Ride Queue Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class RideQueueTests {
  private static Park NewPark(string kind = "ride") {
    var park = new Park();
    park.Rides.Add(new ParkRide(kind, "Ride 0", "test:anr", CarsPerTrain: 1, Trains: 1));
    return park;
  }

  [Test]
  public void Queue_LimitsBoardingPerDispatch() {
    var park = NewPark();
    var clock = new ParkClock();
    var queue = new RideQueue(park, clock);
    var seats = queue.SeatsFor(0);
    Assert.That(seats, Is.EqualTo(RideQueue.RidersPerCar));

    for (var i = 0; i < seats; i++) {
      Assert.That(queue.CanBoard(0), Is.True, $"rider {i} fits");
      queue.OnBoarded(0);
    }
    Assert.That(queue.CanBoard(0), Is.False, "the train is full");
    Assert.That(queue.Boardings, Is.EqualTo(seats));
    Assert.That(queue.TurnedAway, Is.EqualTo(1));

    // The next dispatch seats another train.
    clock.Update(TimeSpan.FromSeconds(RideQueue.DispatchMinutes));
    queue.Update(TimeSpan.Zero);
    Assert.That(queue.CanBoard(0), Is.True);
  }

  [Test]
  public void Queue_ServesStallsImmediately() {
    var park = NewPark(kind: "stall");
    var clock = new ParkClock();
    var queue = new RideQueue(park, clock);

    for (var i = 0; i < 50; i++) {
      Assert.That(queue.CanBoard(0), Is.True);
      queue.OnBoarded(0);
    }
  }
}
