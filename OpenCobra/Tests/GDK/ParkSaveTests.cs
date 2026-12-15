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
    Assert.That(park.GuestBadFood.Count, Is.LessThanOrEqualTo(park.Guests));
    Assert.That(park.GuestNauseaTolerance.Count, Is.LessThanOrEqualTo(park.Guests));
    Assert.That(park.GuestInPark.Count, Is.LessThanOrEqualTo(park.Guests));
    Assert.That(park.GuestIsAvatar.Count, Is.EqualTo(park.GuestInPark.Count));
    Assert.That(park.GuestAngry.Count, Is.EqualTo(park.GuestInPark.Count));
    Assert.That(park.GuestTileX.Count, Is.LessThanOrEqualTo(park.Guests));
    Assert.That(park.GuestTileY.Count, Is.EqualTo(park.GuestTileX.Count));
    // HappinessF is normalized (observed 0.0-1.0 on Money Pit), but this archive
    // may not store it per guest, so only finiteness of what is present is required;
    // ParkGuests clamps the value when seeding satisfaction.
    Assert.That(park.GuestHappiness.Where(v => !float.IsFinite(v)), Is.Empty);
    Assert.That(park.GuestNausea.Where(v => !float.IsFinite(v)), Is.Empty);
  }

  [Test]
  public void Load_ReadsPackedFieldsAsFixedCapacityVectors() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));
    var parkObject = file.Archive.OfType("Park").First();

    byte[] Buffer(string key) => (byte[])parkObject.Values[key]!;
    // 12-byte header (sentinel -1, count 64, capacity 64) then 64 floats.
    foreach (var key in new[] { "GuestsInPark", "ParkRating" }) {
      var bytes = Buffer(key);
      Assert.That(bytes, Has.Length.EqualTo(12 + 64 * 4), key);
      Assert.That(BitConverter.ToInt32(bytes, 0), Is.EqualTo(-1), key);
      Assert.That(BitConverter.ToInt32(bytes, 4), Is.EqualTo(64), key);
      Assert.That(BitConverter.ToInt32(bytes, 8), Is.EqualTo(64), key);
    }

    // Slot 0 is the live value: the guest total matches the file's Guest objects,
    // and the age groups add up to it.
    float Slot(byte[] bytes, int index) => BitConverter.ToSingle(bytes, 12 + index * 4);
    Assert.That(Slot(Buffer("GuestsInPark"), 0), Is.EqualTo(park.Guests));
    Assert.That(Slot(Buffer("AdultsInPark"), 0) + Slot(Buffer("ChildrenInPark"), 0) +
      Slot(Buffer("TeenagersInPark"), 0), Is.EqualTo(Slot(Buffer("GuestsInPark"), 0)));
  }

  [Test]
  public void PathsStayInsideThePark() {
    using var file = LoadFunValley();
    var terrain = Terrain.FromDat(file.Archive);
    var park = new Park();
    park.LoadFrom(file.Archive, terrain);

    Assert.That(park.TryPlacePath(1000, 1000, terrain, new PathTile()), Is.False,
      "outside the buildable area");
    Assert.That(park.TryPlaceRide(10, 10), Is.True);
    Assert.That(park.TryPlacePath(10, 10, terrain, new PathTile()), Is.False, "a ride is in the way");
  }

  [Test]
  public void Load_ReadsQueueLines() {
    using var file = LoadFunValley();
    var terrain = Terrain.FromDat(file.Archive);
    var park = new Park();
    park.LoadFrom(file.Archive, terrain);

    Assert.That(park.QueueLines, Is.Not.Empty);
    Assert.That(park.QueueLines.All(line => line.RideIndex >= 0 && line.RideIndex < park.Rides.Count),
      Is.True, "every line serves a ride");
    Assert.That(park.QueueLines.All(line => line.Size > 0), Is.True);
    Assert.That(park.QueueLines.All(line => line.Head != (-1, -1)), Is.True);
    foreach (var line in park.QueueLines) {
      Assert.That(line.Tiles, Is.Not.Empty, $"line at {line.Head} has tiles");
      Assert.That(line.Tiles[0], Is.EqualTo(line.Head), "tiles start at the head");
    }
  }

  [Test]
  public void Load_ReadsRideRatings() {
    using var file = LoadFunValley();
    var terrain = Terrain.FromDat(file.Archive);
    var park = new Park();
    park.LoadFrom(file.Archive, terrain);

    Assert.That(park.Rides.Any(ride => ride.Excitement > 0), Is.True, "assessed rides have excitement");
    // Stalls and unassessed rides may store sentinels, so only finiteness is required.
    Assert.That(park.Rides.All(ride =>
      float.IsFinite(ride.Excitement) && float.IsFinite(ride.Intensity) &&
      float.IsFinite(ride.Nausea)), Is.True);
    Assert.That(park.Rides.Any(ride => ride.UnderCover), Is.True, "some rides are indoors");
    Assert.That(park.Rides.Any(ride => ride.AssessmentValue > 0), Is.True, "rides have a value");
    Assert.That(park.Value, Is.GreaterThan(0));
  }

  [Test]
  public void Save_WritesBackGuestStates() {
    using var file = LoadFunValley();
    var terrain = Terrain.FromDat(file.Archive);
    var park = new Park();
    park.LoadFrom(file.Archive, terrain);
    Assert.That(park.GuestInPark, Is.Not.Empty, "the guests are decoded");

    park.UpdateGuestStates([new Park.GuestState(0, 4321, 0.5f, 0.25f, 0.75f)]);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      using (var saved = DatArchive.Load(path)) {
        var guest = saved.OfType("Guest").First();
        var cash = (Dictionary<string, object?>)guest.Values["CashInfo"]!;
        var health = (Dictionary<string, object?>)guest.Values["CurrentHealth"]!;
        Assert.That(Convert.ToInt64(cash["CurrentCash"]), Is.EqualTo(4321));
        Assert.That(Convert.ToSingle(health["HappinessF"]), Is.EqualTo(0.5f));
        Assert.That(Convert.ToSingle(health["NauseaF"]), Is.EqualTo(0.25f));
        Assert.That(Convert.ToSingle(health["EnergyF"]), Is.EqualTo(0.75f));
      }
      // Reloading the saved park decodes the written state again.
      var reloaded = new Park();
      using (var saved = DatArchive.Load(path)) reloaded.LoadFrom(saved, Terrain.FromDat(saved));
      Assert.That(reloaded.GuestWallets[0], Is.EqualTo(4321));
      Assert.That(reloaded.GuestHappiness[0], Is.EqualTo(0.5f));
      Assert.That(reloaded.GuestNausea[0], Is.EqualTo(0.25f));
      Assert.That(reloaded.GuestEnergy[0], Is.EqualTo(0.75f));
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Save_KeepsTheLiveGuestStates() {
    using var file = LoadFunValley();
    var terrain = Terrain.FromDat(file.Archive);
    var park = new Park();
    park.LoadFrom(file.Archive, terrain);
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);
    var states = guests.GuestStates();
    Assert.That(states, Is.Not.Empty, "the file's guests are in the park");
    park.UpdateGuestStates(states);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      var reloaded = new Park();
      using (var saved = DatArchive.Load(path)) reloaded.LoadFrom(saved, Terrain.FromDat(saved));
      foreach (var state in states.Take(5))
        Assert.That(reloaded.GuestWallets[state.FileIndex], Is.EqualTo(state.Wallet),
          $"guest {state.FileIndex} keeps its wallet");
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Save_WritesBackGuestPositionsAndDepartures() {
    using var file = LoadFunValley();
    var terrain = Terrain.FromDat(file.Archive);
    var park = new Park();
    park.LoadFrom(file.Archive, terrain);

    park.UpdateGuestStates([
      new Park.GuestState(0, 100, 0.5f, 0f, 0.5f, TileX: 12, TileY: 34),
      new Park.GuestState(1, 0, 0, 0, 0, InPark: false)
    ]);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      var reloaded = new Park();
      using (var saved = DatArchive.Load(path)) reloaded.LoadFrom(saved, Terrain.FromDat(saved));
      Assert.That(reloaded.GuestTileX[0], Is.EqualTo(12));
      Assert.That(reloaded.GuestTileY[0], Is.EqualTo(34));
      Assert.That(reloaded.GuestInPark[0], Is.True);
      Assert.That(reloaded.GuestInPark[1], Is.False, "the departed guest is marked out");
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Save_KeepsDepartedGuestsOutOfThePark() {
    using var file = LoadFunValley();
    var terrain = Terrain.FromDat(file.Archive);
    var park = new Park();
    park.LoadFrom(file.Archive, terrain);
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    // Four in-game hours: guests whose stay ended have left by then.
    clock.Update(TimeSpan.FromSeconds(240));
    guests.Update(TimeSpan.Zero);
    // Four more hours: guests who headed for the entrance finish the walk.
    clock.Update(TimeSpan.FromSeconds(240));
    guests.Update(TimeSpan.Zero);
    var states = guests.GuestStates();
    Assert.That(states.Any(state => !state.InPark), Is.True, "some guest left");
    var departed = states.First(state => !state.InPark);
    park.UpdateGuestStates(states);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      var reloaded = new Park();
      using (var saved = DatArchive.Load(path)) reloaded.LoadFrom(saved, Terrain.FromDat(saved));
      Assert.That(reloaded.GuestInPark[departed.FileIndex], Is.False);
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Value_SumsRideAssessmentsAndScenery() {
    var park = new Park();
    Assert.That(park.Value, Is.Zero);
    park.Rides.Add(new ParkRide("ride", "Ride", "test:anr", AssessmentValue: 500));
    park.Scenery.Add(new ParkScenery("test:item", 0, 0, 0f, 0));

    Assert.That(park.Value, Is.EqualTo(500 + Park.SceneryValue));
  }

  [Test]
  public void Load_ReadsTheParkEntrance() {
    using var file = LoadFunValley();
    var terrain = Terrain.FromDat(file.Archive);
    var park = new Park();
    park.LoadFrom(file.Archive, terrain);

    Assert.That(park.Entrances, Is.Not.Empty, "the entrance scenery item is recognised");
    Assert.That(park.Entrances.All(tile => tile.X >= 0 && tile.Y >= 0), Is.True);
  }

  [Test]
  public void Economy_BorrowsAndRepaysTheLoan() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));
    var economy = new ParkEconomy(park, new ParkClock());
    Assert.That(economy.MaxLoan, Is.GreaterThan(0), "the park allows a loan");
    var cash = economy.Cash;
    var loan = economy.Loan;

    Assert.That(economy.TakeLoan(economy.MaxLoan - loan + 1), Is.False, "beyond the limit");
    Assert.That(economy.TakeLoan(1000), Is.True);
    Assert.That(economy.Cash, Is.EqualTo(cash + 1000));
    Assert.That(economy.Loan, Is.EqualTo(loan + 1000));

    Assert.That(economy.RepayLoan(400), Is.True);
    Assert.That(economy.Cash, Is.EqualTo(cash + 600));
    Assert.That(economy.Loan, Is.EqualTo(loan + 600));
  }

  [Test]
  public void Load_ReadsShopItems() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    Assert.That(park.ShopItems, Has.Count.EqualTo(75));
    Assert.That(park.ShopItems.All(item => park.Rides[item.RideIndex].Kind == "stall"), Is.True,
      "every item belongs to a stall");
    // A stall's real price comes from its items; the ride's own price field is 0.
    Assert.That(park.ShopItems.Any(item => item.Price > 0), Is.True);
    Assert.That(park.Rides.All(ride => ride.Kind != "stall" || ride.TicketPrice == 0), Is.True);
  }

  [Test]
  public void Load_ReadsTheAttractionCatalog() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    Assert.That(park.AttractionTypes, Is.Not.Empty);
    var unlocked = park.UnlockedAttractions().ToList();
    Assert.That(unlocked, Is.Not.Empty);
    // As with scenery, a symbol is only offered when one of its entries is unlocked.
    var neverUnlocked = park.AttractionTypes
      .GroupBy(type => type.Symbol, StringComparer.OrdinalIgnoreCase)
      .Where(group => group.All(type => !type.Available || type.Hidden || !type.Invented))
      .Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
    Assert.That(unlocked.Any(neverUnlocked.Contains), Is.False);
    var stallSymbol = park.Rides.Where(ride => ride.Kind == "stall")
      .Select(ride => ride.Type.Split(':')[0]).First();
    var rideSymbol = park.Rides.Where(ride => ride.Kind != "stall")
      .Select(ride => ride.Type.Split(':')[0]).First();
    Assert.That(park.KindOf(stallSymbol), Is.EqualTo("stall"), "shops build as stalls");
    Assert.That(park.KindOf(rideSymbol), Is.EqualTo("ride"));
    Assert.That(park.KindOf("NothingLikeThis"), Is.EqualTo("ride"));
  }

  [Test]
  public void Load_ReadsTheSceneryCatalog() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    Assert.That(park.SceneryTypes, Has.Count.EqualTo(12162));
    var unlocked = park.UnlockedScenery().ToList();
    Assert.That(unlocked, Is.Not.Empty);
    // A symbol can appear in several SID entries; it is only offered when one of them is
    // available, visible and researched, so symbols with no such entry never appear.
    var neverUnlocked = park.SceneryTypes
      .GroupBy(type => type.Symbol, StringComparer.OrdinalIgnoreCase)
      .Where(group => group.All(type => !type.Available || type.Hidden || !type.Invented))
      .Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
    Assert.That(unlocked.Any(neverUnlocked.Contains), Is.False);
  }

  [Test]
  public void Load_ReadsStaff() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    Assert.That(park.Handymen, Has.Count.EqualTo(20));
    Assert.That(park.Mechanics, Has.Count.EqualTo(20));
    Assert.That(park.Guards, Has.Count.EqualTo(2));
    Assert.That(park.Handymen.All(tile => tile.X >= 0 && tile.Y >= 0), Is.True,
      "staff stand on real tiles");
  }

  [Test]
  public void Load_ReadsTrainDistances() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    var ride = park.Rides.First(r => r.ObjectId == 11482);
    Assert.That(ride.TrainDistances, Is.Not.Null);
    Assert.That(ride.TrainDistances!.Length, Is.GreaterThan(0));
    Assert.That(ride.TrainDistances.All(distance => distance >= 0), Is.True);
  }

  [Test]
  public void Save_WritesBackSceneryUnlocks() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));
    var index = park.SceneryTypes.FindIndex(type => !type.Invented);
    Assert.That(index, Is.GreaterThanOrEqualTo(0));
    park.SceneryTypes[index] = park.SceneryTypes[index] with { Invented = true };

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      var reloaded = new Park();
      using (var saved = DatArchive.Load(path)) reloaded.LoadFrom(saved, Terrain.FromDat(saved));
      Assert.That(reloaded.SceneryTypes[index].Invented, Is.True,
        "a researched item stays invented after a save");
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Save_WritesBackAnimalPositions() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));
    Assert.That(park.Animals, Is.Not.Empty);
    var moved = new System.Numerics.Vector3(10, 20, 0);
    park.Animals[0] = park.Animals[0] with { Position = moved };

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      var reloaded = new Park();
      using (var saved = DatArchive.Load(path)) reloaded.LoadFrom(saved, Terrain.FromDat(saved));
      Assert.That(reloaded.Animals[0].Position, Is.EqualTo(moved));
      Assert.That(reloaded.Animals[0].Kind, Is.EqualTo(park.Animals[0].Kind));
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Load_ReadsWeather() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    Assert.That(park.Weather.Type, Is.Zero);
    Assert.That(park.Weather.Temperature, Is.EqualTo(27));
    Assert.That(park.Weather.ForecastTemperature, Is.EqualTo(27));
    Assert.That(park.Weather.SequenceDelay, Is.EqualTo(4).Within(0.001));
    Assert.That(park.Weather.WindSpeed, Is.EqualTo(0.55f).Within(0.01f));
  }

  [Test]
  public void Load_ReadsAnimals() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    Assert.That(park.Animals.Count(a => a.Kind == "duck"), Is.EqualTo(31));
    Assert.That(park.Animals.Count(a => a.Kind == "seagull"), Is.EqualTo(2));
  }

  [Test]
  public void Load_ReadsMessageConsole() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    Assert.That(park.Messages, Has.Count.EqualTo(6));
    // Oldest first, with the localization key the archive stores as the text.
    Assert.That(park.Messages[0].Time, Is.LessThan(park.Messages[^1].Time));
    Assert.That(park.Messages.Select(m => m.Text),
      Does.Contain("RideFixedMessage:txt").And.Contain("RideBrokenMessageEmergencyStop:txt"));
    Assert.That(park.Messages.Any(m => m.ObjectId != 0), Is.True, "entries name their object");
  }

  [Test]
  public void Load_ReadsVendorAssignments() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    Assert.That(park.VendorStalls, Has.Count.EqualTo(45));
    var stalls = park.Rides.Select((ride, index) => (ride, index))
      .Where(pair => pair.ride.Kind == "stall").Select(pair => pair.index).ToList();
    Assert.That(stalls, Is.Not.Empty);
    Assert.That(stalls.All(park.VendorStalls.Contains), Is.True, "every stall has a vendor");
  }

  [Test]
  public void Save_WritesBackWeather() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));
    park.Weather.Type = 3;
    park.Weather.Temperature = 12;

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      var reloaded = new Park();
      using (var saved = DatArchive.Load(path)) reloaded.LoadFrom(saved, Terrain.FromDat(saved));
      Assert.That(reloaded.Weather.Type, Is.EqualTo(3));
      Assert.That(reloaded.Weather.Temperature, Is.EqualTo(12));
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Load_ReadsResearchState() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    Assert.That(park.ResearchCategories, Has.Count.EqualTo(58));
    Assert.That(park.ResearchCategories.First(c => c.Name == "Accessories").Level, Is.EqualTo(25));
    Assert.That(park.ResearchCategories.First(c => c.Name == "FlatRides").Level, Is.EqualTo(50));
    Assert.That(park.ResearchPriorities, Has.Count.EqualTo(12), "priorities come from SimpleResearch");
  }

  [Test]
  public void Save_WritesBackResearchState() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));
    var index = park.ResearchCategories.FindIndex(c => c.Name == "FlatRides");
    park.ResearchCategories[index] = park.ResearchCategories[index] with { Level = 42, Budget = 700 };
    park.ResearchMonthlyBudget = 5000;

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      var reloaded = new Park();
      using (var saved = DatArchive.Load(path)) reloaded.LoadFrom(saved, Terrain.FromDat(saved));
      Assert.That(reloaded.ResearchCategories[index].Name, Is.EqualTo("FlatRides"));
      Assert.That(reloaded.ResearchCategories[index].Level, Is.EqualTo(42));
      Assert.That(reloaded.ResearchCategories[index].Budget, Is.EqualTo(700));
      Assert.That(reloaded.ResearchMonthlyBudget, Is.EqualTo(5000));
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Save_WritesBackRidePrices() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));
    Assert.That(park.Rides, Is.Not.Empty);
    Assert.That(park.SetTicketPrice(0, 777), Is.True);
    var prices = new int[park.Rides.Count];
    for (var i = 0; i < prices.Length; i++) prices[i] = park.Rides[i].TicketPrice;
    park.UpdateRidePrices(prices);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      var reloaded = new Park();
      using (var saved = DatArchive.Load(path)) reloaded.LoadFrom(saved, Terrain.FromDat(saved));
      Assert.That(reloaded.Rides[0].TicketPrice, Is.EqualTo(777));
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Load_ReadsStationEntranceAndExit() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));

    // The Lunar Loop's station gates are scenery placements referenced by its RideStations.
    var ride = park.Rides.First(r => r.ObjectId == 13503);
    Assert.That(ride.StationEntrance, Is.EqualTo((73, 38)));
    Assert.That(ride.StationExit, Is.EqualTo((73, 37)));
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
  public void Save_WritesBackTheEntranceFee() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));
    park.SetEntranceFee(123);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      using (var saved = DatArchive.Load(path)) {
        var money = saved.OfType("Money").First();
        Assert.That(Convert.ToInt64(money.Values["EntranceFee"]), Is.EqualTo(123));
      }
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Save_WritesBackTheParkNameAndHours() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));
    park.SetName("Renamed Park");
    park.SetOpeningHours(600, 1200);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      using (var saved = DatArchive.Load(path)) {
        Assert.That(saved.OfType("GUI2_DatDesc").First().Values["DatParkName"], Is.EqualTo("Renamed Park"));
        var parkObject = saved.OfType("Park").First();
        Assert.That(Convert.ToInt32(parkObject.Values["OpeningTimeMinutes"]), Is.EqualTo(600));
        Assert.That(Convert.ToInt32(parkObject.Values["ClosingTimeMinutes"]), Is.EqualTo(1200));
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
  public void Save_WritesBackRideDownTime() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));
    var percents = new float[park.Rides.Count];
    percents[0] = 42.5f;
    park.UpdateRideDownTime(percents);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      using (var saved = DatArchive.Load(path)) {
        var ride = saved.Objects.First(o => o.TypeName.EndsWith("RideInstance"));
        Assert.That(Convert.ToSingle(ride.Values["m_downTimePercent"]), Is.EqualTo(42.5f));
      }
    } finally {
      File.Delete(path);
    }
  }

  [Test]
  public void Save_WritesBackRideDistance() {
    using var file = LoadFunValley();
    var park = new Park();
    park.LoadFrom(file.Archive, Terrain.FromDat(file.Archive));
    var distances = new float[park.Rides.Count];
    distances[0] = 123.5f;
    park.UpdateRideDistances(distances);

    var path = Path.GetTempFileName();
    try {
      park.Save(path);
      using (var saved = DatArchive.Load(path)) {
        var ride = saved.Objects.First(o => o.TypeName == "TrackedRideInstance");
        var stats = (Dictionary<string, object?>)ride.Values["TrackedRideStats"]!;
        Assert.That(Convert.ToSingle(stats["DistanceTravelled"]), Is.EqualTo(123.5f));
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
