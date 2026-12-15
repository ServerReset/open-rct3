// Scenery Symbol Resolution
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
//
// Checks that every scenery symbol in a real park resolves through the asset
// index to geometry and textures, using a real RCT3 install when one is
// available (RCT3_PATH or a found install).

using NUnit.Framework;
using OpenCobra.OVL.Files;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class ScenerySymbolResolution {
  private static string? Rct3Path() =>
    Environment.GetEnvironmentVariable("RCT3_PATH") is { Length: > 0 } path ? path : null;

  private static Park LoadFunValley() {
    var assembly = typeof(ScenerySymbolResolution).Assembly;
    var resource = assembly.GetManifestResourceNames()
      .First(name => name.EndsWith("Fun Valley Amusment park.dat"));
    var path = Path.GetTempFileName();
    try {
      using (var file = File.Create(path)) assembly.GetManifestResourceStream(resource)!.CopyTo(file);
      using var dat = DatArchive.Load(path);
      var park = new Park();
      park.LoadFrom(dat, Terrain.FromDat(dat));
      return park;
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void FunValleyScenery_ResolvesShapesAndTextures() {
    var rct3 = Rct3Path();
    if (string.IsNullOrEmpty(rct3)) Assert.Ignore("Cannot find RCT3. Skipping integration test.");

    var paths = Directory.GetFiles(rct3!, "*.ovl", SearchOption.AllDirectories);
    using var index = SceneryAssetIndex.Build(paths);
    Assert.That(index.ArchiveCount, Is.GreaterThan(0));

    var park = LoadFunValley();
    var symbols = park.Scenery.Select(s => s.Symbol)
      .Where(s => s.Length > 0).Distinct().OrderBy(s => s).ToList();
    Assert.That(symbols, Is.Not.Empty);

    var missingShapes = new List<string>();
    var missingTextures = new List<string>();
    var substituted = new List<string>();
    var notScenery = new List<string>();
    foreach (var symbol in symbols) {
      // Path, track and support entries live in the scenery list too; they are drawn
      // from their own geometry, not from a scenery shape, so only real SID items count.
      var name = symbol.Split(':')[0];
      if (!index.TryResolve(name, FileType.SceneryItem, out _, out _)) {
        notScenery.Add(symbol);
        continue;
      }
      var shape = index.LoadShape(symbol);
      if (shape == null) {
        missingShapes.Add(symbol);
        continue;
      }
      foreach (var mesh in shape.Meshes) {
        if (mesh.Texture.Length == 0) continue;
        if (index.LoadFlexiTexture(mesh.Texture, out var used) == null) {
          missingTextures.Add($"{symbol} -> {mesh.Texture}");
        } else if (used != mesh.Texture.Split(':')[0]) {
          substituted.Add($"{mesh.Texture}->{used}");
        }
      }
    }
    TestContext.Out.WriteLine(
      $"{symbols.Count - notScenery.Count} scenery items, {notScenery.Count} non-scenery symbols");
    TestContext.Out.WriteLine(
      $"{substituted.Distinct().Count()} textures resolved by base name: " +
      string.Join(", ", substituted.Distinct()));

    Assert.That(missingShapes, Is.Empty,
      $"{missingShapes.Count} of {symbols.Count} scenery symbols have no shape: " +
      string.Join(", ", missingShapes));
    // Chrome, water and the ad texture are engine-provided, not shipped as files, so
    // they are the only textures allowed to stay unresolved on a complete install.
    var engineTextures = new[] { "chrome:ftx", "siwater:ftx", "UseAdTexture:ftx" };
    var missingNames = missingTextures
      .Select(entry => entry.Split(" -> ")[1]).Distinct().ToList();
    Assert.That(missingNames, Is.SubsetOf(engineTextures),
      $"{missingTextures.Count} sub-mesh textures do not resolve: " +
      string.Join(", ", missingTextures.Take(10)));
  }

  [Test]
  public void WholeInstallScenery_ResolvesExceptKnownDataGap() {
    var rct3 = Rct3Path();
    if (string.IsNullOrEmpty(rct3)) Assert.Ignore("Cannot find RCT3. Skipping integration test.");

    var paths = Directory.GetFiles(rct3!, "*.ovl", SearchOption.AllDirectories);
    var symbols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var path in paths) {
      using var ovl = OpenCobra.OVL.Ovl.Load(path);
      foreach (var key in ovl.Keys)
        if (key.Type == FileType.SceneryItem) symbols.Add(key.Name);
    }
    Assert.That(symbols, Is.Not.Empty);

    using var index = SceneryAssetIndex.Build(paths);
    // Every tenth symbol keeps this quick, plus the one known gap so it stays pinned:
    // its SID names Concrete_Entrance2_1x1:svd, which no archive in the install holds.
    var knownGap = "Concrete_Entrance2_1x1";
    var sample = symbols.OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
      .Where((_, position) => position % 10 == 0).Append(knownGap).Distinct().ToList();
    var missing = sample.Where(symbol => index.LoadShape(symbol) == null).ToList();

    Assert.That(missing, Is.SubsetOf(new[] { knownGap }),
      $"{missing.Count} of {sample.Count} sampled scenery symbols have no shape: " +
      string.Join(", ", missing));
  }
}
