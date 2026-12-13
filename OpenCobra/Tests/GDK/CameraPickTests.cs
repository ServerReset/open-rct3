// CameraPickTests
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
using System.Numerics;
using NUnit.Framework;
using OpenCobra.GDK;

namespace OpenCobra.Tests.GDK;

// A centre-screen ray must hit the park terrain grid with the standard framing.
[TestFixture]
public class CameraPickTests {
  [Test]
  public void CentreRayHitsTerrainPlane() {
    var camera = new Camera();
    // Same framing as the Android head: park centre at 4 m per tile, distance 900.
    var centre = new Vector3(90 * 2f, 90 * 2f, 0);
    camera.Frame(centre, 900f);
    camera.Update(aspectRatio: 2960f / 1848f);

    var (origin, direction) = camera.RayThrough(Vector2.Zero);
    TestContext.Out.WriteLine($"origin {origin} direction {direction}");

    var hit = false;
    for (var distance = 0f; distance < 4000f; distance += 0.5f) {
      var point = origin + direction * distance;
      var column = (int)MathF.Floor(point.X / 4f);
      var row = (int)MathF.Floor(point.Y / 4f);
      if (column < 0 || row < 0 || column >= 90 || row >= 90) continue;
      if (point.Z > 0.5f) continue;   // flat terrain at z = 0
      TestContext.Out.WriteLine($"hit at distance {distance:F1}: tile {column},{row} point {point}");
      hit = true;
      break;
    }
    Assert.That(hit, Is.True);
  }
}
