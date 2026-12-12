// GameLoopTests
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenCobra.GDK.Game;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class GameLoopTests {
  private sealed class TestWorld : World {
    public override void Load() { }
  }

  private sealed class CountingSystem : OpenCobra.GDK.Game.System {
    public int Updates { get; private set; }
    public CountingSystem() : base(PipelinePhase.Update) { }
    public override void Update(TimeSpan delta) => Updates++;
  }

  [Test]
  public void Tick_RunsWorldSystems() {
    using var world = new TestWorld();
    var system = new CountingSystem();
    world.AddSystem(system);
    var loop = new GameLoop(world) { };
    loop.Start();

    loop.Tick(TimeSpan.FromMilliseconds(16));
    loop.Tick(TimeSpan.FromMilliseconds(16));

    Assert.That(system.Updates, Is.EqualTo(2));
    Assert.That(loop.Ticks, Is.EqualTo(2));
    Assert.That(loop.LastDelta, Is.EqualTo(TimeSpan.FromMilliseconds(16)));
  }

  [Test]
  public void Tick_DoesNothingWhenStopped() {
    using var world = new TestWorld();
    var system = new CountingSystem();
    world.AddSystem(system);
    var loop = new GameLoop(world);

    loop.Tick(TimeSpan.FromMilliseconds(16));
    loop.Start();
    loop.Tick(TimeSpan.FromMilliseconds(16));
    loop.Stop();
    loop.Tick(TimeSpan.FromMilliseconds(16));

    Assert.That(system.Updates, Is.EqualTo(1));
  }

  [Test]
  public void Tick_RaisesUpdatedAfterSystems() {
    using var world = new TestWorld();
    var system = new CountingSystem();
    world.AddSystem(system);
    var loop = new GameLoop(world);
    var seenUpdates = -1;
    loop.Updated += _ => seenUpdates = system.Updates;
    loop.Start();

    loop.Tick(TimeSpan.FromMilliseconds(16));

    Assert.That(seenUpdates, Is.EqualTo(1));
  }
}
