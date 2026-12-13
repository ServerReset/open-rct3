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

namespace OpenRCT3.Tests.Simulation;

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
    var car = cars.Cars.Single();
    Assert.That(car.RideId, Is.EqualTo(7uL));
    Assert.That(car.Position.X, Is.EqualTo(20f).Within(0.01f));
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
    var car = cars.Cars.Single();
    Assert.That(car.Position.X, Is.EqualTo(90f).Within(0.01f));
  }

  [Test]
  public void GivesEachTrackedRideItsOwnCar() {
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 5, 0), Piece(9, 0, 3), Piece(9, 5, 3));
    var cars = new RideCars(park);
    cars.Start();

    Assert.That(cars.Cars.Select(c => c.RideId).OrderBy(id => id), Is.EqualTo(new[] { 7uL, 9uL }));
  }

  [Test]
  public void IgnoresPiecesNotOwnedByARide() {
    var park = ParkWith(Piece(0, 0, 0), Piece(0, 1, 0), Piece(7, 0, 0), Piece(7, 1, 0));
    var cars = new RideCars(park);
    cars.Start();

    Assert.That(cars.Cars.Select(c => c.RideId), Is.EqualTo(new[] { 7uL }));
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
  public void HeadingFollowsTheDirectionOfTravel() {
    var park = ParkWith(Piece(7, 0, 0), Piece(7, 100, 0));
    var cars = new RideCars(park, speed: 5f);
    cars.Start();

    var car = cars.Cars.Single();
    Assert.That(car.Heading, Is.EqualTo(0).Within(0.01)); // travelling along +X
  }
}
