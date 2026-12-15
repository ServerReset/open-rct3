// Camera
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
using OpenCobra.GDK.Shaders;
using System.Numerics;

namespace OpenCobra.GDK;

public class Camera : Uniform<Matrix4x4> {
  public static readonly string UniformName = "u_ViewProj";
  public new readonly string Name = UniformName;

  /// <summary>
  /// The world-space offset (South-East, elevated) the camera's default framing looks from.
  /// </summary>
  /// <remarks>
  /// The Z component is deliberately large relative to the X/Y horizontal offset — roughly a 60°
  /// elevation above the horizon, not a shallow grazing angle. A large, flat, unlit, single-color
  /// terrain plane viewed edge-on from a shallow angle (the original (20, -20, 15) offset, ~28°
  /// elevation) has no visual cue distinguishing "looking down at the ground from above" from "looking
  /// up at a ceiling from below" — there's no horizon, no shading gradient, nothing but a silhouette.
  /// A steep, mostly-downward angle removes that ambiguity.
  /// </remarks>
  private static readonly Vector3 DefaultViewOffset = new(20, -20, 50);
  /// <summary>The unit direction of <see cref="DefaultViewOffset"/>, used by <see cref="Frame"/>.</summary>
  private static readonly Vector3 DefaultViewDirection = Vector3.Normalize(DefaultViewOffset);
  private static readonly float DefaultDistance = DefaultViewOffset.Length();

  /// <summary>Near clip distance, in world-space meters. 1cm is close enough for any placeable object.</summary>
  private const float NearPlaneDistance = 0.01f;
  /// <summary>
  /// Far clip distance, expressed as a multiple of the current eye-to-target distance rather than a
  /// fixed constant. <see cref="Frame"/> callers (see <c>Game.cs</c>) already pick a distance that keeps
  /// an entire park's mesh on-screen, scaled to that park's actual size — so deriving the far plane from
  /// that same distance automatically scales with it too, instead of clipping larger maps that a fixed
  /// constant wasn't sized for (see .agents/bugs/terrain-render-black-and-misoriented.md). The 2x margin
  /// leaves room for a future cube-mapped skybox drawn just outside a park's total (OOB-inclusive)
  /// bounds, without needing to be revisited once one exists.
  /// </summary>
  private const float FarPlaneDistanceMargin = 2f;

  /// <summary>The world-space point the camera is aimed at.</summary>
  public Vector3 Target { get; private set; } = Vector3.Zero;
  /// <summary>The camera's world-space eye position.</summary>
  public Vector3 Eye { get; private set; }

  /// <summary>Maximum elevation, kept just short of the pole to avoid a degenerate view vector.</summary>
  private static readonly float MaxElevation = (MathF.PI / 2f) - 0.01f;
  /// <summary>
  /// Minimum elevation, just above the horizon: below it the eye sinks under the park
  /// and the view is from underneath the ground.
  /// </summary>
  private static readonly float MinElevation = MathF.PI / 36f;
  /// <summary>Azimuth of the eye direction, in radians.</summary>
  private float azimuth = MathF.Atan2(DefaultViewDirection.Y, DefaultViewDirection.X);
  /// <summary>Elevation of the eye direction above the horizon, in radians.</summary>
  private float elevation = MathF.Asin(DefaultViewDirection.Z);
  /// <summary>Eye-to-target distance, in world-space meters.</summary>
  private float distance = DefaultDistance;

  public Camera() {
    Value = Matrix4x4.Identity;
    Eye = Target + (DefaultViewDirection * DefaultDistance);
  }

  /// <summary>
  /// Re-aims the camera at <paramref name="target"/>, keeping the same South-East/elevated viewing
  /// direction, with the eye placed <paramref name="distance"/> units away along that direction.
  /// </summary>
  public void Frame(Vector3 target, float distance) {
    Target = target;
    this.distance = distance;
    azimuth = MathF.Atan2(DefaultViewDirection.Y, DefaultViewDirection.X);
    elevation = MathF.Asin(DefaultViewDirection.Z);
    Eye = target + (DefaultViewDirection * distance);
  }

