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
      Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.Board), $"rider {i} fits");
      queue.OnBoarded(0);
    }
    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.Wait),
      "the train is full, join the queue");
    Assert.That(queue.WaitingFor(0), Is.EqualTo(1));

    // The next dispatch seats another train, and the waiting guest boards.
    clock.Update(TimeSpan.FromSeconds(RideQueue.DispatchMinutes));
    queue.Update(TimeSpan.Zero);
    Assert.That(queue.Access(0, waiting: true), Is.EqualTo(RideAccess.Board));
    Assert.That(queue.WaitingFor(0), Is.Zero, "boarding leaves the queue");
  }

  [Test]
  public void Queue_EstimatesTheWaitFromSeatsAhead() {
    var park = NewPark();
    var clock = new ParkClock();
    var queue = new RideQueue(park, clock);
    var seats = queue.SeatsFor(0);

    Assert.That(queue.WaitMinutes(0), Is.Zero, "an empty queue waits for nothing");

    // Fill the current dispatch, then everyone after has to wait for one.
    for (var i = 0; i < seats; i++) {
      queue.Access(0, waiting: false);
      queue.OnBoarded(0);
    }
    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.Wait));
    Assert.That(queue.WaitMinutes(0), Is.EqualTo(RideQueue.DispatchMinutes),
      "one guest waits out one dispatch");

    // A full extra batch of seats ahead adds another dispatch of wait.
    for (var i = 0; i < seats; i++) queue.Access(0, waiting: false);
    Assert.That(queue.WaitMinutes(0), Is.EqualTo(RideQueue.DispatchMinutes * 2));

    // Stalls serve on the spot.
    var stallPark = NewPark("stall");
    Assert.That(new RideQueue(stallPark, clock).WaitMinutes(0), Is.Zero);
  }

  [Test]
  public void Queue_EstimatesTheHourlyCapacity() {
    var park = NewPark();
    var queue = new RideQueue(park, new ParkClock());
    // One car of four seats, dispatched every five minutes.
    Assert.That(queue.RidersPerHour(0), Is.EqualTo(RideQueue.RidersPerCar * 12.0));

    park.Rides[0] = park.Rides[0] with { CarsPerTrain = 2, Trains = 2 };
    Assert.That(queue.RidersPerHour(0), Is.EqualTo(RideQueue.RidersPerCar * 4 * 12.0),
      "more cars and trains serve more riders");
    Assert.That(queue.RidersPerHour(9), Is.Zero, "there is no such ride");
  }

  [Test]
  public void Queue_HandlesRidesBuiltLater() {
    var park = NewPark();
    var clock = new ParkClock();
    var queue = new RideQueue(park, clock);
    // The Ride tool adds rides while the park runs.
    park.Rides.Add(new ParkRide("ride", "Late", "test:anr", CarsPerTrain: 1, Trains: 1));

    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.Board));
    queue.OnBoarded(0);
    Assert.That(queue.WaitMinutes(0), Is.Zero);
    Assert.That(queue.RidersPerHour(0), Is.GreaterThan(0));
  }

  [Test]
  public void Queue_UsesTheParksQueueLineCapacity() {
    var park = NewPark();
    park.QueueLines.Add(new ParkQueueLine(0, (0, 0), 2, [(0, 0)]));
    var clock = new ParkClock();
    var queue = new RideQueue(park, clock);
    Assert.That(queue.QueueCapacity(0), Is.EqualTo(2));

    // Fill the train so nobody can board any more.
    for (var i = 0; i < queue.SeatsFor(0); i++) {
      Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.Board));
      queue.OnBoarded(0);
    }
    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.Wait));
    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.Wait));
    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.GiveUp), "the queue is full");
    Assert.That(queue.TurnedAway, Is.EqualTo(1));
    Assert.That(queue.WaitingFor(0), Is.EqualTo(2));
  }

  [Test]
  public void Queue_ClosesRidesInAStorm() {
    var park = NewPark();
    var clock = new ParkClock();
    var queue = new RideQueue(park, clock) { RidesClosed = () => true };

    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.GiveUp));
    Assert.That(queue.ClosedForWeather, Is.EqualTo(1));
  }

  [Test]
  public void Queue_StopsServingAClosedRide() {
    var park = NewPark();
    var queue = new RideQueue(park, new ParkClock());

    queue.SetClosed(0, true);
    Assert.That(queue.IsClosed(0), Is.True);
    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.GiveUp));
    Assert.That(queue.ClosedByPark, Is.EqualTo(1));
    Assert.That(queue.WaitingFor(0), Is.Zero, "nobody joins a closed ride's queue");

    queue.SetClosed(0, false);
    Assert.That(queue.IsClosed(0), Is.False);
    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.Board),
      "reopening serves again");
  }

  [Test]
  public void Queue_ClosesStallsToo() {
    var park = NewPark(kind: "stall");
    var queue = new RideQueue(park, new ParkClock());
    queue.SetClosed(0, true);
    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.GiveUp));
  }

  [Test]
  public void Queue_IgnoresClosingARideThatIsNotThere() {
    var park = NewPark();
    var queue = new RideQueue(park, new ParkClock());
    queue.SetClosed(9, true);
    Assert.That(queue.IsClosed(9), Is.False);
  }

  [Test]
  public void Queue_KeepsStallsOpenInAStorm() {
    var park = NewPark(kind: "stall");
    var clock = new ParkClock();
    var queue = new RideQueue(park, clock) { RidesClosed = () => true };

    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.Board));
  }

  [Test]
  public void Queue_KeepsIndoorRidesOpenInAStorm() {
    var park = new Park();
    park.Rides.Add(new ParkRide("ride", "Indoor", "test:anr", UnderCover: true));
    var clock = new ParkClock();
    var queue = new RideQueue(park, clock) { RidesClosed = () => true };

    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.Board));
  }

  [Test]
  public void Queue_ClosesEmptyStalls() {
    var park = NewPark(kind: "stall");
    var clock = new ParkClock();
    var queue = new RideQueue(park, clock) { StallOpen = _ => false };

    Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.GiveUp));
  }

  [Test]
  public void Queue_ServesStallsImmediately() {
    var park = NewPark(kind: "stall");
    var clock = new ParkClock();
    var queue = new RideQueue(park, clock);

    for (var i = 0; i < 50; i++) {
      Assert.That(queue.Access(0, waiting: false), Is.EqualTo(RideAccess.Board));
      queue.OnBoarded(0);
    }
  }
}
