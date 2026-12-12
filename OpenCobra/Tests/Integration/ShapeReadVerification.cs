// ShapeReadVerification
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
//
// Verifies the SHS shape reader against real install data: the first static shape found in the
// Objects folder must parse into sub-meshes whose indices all address their vertices.
using DotNetEnv;
using OpenCobra.OVL;
using OpenCobra.OVL.Files;
using OVL.Tests;

namespace OpenCobra.Tests.Integration;

[TestFixture]
public class ShapeReadVerification {
  private static string? Rct3Path() {
    var rct3Path = Environment.GetEnvironmentVariable("RCT3_PATH");
    if (string.IsNullOrEmpty(rct3Path)) {
      try {
        rct3Path = InstallFinder.Find();
      } catch (InstallNotFoundException) {
        rct3Path = null;
      }
    }
    return rct3Path;
  }

  [SetUp]
  public void Setup() {
    if (File.Exists(Constants.EnvFilePath))
      Env.NoClobber().Load(Constants.EnvFilePath);
  }

  [Test]
  public void FirstObjectShape_ParsesIntoValidMeshes() {
    var rct3 = Rct3Path();
    if (string.IsNullOrEmpty(rct3)) {
      // TODO: Extract this logic to the `SkipIfEnvironmentMissing` attribute implementation
      Assert.Ignore("Cannot find RCT3. Skipping integration test.");
    }

    var objects = Path.Join(rct3!, "Objects");
    Assert.That(Directory.Exists(objects), Is.True, $"Objects folder not found at: {objects}");

    foreach (var path in Directory.GetFiles(objects, "*.ovl", SearchOption.AllDirectories).Take(400)) {
      using var ovl = Ovl.Load(path);
      var file = ovl.Keys.FirstOrDefault(key => key.Type == FileType.StaticShape);
      if (file == null) continue;

      var shape = Shape.Read(ovl, file);
      TestContext.Out.WriteLine($"{path}::{file.Name}: {shape.Meshes.Count} meshes, " +
        $"bounds {shape.BoundsMin}..{shape.BoundsMax}");
      Assert.That(shape.Meshes, Is.Not.Empty);
      foreach (var mesh in shape.Meshes) {
        Assert.That(mesh.Positions, Is.Not.Empty);
        Assert.That(mesh.Indices, Is.Not.Empty);
        Assert.That(mesh.Indices.Max(), Is.LessThan((uint)mesh.Positions.Length));
        Assert.That(mesh.TexCoords.Length, Is.EqualTo(mesh.Positions.Length));
        Assert.That(mesh.Colors.Length, Is.EqualTo(mesh.Positions.Length * 4));
      }
      return;
    }
    Assert.Fail("No static shape found in the Objects folder");
  }
}
