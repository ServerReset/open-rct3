// Park Animals
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using System.Numerics;
using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// One of the park's free-roaming animals, from the park file's Duck or Seagull objects.
/// </summary>
/// <param name="Kind">One of <c>duck</c>, <c>seagull</c> or <c>fish</c>.</param>
/// <param name="Position">World position: X and Y are tile coordinates, Z is height.</param>
public sealed record ParkAnimal(string Kind, Vector3 Position);

/// <summary>
/// Lets the park's animals roam: ducks stay on the park's water, seagulls fly anywhere.
/// </summary>
/// <remarks>
/// The park file stores each animal's position and a target but not its route, so the
/// movement is modeled: an animal heads for its target at a fixed speed and picks a new
/// one when it gets there. Ducks only ever pick water tiles, so a park with water keeps
/// them swimming on it.
/// </remarks>
public class ParkAnimals(Park park, ParkClock clock, int mapWidth, int mapHeight)
  : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>Tiles an in-game minute a duck swims.</summary>
  public const double DuckSpeed = 1;
  /// <summary>Tiles an in-game minute a seagull flies.</summary>
  public const double SeagullSpeed = 3;
  /// <summary>Tiles searched around an animal for its next target.</summary>
  public const int WanderRadius = 10;

  private readonly Dictionary<int, (double X, double Y)> targets = [];
  private TimeSpan lastGameTime;
  private uint random = 0x85EBCA6B;

  private uint NextRandom() {
    random ^= random << 13;
    random ^= random >> 17;
    random ^= random << 5;
    return random;
  }

  /// <summary>The tile an animal is heading for, or null before its first move.</summary>
  public (double X, double Y)? TargetOf(int index) =>
    targets.TryGetValue(index, out var target) ? target : null;

  private (double X, double Y) PickTarget(ParkAnimal animal) {
    var here = (X: (int)animal.Position.X, Y: (int)animal.Position.Y);
    // Ducks swim: prefer water within reach, else the nearest water, else stay put.
    if (animal.Kind == "duck" && park.WaterTiles.Count > 0) {
      var nearby = park.WaterTiles.Keys
        .Where(tile => Math.Abs(tile.X - here.X) + Math.Abs(tile.Y - here.Y) <= WanderRadius)
        .ToList();
      if (nearby.Count > 0) {
        var pick = nearby[(int)(NextRandom() % (uint)nearby.Count)];
        return (pick.X, pick.Y);
      }
      var nearest = park.WaterTiles.Keys
        .OrderBy(tile => Math.Abs(tile.X - here.X) + Math.Abs(tile.Y - here.Y)).First();
      return (nearest.X, nearest.Y);
    }
    // Anything else wanders within the map.
    var x = Math.Clamp(here.X + (int)(NextRandom() % (2 * WanderRadius + 1)) - WanderRadius, 0, mapWidth - 1);
    var y = Math.Clamp(here.Y + (int)(NextRandom() % (2 * WanderRadius + 1)) - WanderRadius, 0, mapHeight - 1);
    return (x, y);
  }

  public override void Update(TimeSpan delta) {
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0) return;
    for (var i = 0; i < park.Animals.Count; i++) {
      var animal = park.Animals[i];
      if (!targets.TryGetValue(i, out var target)) target = targets[i] = PickTarget(animal);
      var speed = animal.Kind == "seagull" ? SeagullSpeed : DuckSpeed;
      var step = speed * minutes;
      var dx = target.X - animal.Position.X;
      var dy = target.Y - animal.Position.Y;
      var distance = Math.Sqrt(dx * dx + dy * dy);
      if (distance <= step) {
        park.Animals[i] = animal with {
          Position = new Vector3((float)target.X, (float)target.Y, animal.Position.Z)
        };
        targets[i] = PickTarget(park.Animals[i]);
      } else {
        park.Animals[i] = animal with {
          Position = animal.Position + new Vector3(
            (float)(dx / distance * step), (float)(dy / distance * step), 0)
        };
      }
    }
  }
}
