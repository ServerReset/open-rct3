// ParkSaveTests
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenCobra.OVL.Files;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class ParkSaveTests {
  // The Fun Valley park starts with an 80-byte preamble before the DAT schema.
  // Windows cannot delete a file while it is open, so the archive and its
  // backing temp file are released together.
  private sealed class ParkFile : IDisposable {
    public DatArchive Archive { get; }
    private readonly string path;

    public ParkFile(string path) {
      this.path = path;
      Archive = DatArchive.Load(path);
    }

    public void Dispose() {
      Archive.Dispose();
      File.Delete(path);
    }
  }

  private static ParkFile LoadFunValley() {
    var assembly = typeof(ParkSaveTests).Assembly;
    var resource = assembly.GetManifestResourceNames()
      .First(name => name.EndsWith("Fun Valley Amusment park.dat"));
    var path = Path.GetTempFileName();
    using (var file = File.Create(path)) assembly.GetManifestResourceStream(resource)!.CopyTo(file);
    return new ParkFile(path);
  }

  // Packed Park fields: 12-byte header then 64 floats; slot 0 is the live value.
  private static float Slot0(DatObject park, string key) =>
    BitConverter.ToSingle((byte[])park.Values[key]!, 12);

  [Test]
  public void Load_ReadsGuestWallets() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    Assert.That(park.GuestWallets, Is.Not.Empty);
    Assert.That(park.GuestWallets.Count, Is.LessThanOrEqualTo(park.Guests));
    Assert.That(park.GuestEnergy.Count, Is.LessThanOrEqualTo(park.Guests));
    // Energy is optional per guest (some archives lack CurrentHealth), and the
    // stored scale is not pinned down yet: only finiteness is required, and
    // ParkGuests clamps the value when seeding energy.
    Assert.That(park.GuestEnergy.Where(v => !float.IsFinite(v)), Is.Empty);
    Assert.That(park.GuestFavouriteRides.Count, Is.LessThanOrEqualTo(park.Guests));
    Assert.That(park.GuestNauseaTolerance.Count, Is.LessThanOrEqualTo(park.Guests));
    Assert.That(park.GuestInPark.Count, Is.LessThanOrEqualTo(park.Guests));
    Assert.That(park.GuestTileX.Count, Is.LessThanOrEqualTo(park.Guests));
    Assert.That(park.GuestTileY.Count, Is.EqualTo(park.GuestTileX.Count));
    // HappinessF is normalized (observed 0.0-1.0 on Money Pit), but this archive
    // may not store it per guest, so only finiteness of what is present is required;
    // ParkGuests clamps the value when seeding satisfaction.
    Assert.That(park.GuestHappiness.Where(v => !float.IsFinite(v)), Is.Empty);
    Assert.That(park.GuestNausea.Where(v => !float.IsFinite(v)), Is.Empty);
  }

  [Test]
  public void Save_WritesBackTheGuestPopulationAndRating() {
    using var file = LoadFunValley();
    var terrain = Terrain.FromDat(file.Archive);
    var park = new Park();
    park.LoadFrom(file.Archive, terrain);

    park.UpdateGuests(1234, 777f);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      using (var saved = DatArchive.Load(path)) {
        var parkObject = saved.OfType("Park").First();
        Assert.That(Slot0(parkObject, "GuestsInPark"), Is.EqualTo(1234f));
        Assert.That(Slot0(parkObject, "ParkRating"), Is.EqualTo(777f));
      }
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Save_WritesBackRideStates() {
    using var file = LoadFunValley();
    var terrain = Terrain.FromDat(file.Archive);
    var park = new Park();
    park.LoadFrom(file.Archive, terrain);
    Assert.That(park.Rides, Is.Not.Empty);
    var states = new int[park.Rides.Count];
    states[0] = 2;
    park.UpdateRideStates(states);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      using (var saved = DatArchive.Load(path)) {
        var ride = saved.Objects.First(o => o.TypeName.EndsWith("RideInstance"));
        Assert.That(Convert.ToInt32(ride.Values["State"]), Is.EqualTo(2));
      }
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Save_KeepsTheArchiveValuesUntilTheyAreUpdated() {
    using var file = LoadFunValley();
    var terrain = Terrain.FromDat(file.Archive);
    var park = new Park();
    park.LoadFrom(file.Archive, terrain);
    var originalGuests = Slot0(file.Archive.OfType("Park").First(), "GuestsInPark");

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      using (var saved = DatArchive.Load(path))
        Assert.That(Slot0(saved.OfType("Park").First(), "GuestsInPark"), Is.EqualTo(originalGuests));
    } finally {
      File.Delete(path);
    }
  }
}
