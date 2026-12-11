// ColorTests
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenCobra.GDK.Numerics;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class ColorTests {
  private const float Epsilon = 1e-5f;

  [Test]
  public void FromArgb_PacksChannelsInOrder() {
    var color = Color.FromArgb(1, 2, 3, 4);

    Assert.That(color, Is.EqualTo(new Color(1, 2, 3, 4)));
  }

  [Test]
  public void FromArgb_DefaultsAlphaToOpaque() {
    Assert.That(Color.FromArgb(10, 20, 30).A, Is.EqualTo(255));
  }

  [Test]
  public void ToFloat4_NormalizesEachChannel() {
    var floats = Color.FromArgb(255, 128, 0, 51).ToFloat4();

    Assert.That(floats.X, Is.EqualTo(1f).Within(Epsilon));
    Assert.That(floats.Y, Is.EqualTo(128 / 255f).Within(Epsilon));
    Assert.That(floats.Z, Is.EqualTo(0f).Within(Epsilon));
    Assert.That(floats.W, Is.EqualTo(51 / 255f).Within(Epsilon));
  }
}