  /// <summary>
  /// Orbits the eye around <see cref="Target"/> by the given angular deltas, keeping the target and
  /// the eye-to-target distance fixed.
  /// </summary>
  /// <param name="deltaAzimuth">Horizontal rotation, in radians.</param>
  /// <param name="deltaElevation">Vertical rotation, in radians, clamped just short of the poles.</param>
  public void Orbit(float deltaAzimuth, float deltaElevation) {
    azimuth += deltaAzimuth;
    elevation = Math.Clamp(elevation + deltaElevation, MinElevation, MaxElevation);
    var direction = new Vector3(
      MathF.Cos(elevation) * MathF.Cos(azimuth),
      MathF.Cos(elevation) * MathF.Sin(azimuth),
      MathF.Sin(elevation));
    Eye = Target + (direction * distance);
  }

  /// <summary>Closest the eye may get to the target, in meters.</summary>
  private const float MinDistance = 5f;
  /// <summary>Farthest the eye may get from the target, in meters.</summary>
  private const float MaxDistance = 8000f;

  /// <summary>
  /// Moves the eye toward (a factor below 1) or away from (above 1) the target, keeping the
  /// viewing direction.
  /// </summary>
  /// <param name="factor">Scale applied to the eye-to-target distance.</param>
  public void Zoom(float factor) {
    distance = Math.Clamp(distance * factor, MinDistance, MaxDistance);
    Eye = Target + (Vector3.Normalize(Eye - Target) * distance);
  }

  /// <summary>
  /// Returns the world-space ray through a normalized device point.
  /// </summary>
  /// <param name="ndc">Point in clip space, each axis -1 to 1 (0,0 is the screen centre).</param>
  /// <returns>The ray's near-plane origin and its normalized direction.</returns>
  public (Vector3 Origin, Vector3 Direction) RayThrough(Vector2 ndc) {
    var fallback = (Eye, Vector3.Normalize(Target - Eye));
    if (!Value.HasValue) return fallback;
    if (!Matrix4x4.Invert(Value.Value, out var inverse)) return fallback;
    // Value is row-vector (v' = v * VP), so world = clip * inverse.
    var near = Vector4.Transform(new Vector4(ndc, -1, 1), inverse);
    var far = Vector4.Transform(new Vector4(ndc, 1, 1), inverse);
    if (near.W == 0 || far.W == 0) return fallback;
    var nearWorld = new Vector3(near.X, near.Y, near.Z) / near.W;
    var farWorld = new Vector3(far.X, far.Y, far.Z) / far.W;
    return (nearWorld, Vector3.Normalize(farWorld - nearWorld));
  }

  /// <summary>
  /// Updates the camera view and projection matrices.
  /// </summary>
  /// <param name="aspectRatio">The aspect ratio of the viewport.</param>
  public void Update(float aspectRatio) {
    var view = Matrix4x4.CreateLookAt(Eye, Target, Vector3.UnitZ);
    var farPlaneDistance = Vector3.Distance(Eye, Target) * FarPlaneDistanceMargin;
    var projection = CreatePerspectiveFieldOfViewGL(MathF.PI / 3f, aspectRatio, NearPlaneDistance, farPlaneDistance);

    Value = view * projection;
  }

  /// <summary>
  /// Creates a right-handed perspective projection matrix using OpenGL's clip-space Z convention:
  /// <paramref name="nearPlaneDistance"/> maps to NDC z = -1 and <paramref name="farPlaneDistance"/>
  /// maps to NDC z = +1.
  /// </summary>
  /// <remarks>
  /// <see cref="Matrix4x4.CreatePerspectiveFieldOfView"/> targets Direct3D's [0, 1] NDC-z convention
  /// instead. This engine renders exclusively via OpenGL (with no <c>glClipControl</c> override — the
  /// GL 4.1 Core profile this project targets predates that extension's core availability), so using
  /// the D3D-convention matrix directly compresses the entire visible depth range into the back half
  /// of the depth buffer, discarding precision where it matters most: close to the camera.
  /// </remarks>
  public static Matrix4x4 CreatePerspectiveFieldOfViewGL(
    float fieldOfView,
    float aspectRatio,
    float nearPlaneDistance,
    float farPlaneDistance) {
    var yScale = 1.0f / MathF.Tan(fieldOfView * 0.5f);
    var xScale = yScale / aspectRatio;
    var range = farPlaneDistance - nearPlaneDistance;

    return new Matrix4x4(
      xScale, 0, 0, 0,
      0, yScale, 0, 0,
      0, 0, -(farPlaneDistance + nearPlaneDistance) / range, -1,
      0, 0, -2 * farPlaneDistance * nearPlaneDistance / range, 0
    );
  }
}
