// Touch Latch Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenCobra.GDK.GUI;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class TouchLatchTests {
  [Test]
  public void QuickTapSurvivesAFrame() {
    var latch = new TouchLatch();
    Assert.That(latch.OnTouch(true), Is.True, "the touch starts a press");
    latch.OnTouch(false);
    Assert.That(latch.IsPressed, Is.True, "the press is held for a frame");
    Assert.That(latch.OnFrame(), Is.False, "the press gets one frame first");
    Assert.That(latch.OnFrame(), Is.True, "then the release is reported");
    Assert.That(latch.IsPressed, Is.False);
    Assert.That(latch.OnFrame(), Is.False, "nothing left to release");
  }

  [Test]
  public void HeldPressReleasesAfterTheTouchEnds() {
    var latch = new TouchLatch();
    latch.OnTouch(true);
    Assert.That(latch.OnFrame(), Is.False);
    Assert.That(latch.OnFrame(), Is.False, "a held finger stays pressed");
    latch.OnTouch(false);
    Assert.That(latch.OnFrame(), Is.True);
  }

  [Test]
  public void RepeatedDownStartsOnePress() {
    var latch = new TouchLatch();
    Assert.That(latch.OnTouch(true), Is.True);
    Assert.That(latch.OnTouch(true), Is.False, "the same press is not reported twice");
  }

  [Test]
  public void UpWithoutDownDoesNothing() {
    var latch = new TouchLatch();
    latch.OnTouch(false);
    Assert.That(latch.IsPressed, Is.False);
    Assert.That(latch.OnFrame(), Is.False);
  }
}
