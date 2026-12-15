// RideCarsTests
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class RideCarsTests {
  private static Park ParkWith(params ParkTrackPiece[] pieces) {
    var park = new Park();
    foreach (var piece in pieces) park.TrackPieces.Add(piece);
    return park;
  }

  private static ParkTrackPiece Piece(ulong ride, int column, int row, float height = 0) =>
    new("straight:tks", ride, column, row, height, 0, 0);

  [Test]
  public void OrdersPiecesNearestFirstFromTheFirstPiece() {
    // Pieces are stored out of order: (10,0) is far from the start, (2,0) next to it.
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 10, 0), Piece(7, 2, 0));
    var cars = new RideCars(park);
    cars.Start();

    var circuit = cars.CircuitFor(7);
    Assert.That(circuit.Count, Is.EqualTo(3));
    Assert.That(circuit[0], Is.EqualTo(new Vector3(0, 0, 0)));
    Assert.That(circuit[1], Is.EqualTo(new Vector3(2, 0, 0)));
    Assert.That(circuit[2], Is.EqualTo(new Vector3(10, 0, 0)));
  }

  [Test]
  public void CarAdvancesAtTheConfiguredSpeed() {
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 100, 0));
    var cars = new RideCars(park, speed: 10f);
    cars.Start();

    cars.Update(TimeSpan.FromSeconds(2));

    Assert.That(cars.DistanceFor(7), Is.EqualTo(20f).Within(0.01f));
    var car = cars.Cars.First(c => c.Car == 0);
    Assert.That(car.RideId, Is.EqualTo(7uL));
    Assert.That(car.Position.X, Is.EqualTo(20f).Within(0.01f));
  }

  [Test]
  public void TrainLengthComesFromTheRide() {
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 100, 0));
    park.Rides.Add(new ParkRide("coaster", "Coaster", "test:anr", ObjectId: 7, CarsPerTrain: 2));
    var cars = new RideCars(park);

    Assert.That(cars.Cars.Count(car => car.RideId == 7), Is.EqualTo(2));
  }

  [Test]
  public void EachRideUsesItsOwnTrainLength() {
    var park = ParkWith(
      Piece(7, 0, 0), Piece(7, 100, 0),
      Piece(9, 0, 50), Piece(9, 100, 50));
    park.Rides.Add(new ParkRide("coaster", "Two", "test:anr", ObjectId: 7, CarsPerTrain: 2));
    park.Rides.Add(new ParkRide("coaster", "Four", "test:anr", ObjectId: 9, CarsPerTrain: 4));
    var cars = new RideCars(park);

    Assert.That(cars.Cars.Count(car => car.RideId == 7), Is.EqualTo(2));
    Assert.That(cars.Cars.Count(car => car.RideId == 9), Is.EqualTo(4));
  }

  [Test]
  public void TrainsAreSpreadAroundTheCircuit() {
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 100, 0)); // 200 m circuit
    park.Rides.Add(new ParkRide("coaster", "Two trains", "test:anr", ObjectId: 7,
      CarsPerTrain: 1, Trains: 2));
    var cars = new RideCars(park);

    Assert.That(cars.Cars, Has.Count.EqualTo(2));
    // The second train runs half a circuit (100 m) behind the first.
    var leads = cars.Cars.OrderBy(car => car.Car).ToList();
    Assert.That(leads[0].Position.X, Is.EqualTo(0f).Within(0.01f));
    Assert.That(leads[1].Position.X, Is.EqualTo(100f).Within(0.01f));
  }

  [Test]
  public void CarWrapsAroundTheClosedCircuit() {
    // A 3-4-5 style loop: circuit length is 100 out and 100 back.
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 100, 0));
    var cars = new RideCars(park, speed: 10f);
    cars.Start();

    cars.Update(TimeSpan.FromSeconds(11)); // 110m travelled, 200m circuit

    Assert.That(cars.DistanceFor(7), Is.EqualTo(110f).Within(0.01f));
    // 110m along a there-and-back path is 10m back from the far end.
    var car = cars.Cars.First(c => c.Car == 0);
    Assert.That(car.Position.X, Is.EqualTo(90f).Within(0.01f));
  }

  [Test]
  public void GivesEachTrackedRideItsOwnCar() {
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 5, 0), Piece(9, 0, 3), Piece(9, 5, 3));
    var cars = new RideCars(park);
    cars.Start();

    // A train of cars per ride, each car belonging to its ride.
    Assert.That(cars.Cars.Select(c => c.RideId).Distinct().OrderBy(id => id), Is.EqualTo(new[] { 7uL, 9uL }));
    Assert.That(cars.Cars.Count, Is.EqualTo(2 * cars.CarsPerRide));
  }

  [Test]
  public void IgnoresPiecesNotOwnedByARide() {
    var park = ParkWith(Piece(0, 0, 0), Piece(0, 1, 0), Piece(7, 0, 0), Piece(7, 1, 0));
    var cars = new RideCars(park);
    cars.Start();

    Assert.That(cars.Cars.Select(c => c.RideId).Distinct(), Is.EqualTo(new[] { 7uL }));
  }

  [Test]
  public void RidesWithASinglePieceHaveNoCircuit() {
    var park = ParkWith(Piece(7, 0, 0));
    var cars = new RideCars(park);
    cars.Start();

    Assert.That(cars.CircuitFor(7), Is.Empty);
    Assert.That(cars.Cars, Is.Empty);
  }

  [Test]
  public void TrainsUseTheirSavedDistances() {
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 100, 0));
    // Two one-car trains, the second saved 60 m ahead of the first.
    park.Rides.Add(new ParkRide("coaster", "Coaster", "test:anr", ObjectId: 7,
      CarsPerTrain: 1, Trains: 2, TrainDistances: [40f, 100f]));
    var cars = new RideCars(park, speed: 0f);

    var trains = cars.Cars.OrderBy(car => car.Car).ToList();
    Assert.That(trains, Has.Count.EqualTo(2));
    Assert.That(trains[0].Position.X, Is.Zero);
    Assert.That(trains[1].Position.X, Is.EqualTo(60f).Within(0.01f),
      "the saved distance spaces the trains, not the even split");
  }

  [Test]
  public void TrainSpansTheCircuitBehindTheLeadCar() {
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 100, 0));
    var cars = new RideCars(park, speed: 10f) { CarsPerRide = 3, CarSpacing = 10f };
    cars.Update(TimeSpan.FromSeconds(5)); // lead at 50m

    var train = cars.Cars.OrderBy(c => c.Car).ToList();
    Assert.That(train, Has.Count.EqualTo(3));
    Assert.That(train[0].Position.X, Is.EqualTo(50f).Within(0.01f));
    Assert.That(train[1].Position.X, Is.EqualTo(40f).Within(0.01f));
    Assert.That(train[2].Position.X, Is.EqualTo(30f).Within(0.01f));
  }

  [Test]
  public void TrainWrapsBehindTheStart() {
    // A 200 m there-and-back circuit; the lead car has only moved 2 m, so the
    // trailing car sits "behind" the start and must wrap to the far end.
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 100, 0));
    var cars = new RideCars(park, speed: 1f) { CarsPerRide = 2, CarSpacing = 10f };
    cars.Update(TimeSpan.FromSeconds(2));

    var trail = cars.Cars.Single(car => car.Car == 1);
    // 8 m behind the start on a 200 m circuit = 192 m along: 8 m back from the far end.
    Assert.That(trail.Position.X, Is.EqualTo(8f).Within(0.01f));
  }

  [Test]
  public void BrokenRidesKeepTheirTrainsStill() {
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 100, 0));
    park.Rides.Add(new ParkRide("coaster", "Coaster", "test:anr", ObjectId: 7));
    var cars = new RideCars(park, speed: 10f);
    cars.IsRideBroken = _ => true;

    cars.Update(TimeSpan.FromSeconds(2));

    Assert.That(cars.DistanceFor(7), Is.Zero);
    Assert.That(cars.Cars, Is.Not.Empty);
  }

  [Test]
  public void HeadingFollowsTheDirectionOfTravel() {
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 100, 0));
    var cars = new RideCars(park, speed: 5f);
    cars.Start();

    var car = cars.Cars.First(c => c.Car == 0);
    Assert.That(car.Heading, Is.EqualTo(0).Within(0.01)); // travelling along +X
  }
}
