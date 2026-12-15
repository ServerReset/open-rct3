// Ray Picking Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using System.Numerics;
using NUnit.Framework;
using OpenCobra.GDK;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class RayPickingTests {
  [Test]
  public void PicksThePointOnTheRay() {
    Vector3[] points = [new(0, 10, 0), new(0, 0, 0), new(0, 20, 0)];
    var index = RayPicking.NearestPoint(Vector3.Zero, Vector3.UnitY, points);
    Assert.That(index, Is.EqualTo(1), "the point at the origin is nearest");
  }

  [Test]
  public void SkipsPointsBehindTheOrigin() {
    Vector3[] points = [new(0, -5, 0), new(0, 5, 0)];
    var index = RayPicking.NearestPoint(Vector3.Zero, Vector3.UnitY, points);
    Assert.That(index, Is.EqualTo(1));
  }

  [Test]
  public void SkipsPointsBeyondTheRadius() {
    Vector3[] points = [new(5, 5, 0)];
    Assert.That(RayPicking.NearestPoint(Vector3.Zero, Vector3.UnitY, points), Is.EqualTo(-1));
    Assert.That(RayPicking.NearestPoint(Vector3.Zero, Vector3.UnitY, points, radius: 6f), Is.EqualTo(0));
  }

  [Test]
  public void PicksTheNearestOfTwo() {
    Vector3[] points = [new(0.8f, 10, 0), new(0.2f, 10, 0)];
    Assert.That(RayPicking.NearestPoint(Vector3.Zero, Vector3.UnitY, points), Is.EqualTo(1));
  }

  [Test]
  public void AnEmptyDirectionPicksNothing() {
    Vector3[] points = [Vector3.Zero];
    Assert.That(RayPicking.NearestPoint(Vector3.Zero, Vector3.Zero, points), Is.EqualTo(-1));
  }
}
