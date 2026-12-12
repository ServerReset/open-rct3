// SceneryChainVerification
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
//
// Verifies the whole SID -> SVD -> SHS chain through the asset index on real
// install data, using the Carcass scenery pair (common + unique).
using DotNetEnv;
using NUnit.Framework;
using OpenCobra.OVL;
using OpenCobra.OVL.Files;
using OVL.Tests;

namespace OpenCobra.Tests.Integration;

[TestFixture]
public class SceneryChainVerification {
  private const string ScenerySymbol = "foodhay";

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
  public void CarcassScenery_ResolvesThroughTheIndex() {
    var rct3 = Rct3Path();
    if (string.IsNullOrEmpty(rct3)) {
      // TODO: Extract this logic to the `SkipIfEnvironmentMissing` attribute implementation
      Assert.Ignore("Cannot find RCT3. Skipping integration test.");
    }

    var folder = Path.Join(rct3!, "Objects", "Carcass");
    var archives = Directory.GetFiles(folder, "foodhay.*.ovl");
    Assert.That(archives, Is.Not.Empty, $"No foodhay archives in {folder}");

    using var index = SceneryAssetIndex.Build(archives);
    Assert.That(index.ArchiveCount, Is.GreaterThan(0));
    Assert.That(index.FailedArchives, Is.Zero);

    // The scenery item exists and names its visual.
    Assert.That(index.TryResolve(ScenerySymbol, FileType.SceneryItem, out var sidOvl, out var sidFile), Is.True);
    var item = SceneryItem.Read(sidOvl, sidFile);
    Assert.That(item.Visuals, Is.Not.Empty, "The scenery item should list a visual");

    // The visual resolves to a shape with geometry and a texture symbol.
    var shape = index.LoadShape(ScenerySymbol);
    Assert.That(shape, Is.Not.Null);
    Assert.That(shape!.Meshes, Is.Not.Empty);
    foreach (var mesh in shape.Meshes) {
      Assert.That(mesh.Positions, Is.Not.Empty);
      Assert.That(mesh.Indices.Max(), Is.LessThan((uint)mesh.Positions.Length));
    }
  }
}
