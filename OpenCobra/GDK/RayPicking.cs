// Ray Picking
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using System.Numerics;

namespace OpenCobra.GDK;

/// <summary>
/// Finds what a camera ray points at among a set of points (guests, animals,
/// staff), so a tap can select the closest thing under the finger.
/// </summary>
public static class RayPicking {
  /// <summary>
  /// Index of the point nearest to the ray within <paramref name="radius"/> of it,
  /// or -1 when none is close enough. Points behind the ray's origin never count.
  /// </summary>
  public static int NearestPoint(Vector3 origin, Vector3 direction,
    IReadOnlyList<Vector3> points, float radius = 1.5f) {
    var length = direction.Length();
    if (length <= 0) return -1;
    var unit = direction / length;
    var best = -1;
    var bestDistance = radius;
    var bestAlong = float.MaxValue;
    for (var i = 0; i < points.Count; i++) {
      var offset = points[i] - origin;
      var along = Vector3.Dot(offset, unit);
      if (along < 0) continue;
      var distance = Vector3.Distance(points[i], origin + unit * along);
      // Equally near points are told apart by which is closer to the camera.
      if (distance > bestDistance || (distance == bestDistance && along >= bestAlong)) continue;
      bestDistance = distance;
      bestAlong = along;
      best = i;
    }
    return best;
  }
}
