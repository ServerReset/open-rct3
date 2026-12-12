using NUnit.Framework;
using OpenCobra.OVL.Files;

namespace OpenCobra.Tests.OVL;

[TestFixture]
public class SceneryIndexTests {
  [Test]
  public void Build_CountsArchivesThatFailToOpen() {
    using var index = SceneryAssetIndex.Build(["/nonexistent/a.common.ovl", "/nonexistent/b.common.ovl"]);

    Assert.That(index.ArchiveCount, Is.Zero);
    Assert.That(index.FailedArchives, Is.EqualTo(2));
    Assert.That(index.Count, Is.Zero);
  }
}
