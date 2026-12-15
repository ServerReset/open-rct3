// Ride Cars
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace OpenRCT3.Simulation;

/// <summary>
/// A car travelling around a tracked ride's circuit.
/// </summary>
/// <param name="RideId">Object id of the ride the car belongs to.</param>
/// <param name="Car">Index of the car in its ride's train; 0 is the lead car.</param>
/// <param name="Position">World position of the car along the track.</param>
/// <param name="Heading">Direction of travel in radians around the Z axis.</param>
public sealed record RideCar(ulong RideId, int Car, Vector3 Position, float Heading);

/// <summary>
/// Moves one car per tracked ride around the circuit formed by the ride's track pieces.
/// </summary>
/// <remarks>
/// Track pieces are not stored in ride order, so each ride's pieces are chained
/// nearest-first from the first piece into a closed circuit; cars then advance at
/// <see cref="Speed"/> metres per second and wrap around at the end.
/// </remarks>
public class RideCars : OpenCobra.GDK.Game.System {
  private readonly Park park;

  public RideCars(Park park, float speed = 12f) : base(PipelinePhase.Update) {
    this.park = park;
    Speed = speed;
    BuildCircuits();
  }
  private sealed class Circuit(List<Vector3> points) {
    public List<Vector3> Points { get; } = points;
    public float Length { get; } = LengthOf(points);

    private static float LengthOf(List<Vector3> points) {
      var length = 0f;
      for (var i = 0; i < points.Count; i++)
        length += Vector3.Distance(points[i], points[(i + 1) % points.Count]);
      return length;
    }

    /// <summary>The position at <paramref name="distance"/> metres around the circuit.</summary>
    public Vector3 PositionAt(float distance) {
      if (Points.Count == 0) return Vector3.Zero;
      // C# remainder keeps the sign, so wrap negative distances (cars behind the start).
      var remaining = Length <= 0 ? 0 : ((distance % Length) + Length) % Length;
      for (var i = 0; i < Points.Count; i++) {
        var next = Points[(i + 1) % Points.Count];
        var segment = Vector3.Distance(Points[i], next);
        if (remaining <= segment) {
          var t = segment <= 0 ? 0 : remaining / segment;
          return Vector3.Lerp(Points[i], next, t);
        }
        remaining -= segment;
      }
      return Points[0];
    }
  }

  /// <summary>Car speed along the track, in metres per second.</summary>
  public float Speed { get; set; } = 12f;

  /// <summary>Number of cars in each ride's train.</summary>
  public int CarsPerRide { get; set; } = 3;

  /// <summary>Distance between neighbouring cars in a train, in metres.</summary>
  public float CarSpacing { get; set; } = 5f;

  /// <summary>Whether a ride (index into Park.Rides) is broken down; its train waits then.</summary>
  public Func<int, bool>? IsRideBroken;

  /// <summary>Raised for each car after it moves; hosts use it to update car models.</summary>
  public event Action<RideCar>? CarMoved;

  /// <summary>The cars, one per ride that has a track.</summary>
  public IReadOnlyList<RideCar> Cars => cars;
  private readonly List<RideCar> cars = [];

  private readonly Dictionary<ulong, Circuit> circuits = [];
  private readonly Dictionary<ulong, float> distances = [];

  /// <summary>The ordered circuit points for a ride, or empty when it has no track.</summary>
  public IReadOnlyList<Vector3> CircuitFor(ulong rideId) =>
    circuits.TryGetValue(rideId, out var circuit) ? circuit.Points : [];

  /// <summary>The distance a ride's car has travelled around its circuit.</summary>
  public float DistanceFor(ulong rideId) => distances.TryGetValue(rideId, out var distance) ? distance : 0f;

  /// <summary>The distance travelled by the ride at the given Park.Rides index.</summary>
  public float DistanceAt(int rideIndex) =>
    rideIndex >= 0 && rideIndex < park.Rides.Count ? DistanceFor(park.Rides[rideIndex].ObjectId) : 0f;

  /// <summary>Orders a ride's track pieces into a closed circuit.</summary>
  private void BuildCircuits() {
    circuits.Clear();
    distances.Clear();
    foreach (var ride in park.TrackPieces.GroupBy(piece => piece.RideId)) {
      if (ride.Key == 0) continue; // track not owned by a ride
      var remaining = ride.Select(p => new Vector3(p.Column, p.Row, p.Height)).ToList();
      if (remaining.Count < 2) continue;
      var ordered = new List<Vector3> { remaining[0] };
      remaining.RemoveAt(0);
      while (remaining.Count > 0) {
        var last = ordered[^1];
        var nearest = remaining
          .OrderBy(p => Vector3.DistanceSquared(last, p))
          .ThenBy(p => p.Z)
          .First();
        ordered.Add(nearest);
        remaining.Remove(nearest);
      }
      circuits[ride.Key] = new Circuit(ordered);
      distances[ride.Key] = 0f;
    }
    Advance(0);
  }

  public override void Update(TimeSpan delta) {
    base.Update(delta);
    Advance((float)(delta.TotalSeconds * Speed));
  }

  private void Advance(float step) {
    cars.Clear();
    foreach (var (rideId, circuit) in circuits) {
      // A broken ride's train waits where it is.
      var running = !(IsRideBroken?.Invoke(park.Rides.FindIndex(ride => ride.ObjectId == rideId)) ?? false);
      var distance = distances[rideId] + (running ? step : 0);
      distances[rideId] = distance;
      // Use the ride's own train length and count when the park knows them.
      var ride = park.Rides.FirstOrDefault(ride => ride.ObjectId == rideId);
      var carsPerTrain = ride?.CarsPerTrain ?? (int)CarsPerRide;
      var trains = Math.Max(1, ride?.Trains ?? 1);
      // The archive's train distances space the trains as the park had them, but only
      // when they fit the circuit (their units are not otherwise known).
      var saved = ride?.TrainDistances;
      var useSaved = saved is { Length: > 0 } && saved.Max() <= circuit.Length;
      for (var i = 0; i < carsPerTrain * trains; i++) {
        // Trains start at their saved distances, or spread evenly when unknown;
        // cars trail within a train.
        var train = i / carsPerTrain;
        var carInTrain = i % carsPerTrain;
        var trainOffset = useSaved && train < saved!.Length
          ? saved[train] - saved[0]
          : -train * (circuit.Length / trains);
        var carDistance = distance - carInTrain * CarSpacing + trainOffset;
        var position = circuit.PositionAt(carDistance);
        // Heading from a point slightly ahead on the circuit.
        var ahead = circuit.PositionAt(carDistance + 1f);
        var delta = ahead - position;
        var heading = delta.X == 0 && delta.Y == 0 ? 0 : MathF.Atan2(delta.Y, delta.X);
        var car = new RideCar(rideId, carInTrain, position, heading);
        cars.Add(car);
        CarMoved?.Invoke(car);
      }
    }
  }
}
