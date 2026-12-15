// Park
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
using System.Collections.Generic;
using System.Numerics;
using System.Linq;

namespace OpenRCT3.Simulation;

/// <summary>
/// Represents a park within the game world.
/// </summary>
/// <remarks>
/// <para>
/// The park consists of a buildable area surrounded by an out-of-bounds (OOB) region.
/// The "fence" marks the boundary between these two areas.
/// </para>
/// <para>
/// Standard buildable area is 128x128 tiles (512m x 512m).
/// Total area including the 5-tile OOB border is 138x138 tiles.
/// </para>
/// </remarks>
public class Park {
  /// <summary>
  /// The archive this park was loaded from, kept so it can be saved again.
  /// </summary>
  private OpenCobra.OVL.Files.DatArchive? dat;
  /// <summary>Live guest population to write back on save, or null to keep the archive's.</summary>
  private int? guestCount;
  /// <summary>Live park rating to write back on save, or null to keep the archive's.</summary>
  private float? liveRating;
  /// <summary>Ride instance objects in Park.Rides order, for write-back.</summary>
  private readonly List<OpenCobra.OVL.Files.DatObject> rideObjects = [];
  /// <summary>Research category objects in Park.ResearchCategories order, for write-back.</summary>
  private readonly List<OpenCobra.OVL.Files.DatObject> researchObjects = [];
  /// <summary>The park's SimpleResearch object, for write-back.</summary>
  private OpenCobra.OVL.Files.DatObject? simpleResearchObject;
  /// <summary>The park's Weather object, for write-back.</summary>
  private OpenCobra.OVL.Files.DatObject? weatherObject;
  /// <summary>SID database objects in Park.SceneryTypes order, for write-back.</summary>
  private readonly List<OpenCobra.OVL.Files.DatObject> sceneryTypeObjects = [];
  /// <summary>AID database objects in Park.AttractionTypes order, for write-back.</summary>
  private readonly List<OpenCobra.OVL.Files.DatObject> attractionTypeObjects = [];
  /// <summary>Animal objects in Park.Animals order, for write-back.</summary>
  private readonly List<OpenCobra.OVL.Files.DatObject> animalObjects = [];
  /// <summary>Guest objects in file order, for write-back.</summary>
  private readonly List<OpenCobra.OVL.Files.DatObject> guestObjects = [];
  /// <summary>Live guest states to write back on save, or null to keep the archive's.</summary>
  private IReadOnlyList<GuestState>? guestStates;
  /// <summary>Live ride states to write back on save, or null to keep the archive's.</summary>
  private int[]? rideStates;
  /// <summary>Live ride downtime percentages to write back on save, or null to keep the archive's.</summary>
  private float[]? rideDownTime;
  /// <summary>Live ride distances to write back on save, or null to keep the archive's.</summary>
  private float[]? rideDistances;
  /// <summary>Live ride ticket prices to write back on save, or null to keep the archive's.</summary>
  private int[]? ridePrices;
  /// <summary>Shop item objects in Park.ShopItems order, for write-back.</summary>
  private readonly List<OpenCobra.OVL.Files.DatObject> shopItemObjects = [];
  /// <summary>
  /// The size of a single grid square in meters.
  /// </summary>
  public const float TileSize = 4.0f;
  /// <summary>
  /// The default width and height of the buildable area in tiles.
  /// </summary>
  public const int DefaultMapSize = 128;
  /// <summary>
  /// The width of the out-of-bounds border in tiles.
  /// </summary>
  public const int OutOfBoundsBorder = 5;
  /// <summary>
  /// The position of the park entrance.
  /// </summary>
  /// <remarks>
  /// The entrance is typically on the South edge of the buildable area.
  /// </remarks>
  // FIXME: This should be loaded from park data, not hard-coded.
  public Vector3 EntrancePosition { get; set; } = new(0, OutOfBoundsBorder * TileSize, 0);

  /// <summary>
  /// The rectangular boundary of the buildable area.
  /// </summary>
  public (Vector2 Min, Vector2 Max) BuildableBounds { get; private set; }

  /// <summary>
  /// The maximum corner-height rise across a single tile permitted for an at-grade path placement, in
  /// <see cref="Terrain.HeightStep"/> units (100 units = 1m).
  /// </summary>
  /// <remarks>
  /// Sourced from
  /// <c>.agents/plans/features/path-network.md</c>: "players can only place path pieces on terrain
  /// shallower than 1m rise".
  /// </remarks>
  public const ushort AtGradePathMaxRise = 100;

  /// <summary>
  /// Path-tile data, sparse over the map since most tiles have no path. Keyed the same way
  /// <see cref="Terrain"/> indexes tiles: a raw <c>(int X, int Y)</c> pair in the OOB-inclusive grid.
  /// </summary>
  public Dictionary<(int X, int Y), PathTile> Paths { get; } = [];

  /// <summary>Every ride, stall and attraction, in file order.</summary>
  public List<ParkRide> Rides { get; } = [];

  /// <summary>Ride indexes of the stalls each staffed by a vendor, from the park file.</summary>
  public List<int> VendorStalls { get; } = [];

  /// <summary>What each stall sells, from the park file's ShopItemInstance objects.</summary>
  public List<ParkShopItem> ShopItems { get; } = [];

  /// <summary>Message console entries, oldest first, from the park file.</summary>
  public List<ParkMessage> Messages { get; } = [];

  /// <summary>Free-roaming animals (ducks, seagulls), from the park file.</summary>
  public List<ParkAnimal> Animals { get; } = [];

  /// <summary>Where the park file's handymen stand.</summary>
  public List<(int X, int Y)> Handymen { get; } = [];
  /// <summary>Where the park file's mechanics stand.</summary>
  public List<(int X, int Y)> Mechanics { get; } = [];
  /// <summary>Where the park file's security guards stand.</summary>
  public List<(int X, int Y)> Guards { get; } = [];
  /// <summary>Where the park file's entertainers stand.</summary>
  public List<(int X, int Y)> Entertainers { get; } = [];

  /// <summary>The park's weather state, from the park file's Weather object.</summary>
  public ParkWeatherState Weather { get; } = new();

  /// <summary>Value of one placed scenery item, in game units.</summary>
  public const long SceneryValue = 50;
  /// <summary>Cost of one path tile, in game units.</summary>
  public const int PathCost = 100;
  /// <summary>Cost of one placed ride, in game units.</summary>
  public const int RideCost = 5000;
  /// <summary>Cost of one scenery item, in game units.</summary>
  public const int SceneryCost = 150;

  /// <summary>
  /// The park's worth: the assessed value of its rides plus its placed scenery.
  /// Unassessed rides store sentinels, so out-of-range values count as nothing.
  /// </summary>
  public long Value => Rides.Sum(ride => ride.AssessmentValue is > 0 and < 1_000_000
      ? (long)ride.AssessmentValue : 0)
    + (Scenery.Count * SceneryValue);

  /// <summary>Scenario goals per difficulty, when loaded from a park file.</summary>
  public List<ParkObjective> Objectives { get; } = [];

  /// <summary>Research progress per category, in file order.</summary>
  public List<ParkResearchCategory> ResearchCategories { get; } = [];
  /// <summary>Money the park spends on research each month, in game units.</summary>
  public int ResearchMonthlyBudget { get; set; }
  /// <summary>Which categories the park researches first, as the file stores them.</summary>
  public List<int> ResearchPriorities { get; } = [];
  /// <summary>Object id of the item being researched, or 0.</summary>
  public ulong CurrentResearchItem { get; set; }
  /// <summary>Object id of the last researched item, or 0.</summary>
  public ulong PreviousResearchItem { get; set; }
  /// <summary>Money spent on the current research item, in game units.</summary>
  public int ResearchMoneySpent { get; set; }
  /// <summary>In-game time since the last research spend.</summary>
  public double ResearchTimeSinceLastSpend { get; set; }

  /// <summary>Every track piece of the park's tracked rides, in file order.</summary>
  public List<ParkTrackPiece> TrackPieces { get; } = [];

  /// <summary>Every ride queue line, with the ride it serves and its tiles.</summary>
  public List<ParkQueueLine> QueueLines { get; } = [];

  /// <summary>Every placed scenery item, in file order.</summary>
  public List<ParkScenery> Scenery { get; } = [];

  /// <summary>Every scenery type the park knows, from the SID database, with its unlock flags.</summary>
  public List<ParkSceneryType> SceneryTypes { get; } = [];

  /// <summary>Every attraction type the park knows, from the AID database, with its unlock flags.</summary>
  public List<ParkAttractionType> AttractionTypes { get; } = [];

  /// <summary>Tiles the park entrance stands on, when the archive stores one.</summary>
  public List<(int X, int Y)> Entrances { get; } = [];

  /// <summary>Number of guest objects in the park file.</summary>
  public int Guests { get; private set; }
  /// <summary>Guest wallets in file order, as stored in the archive's CashInfo.</summary>
  public List<long> GuestWallets { get; } = [];
  /// <summary>Guest energy (0-1) in file order, as stored in CurrentHealth.</summary>
  public List<float> GuestEnergy { get; } = [];
  /// <summary>Guest happiness (0-1) in file order, as stored in CurrentHealth.</summary>
  public List<float> GuestHappiness { get; } = [];
  /// <summary>Guest nausea (0-1) in file order, as stored in CurrentHealth.</summary>
  public List<float> GuestNausea { get; } = [];
  /// <summary>Each guest's favourite ride object id, in file order.</summary>
  public List<ulong> GuestFavouriteRides { get; } = [];
  /// <summary>Each guest's nausea tolerance, in file order.</summary>
  public List<int> GuestNauseaTolerance { get; } = [];
  /// <summary>Whether each guest is physically in the park, in file order.</summary>
  public List<bool> GuestInPark { get; } = [];
  /// <summary>Whether each guest is the player's avatar, in file order.</summary>
  public List<bool> GuestIsAvatar { get; } = [];
  /// <summary>Whether each guest shows an angry face, in file order.</summary>
  public List<bool> GuestAngry { get; } = [];
  /// <summary>How much each guest is currently consuming, in file order (0 when not eating).</summary>
  public List<float> GuestConsuming { get; } = [];
  /// <summary>Each guest's group id from the file, in file order (0 when alone).</summary>
  public List<ulong> GuestGroups { get; } = [];
  /// <summary>Each guest's time since bad food, in file order (0 when none).</summary>
  public List<float> GuestBadFood { get; } = [];
  /// <summary>Each guest's tile column from the file, in file order (-1 when unknown).</summary>
  public List<int> GuestTileX { get; } = [];
  /// <summary>Each guest's tile row from the file, in file order (-1 when unknown).</summary>
  public List<int> GuestTileY { get; } = [];

  /// <summary>The scenario's display name, when loaded from a park file.</summary>
  public string? ScenarioName { get; private set; }
  /// <summary>The park's cash balance, in the units the game stores.</summary>
  public long Cash { get; private set; }
  /// <summary>Outstanding loan principal.</summary>
  public long Loan { get; private set; }
  /// <summary>Maximum loan the park may take.</summary>
  public long MaxLoan { get; private set; }
  /// <summary>Annual loan interest rate, in percent.</summary>
  public float InterestRate { get; private set; }
  /// <summary>Entrance fee per guest.</summary>
  public long EntranceFee { get; private set; }
  /// <summary>Sets the price each entering guest pays.</summary>
  public void SetEntranceFee(long fee) => EntranceFee = fee;
  /// <summary>Sets the park's ideal guest count; arrivals slow above it.</summary>
  public void SetIdealGuests(int ideal) => IdealGuests = Math.Max(0, ideal);
  /// <summary>Renames the park.</summary>
  public void SetName(string name) => ScenarioName = name;
  /// <summary>Sets the opening hours, in minutes since midnight.</summary>
  public void SetOpeningHours(int opening, int closing) {
    OpeningTimeMinutes = Math.Clamp(opening, 0, 24 * 60 - 1);
    ClosingTimeMinutes = Math.Clamp(closing, 0, 24 * 60 - 1);
  }
  /// <summary>Minutes since midnight the park opens and closes.</summary>
  public int OpeningTimeMinutes { get; private set; }
  /// <summary>Guest count the park is designed for (0 means no limit).</summary>
  public int IdealGuests { get; private set; }
  public int ClosingTimeMinutes { get; private set; }
  /// <summary>Calendar fields from the park file: year and month count from 1 and 0.</summary>
  public int StartYear { get; private set; }
  public int StartMonth { get; private set; }
  /// <summary>Minutes since midnight at the park file's saved time.</summary>
  public int StartTimeMinutes { get; private set; }

  /// <summary>
  /// Applies a park file's metadata, ground paths and water onto this park.
  /// </summary>
  /// <param name="dat">The parsed park/scenario archive.</param>
  /// <param name="terrain">The terrain the park is laid out on.</param>
  public void LoadFrom(OpenCobra.OVL.Files.DatArchive dat, Terrain terrain) {
    this.dat = dat;
    // The loaded terrain defines the map: its tiles start at the origin, so the
    // buildable area is (0,0) to (width*TileSize, height*TileSize), not the
    // centered default of the parameterless constructor.
    BuildableBounds = (
      Vector2.Zero,
      new Vector2(terrain.Width * TileSize, terrain.Height * TileSize)
    );
    if (dat.OfType("GUI2_DatDesc").FirstOrDefault() is { } desc) {
      ScenarioName = desc.Values.GetValueOrDefault("DatParkName") as string;
      StartYear = Convert.ToInt32(desc.Values.GetValueOrDefault("DatYear") ?? 0);
      StartMonth = Convert.ToInt32(desc.Values.GetValueOrDefault("DatMonth") ?? 0);
      StartTimeMinutes = Convert.ToInt32(desc.Values.GetValueOrDefault("DatMinutesSinceMidnight") ?? 0);
    }
    if (dat.OfType("Park").FirstOrDefault() is { } park) {
      ScenarioName ??= park.Values.GetValueOrDefault("ScenarioName") as string;
      OpeningTimeMinutes = Convert.ToInt32(park.Values.GetValueOrDefault("OpeningTimeMinutes") ?? 0);
      if (park.Values.GetValueOrDefault("IdealGuests") is byte[] ideal && ideal.Length >= 16)
        IdealGuests = Math.Max(0, (int)BitConverter.ToSingle(ideal, 12));
      ClosingTimeMinutes = Convert.ToInt32(park.Values.GetValueOrDefault("ClosingTimeMinutes") ?? 0);
    }
    if (dat.OfType("Money").FirstOrDefault() is { } money) {
      Cash = Convert.ToInt64(money.Values.GetValueOrDefault("Cash") ?? 0);
      Loan = Convert.ToInt64(money.Values.GetValueOrDefault("Loan") ?? 0);
      MaxLoan = Convert.ToInt64(money.Values.GetValueOrDefault("MaxLoan") ?? 0);
      InterestRate = Convert.ToSingle(money.Values.GetValueOrDefault("InterestRate") ?? 0f);
      EntranceFee = Convert.ToInt64(money.Values.GetValueOrDefault("EntranceFee") ?? 0);
    }

    LoadPaths(dat, terrain);
    LoadWater(dat, terrain);
    LoadRides(dat);
    LoadResearch(dat);
    LoadVendors(dat);
    LoadShopItems(dat);
    LoadMessages(dat);
    LoadAnimals(dat);
    LoadStaff(dat);
    LoadWeather(dat);
    LoadSceneryTypes(dat);
    LoadAttractionTypes(dat);
    LoadTrackPieces(dat);
    LoadQueueLines(dat);
    LoadScenery(dat);
    LoadObjectives(dat);
  }

  // Ground paths, queues and raised path pieces, one sparse tile each.
  private static readonly string[] PathObjectTypes = ["PathTile", "PathGround", "PathQueue", "PathFlying"];

  /// <summary>
  /// Writes the park back to <paramref name="path"/> in DAT format.
  /// </summary>
  /// <remarks>
  /// Re-encodes the archive the park was loaded from; changes made to the
  /// in-memory park model are not yet mapped back into the archive.
  /// </remarks>
  /// <exception cref="InvalidOperationException">The park was not loaded from a DAT archive.</exception>
  public void Save(string path) {
    if (dat == null)
      throw new InvalidOperationException("The park was not loaded from a DAT archive");
    WriteBack();
    dat.Save(path);
  }

  /// <summary>
  /// Updates the spendable cash and loan from the running economy so the next
  /// <see cref="Save"/> persists them.
  /// </summary>
  public void UpdateMoney(long cash, long loan) {
    Cash = cash;
    Loan = loan;
  }

  /// <summary>
  /// Updates the guest population and rating from the running simulation so the
  /// next <see cref="Save"/> persists them.
  /// </summary>
  public void UpdateGuests(int count, float rating) {
    guestCount = count;
    liveRating = rating;
  }

  /// <summary>Live state of one archive guest, written back on save.</summary>
  /// <param name="FileIndex">The guest's position among the archive's Guest objects, in file order.</param>
  /// <param name="Wallet">Money the guest still has, in game units.</param>
  /// <param name="Happiness">Satisfaction 0-1, stored as CurrentHealth.HappinessF.</param>
  /// <param name="Nausea">Nausea 0-1, stored as CurrentHealth.NauseaF.</param>
  /// <param name="Energy">Energy 0-1, stored as CurrentHealth.EnergyF.</param>
  /// <param name="TileX">Path tile column the guest stands on, or -1 to keep the archive's.</param>
  /// <param name="TileY">Path tile row the guest stands on, or -1 to keep the archive's.</param>
  /// <param name="InPark">Whether the guest is still in the park; when false only IsInPark is written.</param>
  public readonly record struct GuestState(int FileIndex, long Wallet, float Happiness,
    float Nausea, float Energy, int TileX = -1, int TileY = -1, bool InPark = true);

  /// <summary>
  /// Records the live state of individual guests so the next <see cref="Save"/>
  /// persists them, matched to archive guests by file order.
  /// </summary>
  public void UpdateGuestStates(IReadOnlyList<GuestState> states) => guestStates = states;

  /// <summary>
  /// Records the live ride states (0 operating, 2 down, indexed like <see cref="Rides"/>)
  /// so the next <see cref="Save"/> persists them.
  /// </summary>
  public void UpdateRideStates(int[] states) => rideStates = states;

  /// <summary>
  /// Records the live ride downtime percentages (0-100, indexed like <see cref="Rides"/>)
  /// so the next <see cref="Save"/> persists them.
  /// </summary>
  public void UpdateRideDownTime(float[] percents) => rideDownTime = percents;

  /// <summary>
  /// Records the live distance each ride's cars have travelled (indexed like
  /// <see cref="Rides"/>) so the next <see cref="Save"/> persists it.
  /// </summary>
  public void UpdateRideDistances(float[] distances) => rideDistances = distances;

  /// <summary>
  /// Records the live ticket prices (indexed like <see cref="Rides"/>) so the
  /// next <see cref="Save"/> persists them.
  /// </summary>
  public void UpdateRidePrices(int[] prices) => ridePrices = prices;

  /// <summary>
  /// Updates the calendar position from the running clock so the next
  /// <see cref="Save"/> persists it.
  /// </summary>
  public void UpdateTime(DateTime now) {
    StartYear = now.Year;
    StartMonth = now.Month - 1; // the park file stores months from 0
    StartTimeMinutes = now.Hour * 60 + now.Minute;
  }

  // Applies the mutable park state onto the archived objects before encoding.
  private void WriteBack() {
    if (dat?.OfType("Money").FirstOrDefault() is { } money) {
      money.Values["Cash"] = Cash;
      money.Values["Loan"] = Loan;
      money.Values["EntranceFee"] = EntranceFee;
    }
    if (dat?.OfType("GUI2_DatDesc").FirstOrDefault() is { } desc) {
      desc.Values["DatYear"] = StartYear;
      desc.Values["DatMonth"] = StartMonth;
      desc.Values["DatMinutesSinceMidnight"] = StartTimeMinutes;
      if (ScenarioName != null) desc.Values["DatParkName"] = ScenarioName;
    }
    if (dat?.OfType("Park").FirstOrDefault() is { } park) {
      park.Values["OpeningTimeMinutes"] = OpeningTimeMinutes;
      park.Values["ClosingTimeMinutes"] = ClosingTimeMinutes;
      SetPackedFloat(park.Values, "IdealGuests", IdealGuests);
      if (guestCount is int count) {
        SetPackedFloat(park.Values, "GuestsInPark", count);
        // Everyone the archive lists as on the way has arrived once the park runs.
        SetPackedFloat(park.Values, "GuestsOnWayToPark", 0);
      }
      if (liveRating is float rating) SetPackedFloat(park.Values, "ParkRating", rating);
    }
    if (rideStates != null)
      for (var i = 0; i < Math.Min(rideStates.Length, rideObjects.Count); i++)
        rideObjects[i].Values["State"] = rideStates[i];
    if (rideDownTime != null)
      for (var i = 0; i < Math.Min(rideDownTime.Length, rideObjects.Count); i++)
        rideObjects[i].Values["m_downTimePercent"] = rideDownTime[i];
    if (rideDistances != null)
      for (var i = 0; i < Math.Min(rideDistances.Length, rideObjects.Count); i++)
        if (rideObjects[i].Values.GetValueOrDefault("TrackedRideStats") is Dictionary<string, object?> stats)
          stats["DistanceTravelled"] = rideDistances[i];
    if (ridePrices != null)
      for (var i = 0; i < Math.Min(ridePrices.Length, rideObjects.Count); i++)
        rideObjects[i].Values["TicketPrice"] = ridePrices[i];
    for (var i = 0; i < Math.Min(ShopItems.Count, shopItemObjects.Count); i++)
      SetTyped(shopItemObjects[i].Values, "Price", ShopItems[i].Price);
    for (var i = 0; i < Math.Min(ResearchCategories.Count, researchObjects.Count); i++) {
      var category = ResearchCategories[i];
      var values = researchObjects[i].Values;
      SetTyped(values, "CurrentLevel", category.Level);
      SetTyped(values, "Budget", category.Budget);
      SetTyped(values, "DevelopCost", category.DevelopCost);
      SetTyped(values, "IsAvailable", category.Available ? 1 : 0);
      SetTyped(values, "IsHidden", category.Hidden ? 1 : 0);
      SetTyped(values, "IsInvented", category.Invented ? 1 : 0);
    }
    if (simpleResearchObject is { } research) {
      SetTyped(research.Values, "MonthlyBudget", ResearchMonthlyBudget);
      SetTyped(research.Values, "MoneySpentOnCurrent", ResearchMoneySpent);
      SetTyped(research.Values, "TimeSinceLastSpend", ResearchTimeSinceLastSpend);
      SetTyped(research.Values, "CurrentResearchItem", CurrentResearchItem);
      SetTyped(research.Values, "PreviousResearchItem", PreviousResearchItem);
      if (research.Values.GetValueOrDefault("ResearchPriorities") is List<object> priorities)
        for (var i = 0; i < Math.Min(priorities.Count, ResearchPriorities.Count); i++)
          priorities[i] = ResearchPriorities[i];
    }
    if (weatherObject is { } weather) {
      SetTyped(weather.Values, "Type", Weather.Type);
      SetTyped(weather.Values, "ForecastType", Weather.ForecastType);
      SetTyped(weather.Values, "Temperature", Weather.Temperature);
      SetTyped(weather.Values, "ForecastTemperature", Weather.ForecastTemperature);
      SetTyped(weather.Values, "SequenceDelay", Weather.SequenceDelay);
      SetTyped(weather.Values, "ForecastDelay", Weather.ForecastDelay);
      SetTyped(weather.Values, "WindSpeed", Weather.WindSpeed);
    }
    for (var i = 0; i < Math.Min(SceneryTypes.Count, sceneryTypeObjects.Count); i++)
      SetTyped(sceneryTypeObjects[i].Values, "IsInvented", SceneryTypes[i].Invented ? 1 : 0);
    for (var i = 0; i < Math.Min(AttractionTypes.Count, attractionTypeObjects.Count); i++)
      SetTyped(attractionTypeObjects[i].Values, "IsInvented", AttractionTypes[i].Invented ? 1 : 0);
    // The animals' positions in the model are written back as their target position.
    for (var i = 0; i < Math.Min(Animals.Count, animalObjects.Count); i++)
      animalObjects[i].Values["TargetPos"] = Animals[i].Position;
    if (guestStates != null)
      foreach (var state in guestStates) {
        if (state.FileIndex < 0 || state.FileIndex >= guestObjects.Count) continue;
        var guest = guestObjects[state.FileIndex];
        guest.Values["IsInPark"] = state.InPark ? (byte)1 : (byte)0;
        // A guest who left has no live values worth keeping; only the departure is written.
        if (!state.InPark) continue;
        if (guest.Values.GetValueOrDefault("CashInfo") is Dictionary<string, object?> cash)
          cash["CurrentCash"] = state.Wallet;
        if (guest.Values.GetValueOrDefault("CurrentHealth") is Dictionary<string, object?> health) {
          health["HappinessF"] = state.Happiness;
          health["NauseaF"] = state.Nausea;
          health["EnergyF"] = state.Energy;
        }
        if (state.TileX >= 0) guest.Values["AvgTileCol"] = (float)state.TileX;
        if (state.TileY >= 0) guest.Values["AvgTileRow"] = (float)state.TileY;
      }
  }

  // Packed Park fields are fixed-capacity float vectors: a 12-byte header
  // (sentinel, count, capacity) followed by 64 floats, whose slot 0 is the live value.
  private static void SetPackedFloat(Dictionary<string, object?> values, string key, float value) {
    if (values.GetValueOrDefault(key) is not byte[] bytes || bytes.Length < 16) return;
    BitConverter.GetBytes(value).CopyTo(bytes, 12);
  }

  // Stores a value in the schema's own CLR type, so the encoder writes the field as before.
  private static void SetTyped(Dictionary<string, object?> values, string key, object value) {
    var original = values.GetValueOrDefault(key);
    values[key] = original == null ? value
      : original is float ? Convert.ToSingle(value)
      : original is double ? Convert.ToDouble(value)
      : Convert.ChangeType(value, original.GetType());
  }

  private void LoadPaths(OpenCobra.OVL.Files.DatArchive dat, Terrain terrain) {
    foreach (var obj in dat.Objects) {
      if (!PathObjectTypes.Contains(obj.TypeName)) continue;
      // Coordinates are stored as byte in most objects, int in others.
      var column = Convert.ToInt32(obj.Values.GetValueOrDefault("ColIndex") ?? -1);
      var row = Convert.ToInt32(obj.Values.GetValueOrDefault("RowIndex") ?? -1);
      if (column < 0 || row < 0) continue;
      // A raised piece has a base height; at-grade pieces follow the terrain.
      var raised = obj.Values.GetValueOrDefault("BaseHeight") is int baseHeight && baseHeight >= 0;
      var tile = new PathTile {
        IsQueue = obj.TypeName == "PathQueue",
        Raised = raised,
        RaisedHeight = raised
          ? Convert.ToUInt16(obj.Values.GetValueOrDefault("QuantisedHeight") ?? 0)
          : (ushort)0
      };
      TryPlacePath(column, row, terrain, tile);
    }
  }

  // Scenario goals: one objective per difficulty and the typed condition objects.
  private void LoadObjectives(OpenCobra.OVL.Files.DatArchive dat) {
    var prizes = new Dictionary<int, int>();
    foreach (var objective in dat.OfType("Objective")) {
      if (Convert.ToInt32(objective.Values.GetValueOrDefault("ObjectiveId") ?? -1) != 0) continue;
      var difficulty = Convert.ToInt32(objective.Values.GetValueOrDefault("Difficulty") ?? 0);
      prizes.TryAdd(difficulty, Convert.ToInt32(objective.Values.GetValueOrDefault("Prize") ?? 0));
    }

    var conditions = new Dictionary<int, List<ParkGoalCondition>>();
    foreach (var obj in dat.Objects) {
      if (!obj.TypeName.EndsWith("Condition")) continue;
      if (Convert.ToInt32(obj.Values.GetValueOrDefault("IsChallengeCondtion") ?? 0) != 0) continue;
      var difficulty = Convert.ToInt32(obj.Values.GetValueOrDefault("Difficulty") ?? -1);
      if (difficulty is < 0 or > 2) continue;
      if (!conditions.TryGetValue(difficulty, out var list))
        conditions[difficulty] = list = [];
      list.Add(new ParkGoalCondition(
        obj.TypeName,
        // Coaster goals store their target in CmpVal instead of Value.
        Convert.ToInt64(obj.Values.GetValueOrDefault("Value")
          ?? obj.Values.GetValueOrDefault("CmpVal") ?? 0),
        Convert.ToInt32(obj.Values.GetValueOrDefault("Consistant") ?? 0)));
    }

    foreach (var (difficulty, prize) in prizes.OrderBy(pair => pair.Key))
      Objectives.Add(new ParkObjective(difficulty, prize, conditions.GetValueOrDefault(difficulty) ?? []));
  }

  // Track pieces link to their ride through Segment -> TrackSegment.Track -> Track.TrackedRideInstance.
  private void LoadTrackPieces(OpenCobra.OVL.Files.DatArchive dat) {
    foreach (var piece in dat.OfType("TrackPiece")) {
      if (piece.Values.GetValueOrDefault("SceneryItemDataField") is not Dictionary<string, object?> field)
        continue;
      var rideId = 0UL;
      if (piece.Values.GetValueOrDefault("Segment") is ulong segmentRef &&
          dat.ObjectsById.TryGetValue(segmentRef, out var segment) &&
          segment.Values.GetValueOrDefault("Track") is ulong trackRef &&
          dat.ObjectsById.TryGetValue(trackRef, out var track) &&
          track.Values.GetValueOrDefault("TrackedRideInstance") is ulong rideRef)
        rideId = rideRef;
      TrackPieces.Add(new ParkTrackPiece(
        piece.Values.GetValueOrDefault("SYMBOLNAME") as string ?? string.Empty,
        rideId,
        Convert.ToInt32(field.GetValueOrDefault("POSX") ?? 0),
        Convert.ToInt32(field.GetValueOrDefault("POSZ") ?? 0),
        Convert.ToSingle(field.GetValueOrDefault("HEIGHT") ?? 0f),
        Convert.ToInt32(field.GetValueOrDefault("DIRECTION") ?? 0),
        Convert.ToInt32(field.GetValueOrDefault("CORNER") ?? 0)));
    }

    // Some track pieces reference segment objects that are not in the archive.
    // Attach them to the nearest resolved ride so its circuit stays complete.
    var resolved = TrackPieces.Where(piece => piece.RideId != 0).ToList();
    if (resolved.Count == 0) return;
    for (var i = 0; i < TrackPieces.Count; i++) {
      var piece = TrackPieces[i];
      if (piece.RideId != 0) continue;
      var nearest = resolved
        .OrderBy(r => Math.Abs(r.Column - piece.Column) + Math.Abs(r.Row - piece.Row))
        .First();
      if (Math.Abs(nearest.Column - piece.Column) + Math.Abs(nearest.Row - piece.Row) <= MaxOrphanDistance)
        TrackPieces[i] = piece with { RideId = nearest.RideId };
    }
  }

  /// <summary>How far (in tiles) an orphaned track piece may be from a ride to join it.</summary>
  private const int MaxOrphanDistance = 10;

  // Each queue path tile names its queue line, and the line names its ride, head
  // tile and capacity. Tiles are ordered by walking from the head outward.
  private void LoadQueueLines(OpenCobra.OVL.Files.DatArchive dat) {
    var tilesByLine = new Dictionary<ulong, HashSet<(int X, int Y)>>();
    foreach (var obj in dat.OfType("PathQueue")) {
      if (obj.Values.GetValueOrDefault("QueueLine") is not ulong lineRef) continue;
      var column = Convert.ToInt32(obj.Values.GetValueOrDefault("ColIndex") ?? -1);
      var row = Convert.ToInt32(obj.Values.GetValueOrDefault("RowIndex") ?? -1);
      if (column < 0 || row < 0) continue;
      if (!tilesByLine.TryGetValue(lineRef, out var tiles))
        tilesByLine[lineRef] = tiles = [];
      tiles.Add((column, row));
    }

    foreach (var line in dat.OfType("QueueLine")) {
      if (line.Values.GetValueOrDefault("RideInstance") is not ulong rideRef) continue;
      var rideIndex = Rides.FindIndex(ride => ride.ObjectId == rideRef);
      if (rideIndex < 0) continue;
      var head = line.Values.GetValueOrDefault("HeadTile") is ulong headRef &&
        dat.ObjectsById.TryGetValue(headRef, out var headObject)
          ? (Convert.ToInt32(headObject.Values.GetValueOrDefault("ColIndex") ?? -1),
             Convert.ToInt32(headObject.Values.GetValueOrDefault("RowIndex") ?? -1))
          : (-1, -1);
      var tiles = tilesByLine.GetValueOrDefault(line.Id) ?? [];
      QueueLines.Add(new ParkQueueLine(
        rideIndex,
        head,
        Convert.ToInt32(line.Values.GetValueOrDefault("QueueSize") ?? 0),
        OrderFromHead(head, tiles)));
    }
  }

  private static readonly (int X, int Y)[] QueueSteps = [(1, 0), (-1, 0), (0, 1), (0, -1)];

  // Breadth-first from the head tile over the line's tiles; disconnected tiles follow.
  private static IReadOnlyList<(int X, int Y)> OrderFromHead((int X, int Y) head,
    IReadOnlyCollection<(int X, int Y)> tiles) {
    var ordered = new List<(int X, int Y)>();
    var seen = new HashSet<(int X, int Y)>();
    if (tiles.Contains(head) && seen.Add(head)) ordered.Add(head);
    for (var i = 0; i < ordered.Count; i++) {
      var tile = ordered[i];
      foreach (var step in QueueSteps) {
        var next = (X: tile.X + step.X, Y: tile.Y + step.Y);
        if (!tiles.Contains(next) || !seen.Add(next)) continue;
        ordered.Add(next);
      }
    }
    ordered.AddRange(tiles.Where(tile => !seen.Contains(tile)));
    return ordered;
  }

  // Ride, stall and attraction instances, with their names and type symbols.
  private string SymbolOf(OpenCobra.OVL.Files.DatArchive dat, object? sceneryId) =>
    sceneryId is ulong id && dat.ObjectsById.TryGetValue(id, out var entry)
      ? entry.Values.GetValueOrDefault("SYMBOLNAME") as string ?? string.Empty
      : string.Empty;

  /// <summary>
  /// Places a path if the park can pay for it, charging <see cref="PathCost"/>.
  /// </summary>
  public bool TryBuildPath(int column, int row, Terrain terrain, PathTile tile, ParkEconomy economy) {
    if (economy.Cash < PathCost) return false;
    if (!TryPlacePath(column, row, terrain, tile)) return false;
    economy.Charge(PathCost);
    return true;
  }

  /// <summary>
  /// Sets a ride's ticket price, in game units.
  /// </summary>
  /// <returns>False when the index is not a ride.</returns>
  public bool SetTicketPrice(int rideIndex, int price) {
    if (rideIndex < 0 || rideIndex >= Rides.Count) return false;
    Rides[rideIndex] = Rides[rideIndex] with { TicketPrice = Math.Max(0, price) };
    return true;
  }

  /// <summary>
  /// What a guest pays at a ride: the average of a stall's item prices, else its ticket
  /// price. Stalls store 0 as their ticket price; their ShopItemInstance objects hold it.
  /// </summary>
  public int PriceFor(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= Rides.Count) return 0;
    var items = Rides[rideIndex].Kind == "stall"
      ? ShopItems.Where(item => item.RideIndex == rideIndex).ToList() : [];
    return items.Count > 0
      ? (int)Math.Round(items.Average(item => item.Price))
      : Rides[rideIndex].TicketPrice;
  }

  /// <summary>
  /// Changes what a ride charges: every item price of a stall, or the ticket price of
  /// anything else. Prices never go below zero.
  /// </summary>
  public void AdjustPrice(int rideIndex, int delta) {
    if (rideIndex < 0 || rideIndex >= Rides.Count) return;
    var items = Rides[rideIndex].Kind == "stall"
      ? ShopItems.Select((item, index) => (item, index))
        .Where(pair => pair.item.RideIndex == rideIndex).ToList()
      : [];
    if (items.Count == 0) {
      SetTicketPrice(rideIndex, Rides[rideIndex].TicketPrice + delta);
      return;
    }
    foreach (var (item, index) in items)
      ShopItems[index] = item with { Price = Math.Max(0, item.Price + delta) };
  }

  /// <summary>
  /// Places a ride if the park can pay for it, charging <see cref="RideCost"/>.
  /// </summary>
  public bool TryBuildRide(int column, int row, ParkEconomy economy, string name = "New Ride",
    string type = "test:anr", string kind = "ride") {
    if (economy.Cash < RideCost) return false;
    if (!TryPlaceRide(column, row, name, type, kind)) return false;
    economy.Charge(RideCost);
    return true;
  }

  /// <summary>
  /// Removes the path on the given tile.
  /// </summary>
  /// <returns>False when the tile has no path.</returns>
  public bool TryRemovePath(int column, int row) => Paths.Remove((column, row));

  /// <summary>
  /// Removes the ride standing on the given tile.
  /// </summary>
  /// <returns>False when the tile has no ride.</returns>
  public bool TryRemoveRide(int column, int row) {
    var index = Rides.FindIndex(ride => ride.Column == column && ride.Row == row);
    if (index < 0) return false;
    Rides.RemoveAt(index);
    return true;
  }

  /// <summary>
  /// Places a generic ride on the given tile.
  /// </summary>
  /// <returns>False when the tile is outside the buildable area or already holds a ride.</returns>
  public bool TryPlaceRide(int column, int row, string name = "New Ride",
    string type = "test:anr", string kind = "ride") {
    var x = (column + 0.5f) * TileSize;
    var y = (row + 0.5f) * TileSize;
    if (x < BuildableBounds.Min.X || y < BuildableBounds.Min.Y ||
        x > BuildableBounds.Max.X || y > BuildableBounds.Max.Y) return false;
    if (Rides.Any(ride => ride.Column == column && ride.Row == row)) return false;
    if (Paths.ContainsKey((column, row))) return false;
    Rides.Add(new ParkRide(kind, name, type, Column: column, Row: row));
    return true;
  }

  private void LoadRides(OpenCobra.OVL.Files.DatArchive dat) {
    // Ride pieces are placed through SceneryItemPlacementSingle objects owned by the ride.
    var placements = new Dictionary<ulong, (int Column, int Row, float Height)>();
    // The same objects also carry the station gates, looked up by their own id.
    var placementTiles = new Dictionary<ulong, (int Column, int Row)>();
    var entranceSymbols = new Dictionary<ulong, string>();
    foreach (var obj in dat.OfType("SceneryItemPlacementSingle")) {
      if (obj.Values.GetValueOrDefault("Owner") is not ulong owner) continue;
      if (obj.Values.GetValueOrDefault("SceneryItemDataField") is not Dictionary<string, object?> field) continue;
      var tile = (
        Convert.ToInt32(field.GetValueOrDefault("POSX") ?? 0),
        Convert.ToInt32(field.GetValueOrDefault("POSZ") ?? 0));
      placementTiles.TryAdd(obj.Id, tile);
      placements.TryAdd(owner, (tile.Item1, tile.Item2,
        Convert.ToSingle(field.GetValueOrDefault("HEIGHT") ?? 0f)));
      var entrance = SymbolOf(dat, obj.Values.GetValueOrDefault("SIDDatabaseEntry"));
      if (entrance.Length > 0) entranceSymbols.TryAdd(owner, entrance);
    }
    // Each ride's stations name the gate scenery for the station entrance and exit.
    var stationGates = new Dictionary<ulong, ((int, int)? Entrance, (int, int)? Exit)>();
    foreach (var obj in dat.OfType("RideStations")) {
      if (obj.Values.GetValueOrDefault("RideStations") is not List<object> stations) continue;
      if (stations.FirstOrDefault() is not Dictionary<string, object?> station) continue;
      (int, int)? TileOf(string key) =>
        station.GetValueOrDefault(key) is ulong id && placementTiles.TryGetValue(id, out var tile)
          ? tile : null;
      stationGates[obj.Id] = (TileOf("Entrance"), TileOf("Exit"));
    }
    // Station platforms give tracked rides a model of their own.
    var platformSymbols = new Dictionary<ulong, string>();
    foreach (var platform in dat.OfType("TrackPlatformPiece")) {
      if (platform.Values.GetValueOrDefault("Owner") is not ulong owner) continue;
      var symbol = SymbolOf(dat, platform.Values.GetValueOrDefault("SIDDatabaseEntry"));
      if (symbol.Length > 0) platformSymbols.TryAdd(owner, symbol);
    }
    // Each ride's trains store how far along the track they were, in train order.
    var trainDistances = new Dictionary<ulong, List<(int Index, float Distance)>>();
    foreach (var train in dat.OfType("RideTrainInstance")) {
      if (train.Values.GetValueOrDefault("TrackedRideInstance") is not ulong owner) continue;
      var index = Convert.ToInt32(train.Values.GetValueOrDefault("WhichTrain") ?? 0);
      var distance = Convert.ToSingle(train.Values.GetValueOrDefault("Distance") ?? 0f);
      if (!trainDistances.TryGetValue(owner, out var list)) trainDistances[owner] = list = [];
      list.Add((index, distance));
    }

    foreach (var obj in dat.Objects) {
      var kind = obj.TypeName switch {
        "TrackedRideInstance" => "coaster",
        "AnimatedRideInstance" => "ride",
        "SpecialAttractionInstance" => "attraction",
        "StallInstance" => "stall",
        _ => null
      };
      if (kind == null) continue;
      var name = obj.Values.GetValueOrDefault("Name") as string ?? string.Empty;
      var type = obj.TypeName switch {
        "AnimatedRideInstance" => obj.Values.GetValueOrDefault("AnimatedRideSymbolName") as string,
        "StallInstance" => obj.Values.GetValueOrDefault("StallSymbolName") as string,
        "SpecialAttractionInstance" => obj.Values.GetValueOrDefault("SpecialAttractionSymbolName") as string,
        _ => ResolveSymbol(dat, obj.Values.GetValueOrDefault("AIDDatabaseEntry"))
      } ?? string.Empty;
      var runningCost = Convert.ToInt32(obj.Values.GetValueOrDefault("AssessedRunningCost") ?? 0);
      var placement = placements.GetValueOrDefault(obj.Id, (-1, -1, 0f));
      var ticketPrice = Convert.ToInt32(obj.Values.GetValueOrDefault("TicketPrice") ?? 0);
      var modelSymbol = platformSymbols.GetValueOrDefault(obj.Id)
        ?? entranceSymbols.GetValueOrDefault(obj.Id, string.Empty);
      // The assessment stores excitement, intensity and nausea in one vector.
      var assessments = obj.Values.GetValueOrDefault("RideAssessmentResults")
        as Dictionary<string, object?>;
      var ratings = assessments?.GetValueOrDefault("AssessmentRatings") is Vector3 vector
        ? vector : Vector3.Zero;
      var underCover = Convert.ToSingle(
        assessments?.GetValueOrDefault("AssessmentUnderCover") ?? 0f) > 0.5f;
      var gates = obj.Values.GetValueOrDefault("RideStationsObj") is ulong stationsId &&
        stationGates.TryGetValue(stationsId, out var found) ? found : default;
      Rides.Add(new ParkRide(kind, name, type, runningCost,
        placement.Item1, placement.Item2, placement.Item3, ticketPrice, modelSymbol,
        obj.Id,
        Convert.ToInt32(obj.Values.GetValueOrDefault("NCarsPerTrain") ?? 3),
        Convert.ToInt32(obj.Values.GetValueOrDefault("NTrains") ?? 1),
        Convert.ToInt32(obj.Values.GetValueOrDefault("FixableStatus") ?? 0),
        Convert.ToInt32(obj.Values.GetValueOrDefault("State") ?? 0),
        ratings.X, ratings.Y, ratings.Z,
        Convert.ToInt32(obj.Values.GetValueOrDefault("Popularity") ?? 0),
        underCover,
        Convert.ToSingle(assessments?.GetValueOrDefault("AssessmentValue") ?? 0f),
        gates.Entrance, gates.Exit,
        trainDistances.TryGetValue(obj.Id, out var trains)
          ? trains.OrderBy(train => train.Index).Select(train => train.Distance).ToArray()
          : null));
      rideObjects.Add(obj);
    }
  }

  // Research categories and the budget the park researches them with.
  private void LoadResearch(OpenCobra.OVL.Files.DatArchive dat) {
    foreach (var obj in dat.OfType("ResearchCategoryInstance")) {
      ResearchCategories.Add(new ParkResearchCategory(
        obj.Values.GetValueOrDefault("CategoryName") as string ?? string.Empty,
        Convert.ToInt32(obj.Values.GetValueOrDefault("CurrentLevel") ?? 0),
        Convert.ToInt32(obj.Values.GetValueOrDefault("Budget") ?? 0),
        Convert.ToInt32(obj.Values.GetValueOrDefault("DevelopCost") ?? 0),
        Convert.ToInt32(obj.Values.GetValueOrDefault("IsAvailable") ?? 0) != 0,
        Convert.ToInt32(obj.Values.GetValueOrDefault("IsHidden") ?? 0) != 0,
        Convert.ToInt32(obj.Values.GetValueOrDefault("IsInvented") ?? 0) != 0));
      researchObjects.Add(obj);
    }
    if (dat.OfType("SimpleResearch").FirstOrDefault() is not { } research) return;
    simpleResearchObject = research;
    ResearchMonthlyBudget = Convert.ToInt32(research.Values.GetValueOrDefault("MonthlyBudget") ?? 0);
    ResearchMoneySpent = Convert.ToInt32(research.Values.GetValueOrDefault("MoneySpentOnCurrent") ?? 0);
    ResearchTimeSinceLastSpend = Convert.ToDouble(research.Values.GetValueOrDefault("TimeSinceLastSpend") ?? 0.0);
    if (research.Values.GetValueOrDefault("CurrentResearchItem") is ulong current) CurrentResearchItem = current;
    if (research.Values.GetValueOrDefault("PreviousResearchItem") is ulong previous) PreviousResearchItem = previous;
    if (research.Values.GetValueOrDefault("ResearchPriorities") is List<object> priorities)
      foreach (var priority in priorities) ResearchPriorities.Add(Convert.ToInt32(priority));
  }

  // Vendors run the park's stalls; each is assigned to a stall instance.
  private void LoadVendors(OpenCobra.OVL.Files.DatArchive dat) {
    foreach (var vendor in dat.OfType("Vendor")) {
      if (vendor.Values.GetValueOrDefault("AttractionInstance") is not ulong attraction) continue;
      var index = rideObjects.FindIndex(ride => ride.Id == attraction);
      if (index >= 0) VendorStalls.Add(index);
    }
  }

  // What each stall sells: its items' prices and how many have sold.
  private void LoadShopItems(OpenCobra.OVL.Files.DatArchive dat) {
    foreach (var obj in dat.OfType("ShopItemInstance")) {
      if (obj.Values.GetValueOrDefault("Stall") is not ulong stall) continue;
      var index = rideObjects.FindIndex(ride => ride.Id == stall);
      if (index < 0) continue;
      ShopItems.Add(new ParkShopItem(index,
        Convert.ToInt32(obj.Values.GetValueOrDefault("Price") ?? 0),
        Convert.ToInt32(obj.Values.GetValueOrDefault("TotalSold") ?? 0)));
      shopItemObjects.Add(obj);
    }
  }

  // Message console entries: a localization key plus the object it is about.
  private void LoadMessages(OpenCobra.OVL.Files.DatArchive dat) {
    foreach (var obj in dat.OfType("ObjectMessageConsoleEntry")) {
      var text = obj.Values.GetValueOrDefault("Text") switch {
        byte[] bytes => System.Text.Encoding.ASCII.GetString(bytes),
        string value => value,
        _ => string.Empty
      };
      Messages.Add(new ParkMessage(
        Convert.ToDouble(obj.Values.GetValueOrDefault("Time") ?? 0.0),
        text,
        obj.Values.GetValueOrDefault("Object") is ulong target ? target : 0,
        Convert.ToInt32(obj.Values.GetValueOrDefault("Panel") ?? 0)));
    }
    Messages.Sort((a, b) => a.Time.CompareTo(b.Time));
  }

  // Free-roaming animals: each stores its world position as a vector.
  private void LoadAnimals(OpenCobra.OVL.Files.DatArchive dat) {
    foreach (var obj in dat.Objects) {
      var kind = obj.TypeName switch {
        "Duck" => "duck",
        "Seagull" => "seagull",
        "Fish" => "fish",
        _ => null
      };
      if (kind == null) continue;
      if (obj.Values.GetValueOrDefault("TargetPos") is not System.Numerics.Vector3 position) continue;
      Animals.Add(new ParkAnimal(kind, position));
      animalObjects.Add(obj);
    }
  }

  // The park's weather: current and forecast state plus wind and fog settings.
  private void LoadWeather(OpenCobra.OVL.Files.DatArchive dat) {
    if (dat.OfType("Weather").FirstOrDefault() is not { } weather) return;
    weatherObject = weather;
    Weather.Type = Convert.ToInt32(weather.Values.GetValueOrDefault("Type") ?? 0);
    Weather.ForecastType = Convert.ToInt32(weather.Values.GetValueOrDefault("ForecastType") ?? 0);
    Weather.Temperature = Convert.ToInt32(weather.Values.GetValueOrDefault("Temperature") ?? 0);
    Weather.ForecastTemperature = Convert.ToInt32(weather.Values.GetValueOrDefault("ForecastTemperature") ?? 0);
    Weather.SequenceDelay = Convert.ToDouble(weather.Values.GetValueOrDefault("SequenceDelay") ?? 0.0);
    Weather.ForecastDelay = Convert.ToDouble(weather.Values.GetValueOrDefault("ForecastDelay") ?? 0.0);
    Weather.WindSpeed = Convert.ToSingle(weather.Values.GetValueOrDefault("WindSpeed") ?? 0f);
    Weather.Climate = Convert.ToInt32(weather.Values.GetValueOrDefault("Climate") ?? 0);
  }

  // The scenery catalog: every SID entry with its unlock flags.
  private void LoadSceneryTypes(OpenCobra.OVL.Files.DatArchive dat) {
    foreach (var obj in dat.OfType("SIDDatabaseEntry")) {
      SceneryTypes.Add(new ParkSceneryType(
        obj.Values.GetValueOrDefault("SYMBOLNAME") as string ?? string.Empty,
        obj.Values.GetValueOrDefault("OVERLAYFILENAME") as string ?? string.Empty,
        Convert.ToInt32(obj.Values.GetValueOrDefault("IsAvailable") ?? 0) != 0,
        Convert.ToInt32(obj.Values.GetValueOrDefault("IsHidden") ?? 0) != 0,
        Convert.ToInt32(obj.Values.GetValueOrDefault("IsInvented") ?? 0) != 0));
      sceneryTypeObjects.Add(obj);
    }
  }

  /// <summary>
  /// The scenery symbols the park may place now: available, not hidden and researched.
  /// </summary>
  public IEnumerable<string> UnlockedScenery() =>
    SceneryTypes.Where(type => type.Available && !type.Hidden && type.Invented && type.Symbol.Length > 0)
      .Select(type => type.Symbol).Distinct(StringComparer.OrdinalIgnoreCase);

  // The attraction catalog: every AID entry with its unlock flags.
  private void LoadAttractionTypes(OpenCobra.OVL.Files.DatArchive dat) {
    foreach (var obj in dat.OfType("AIDDatabaseEntry")) {
      AttractionTypes.Add(new ParkAttractionType(
        obj.Values.GetValueOrDefault("SYMBOLNAME") as string ?? string.Empty,
        obj.Values.GetValueOrDefault("OVERLAYFILENAME") as string ?? string.Empty,
        Convert.ToInt32(obj.Values.GetValueOrDefault("IsAvailable") ?? 0) != 0,
        Convert.ToInt32(obj.Values.GetValueOrDefault("IsHidden") ?? 0) != 0,
        Convert.ToInt32(obj.Values.GetValueOrDefault("IsInvented") ?? 0) != 0,
        Convert.ToInt32(obj.Values.GetValueOrDefault("ATTRTYPE") ?? 0)));
      attractionTypeObjects.Add(obj);
    }
  }

  /// <summary>
  /// The attraction symbols the park may build now: available, not hidden and researched.
  /// </summary>
  public IEnumerable<string> UnlockedAttractions() =>
    AttractionTypes.Where(type => type.Available && !type.Hidden && type.Invented && type.Symbol.Length > 0)
      .Select(type => type.Symbol).Distinct(StringComparer.OrdinalIgnoreCase);

  /// <summary>
  /// The ride kind an attraction symbol builds as: <c>stall</c> for shops and stalls
  /// (the archive's attribute type 4), <c>ride</c> otherwise.
  /// </summary>
  public string KindOf(string symbol) =>
    AttractionTypes.FirstOrDefault(type =>
      string.Equals(type.Symbol, symbol, StringComparison.OrdinalIgnoreCase))?.AttributeType == 4
      ? "stall" : "ride";

  // Staff the park file saved: each role stands on its average tile when it has one.
  private void LoadStaff(OpenCobra.OVL.Files.DatArchive dat) {
    void Load(string typeName, List<(int X, int Y)> into) {
      foreach (var obj in dat.OfType(typeName)) {
        var column = obj.Values.GetValueOrDefault("AvgTileCol");
        var row = obj.Values.GetValueOrDefault("AvgTileRow");
        var x = column is float columnF ? (int)columnF : Convert.ToInt32(column ?? -1);
        var y = row is float rowF ? (int)rowF : Convert.ToInt32(row ?? -1);
        if (x < 0 || y < 0) {
          x = Convert.ToInt32(obj.Values.GetValueOrDefault("StartCol") ?? -1);
          y = Convert.ToInt32(obj.Values.GetValueOrDefault("StartRow") ?? -1);
        }
        if (x >= 0 && y >= 0) into.Add((x, y));
      }
    }
    Load("Handyman", Handymen);
    Load("Mechanic", Mechanics);
    Load("SecurityGuard", Guards);
  }

  // Placed scenery items and the guest population.
  private void LoadScenery(OpenCobra.OVL.Files.DatArchive dat) {
    foreach (var obj in dat.Objects) {
      if (obj.TypeName != "SceneryItem") continue;
      if (obj.Values.GetValueOrDefault("SceneryItemDataField") is not Dictionary<string, object?> placement)
        continue;
      Scenery.Add(new ParkScenery(
        ResolveSymbol(dat, obj.Values.GetValueOrDefault("DATABASEENTRY")),
        Convert.ToInt32(placement.GetValueOrDefault("POSX") ?? 0),
        Convert.ToInt32(placement.GetValueOrDefault("POSZ") ?? 0),
        Convert.ToSingle(placement.GetValueOrDefault("HEIGHT") ?? 0f),
        Convert.ToInt32(placement.GetValueOrDefault("DIRECTION") ?? 0)));
      // The park entrance is a scenery item wearing the entrance behaviour.
      if (HasBehaviour(dat, obj, "ParkEntranceBehaviour"))
        Entrances.Add((Convert.ToInt32(placement.GetValueOrDefault("POSX") ?? 0),
          Convert.ToInt32(placement.GetValueOrDefault("POSZ") ?? 0)));
    }
    // Each guest's money lives in its CashInfo dictionary, and its mood,
    // energy and nausea in CurrentHealth, all as 0-1 floats.
    foreach (var guest in dat.OfType("Guest")) {
      Guests++;
      guestObjects.Add(guest);
      if (guest.Values.GetValueOrDefault("CashInfo") is Dictionary<string, object?> cash)
        GuestWallets.Add(Convert.ToInt64(cash.GetValueOrDefault("CurrentCash") ?? 0));
      else GuestWallets.Add(0);
      if (guest.Values.GetValueOrDefault("CurrentHealth") is Dictionary<string, object?> health) {
        GuestEnergy.Add(Convert.ToSingle(health.GetValueOrDefault("EnergyF") ?? 1f));
        GuestHappiness.Add(Convert.ToSingle(health.GetValueOrDefault("HappinessF") ?? 1f));
        GuestNausea.Add(Convert.ToSingle(health.GetValueOrDefault("NauseaF") ?? 0f));
      } else {
        GuestEnergy.Add(1f);
        GuestHappiness.Add(1f);
        GuestNausea.Add(0f);
      }
      GuestFavouriteRides.Add(guest.Values.GetValueOrDefault("FavouriteRide") is ulong favourite
        ? favourite : 0);
      GuestNauseaTolerance.Add(Convert.ToInt32(guest.Values.GetValueOrDefault("NauseaTolerance") ?? 0));
      GuestInPark.Add(Convert.ToInt32(guest.Values.GetValueOrDefault("IsInPark") ?? 0) != 0);
      GuestIsAvatar.Add(Convert.ToInt32(guest.Values.GetValueOrDefault("IsAvatar") ?? 0) != 0);
      GuestAngry.Add(Convert.ToInt32(guest.Values.GetValueOrDefault("AngryFace") ?? 0) != 0);
      GuestConsuming.Add(Convert.ToSingle(guest.Values.GetValueOrDefault("ConsumingAmount") ?? 0f));
      GuestGroups.Add(guest.Values.GetValueOrDefault("GuestGroup") is ulong group ? group : 0);
      GuestBadFood.Add(Convert.ToSingle(guest.Values.GetValueOrDefault("BadFoodTime") ?? 0f));
      GuestTileX.Add(guest.Values.GetValueOrDefault("AvgTileCol") is float column
        ? Convert.ToInt32(column) : -1);
      GuestTileY.Add(guest.Values.GetValueOrDefault("AvgTileRow") is float row
        ? Convert.ToInt32(row) : -1);
    }
  }

  private static string ResolveSymbol(OpenCobra.OVL.Files.DatArchive dat, object? reference) =>
    reference is ulong id && dat.ObjectsById.TryGetValue(id, out var entry)
      ? entry.Values.GetValueOrDefault("SYMBOLNAME") as string ?? string.Empty
      : string.Empty;

  // Whether a scenery item's behaviour array references an object of the type.
  private static bool HasBehaviour(OpenCobra.OVL.Files.DatArchive dat, OpenCobra.OVL.Files.DatObject obj,
    string typeName) {
    if (obj.Values.GetValueOrDefault("BehaviourArray") is not System.Collections.IEnumerable list) return false;
    foreach (var item in list)
      if (item is ulong id && dat.ObjectsById.TryGetValue(id, out var entry) &&
          entry.TypeName == typeName) return true;
    return false;
  }

  // Water bodies: a shared surface height plus the tiles each covers.
  private void LoadWater(OpenCobra.OVL.Files.DatArchive dat, Terrain terrain) {
    if (dat.OfType("WaterManager").FirstOrDefault()?.Values.GetValueOrDefault("WaterManager")
        is not byte[] blob || blob.Length < 6) return;
    var bodyCount = BitConverter.ToUInt32(blob, 2);
    var offset = 6;
    for (var body = 0; body < bodyCount && offset + 8 <= blob.Length; body++) {
      var surfaceMetres = BitConverter.ToSingle(blob, offset);
      var tileCount = BitConverter.ToUInt32(blob, offset + 4);
      offset += 8;
      var tiles = new List<(int X, int Y)>();
      for (var t = 0; t < tileCount && offset + 4 <= blob.Length; t++, offset += 4)
        tiles.Add((blob[offset], blob[offset + 1]));
      var height = (ushort)Math.Clamp(
        MathF.Round(surfaceMetres / Terrain.HeightStep), 0, ushort.MaxValue);
      TryPlaceWaterPool(tiles, height, terrain);
    }
  }

  /// <summary>
  /// Every placed <see cref="WaterPool"/>. Prefer <see cref="WaterTiles"/> for tile-based lookups; this
  /// list exists for iteration (e.g. rendering every pool) and O(1) removal by reference.
  /// </summary>
  public List<WaterPool> WaterPools { get; } = [];

  /// <summary>
  /// Maps each tile a <see cref="WaterPool"/> covers to that pool, so a tile query resolves its pool
  /// (if any) in O(1) without scanning <see cref="WaterPools"/>. Multiple tiles alias the same
  /// <see cref="WaterPool"/> reference.
  /// </summary>
  public Dictionary<(int X, int Y), WaterPool> WaterTiles { get; } = [];

  /// <summary>
  /// Every placed <see cref="SceneryPlacement"/>. Placement data lives directly on <see cref="Park"/>,
  /// not a separate "scenery layer" type — see <c>.agents/plans/features/scenery-placement-registry.md</c>.
  /// </summary>
  public List<SceneryPlacement> SceneryPlacements { get; } = [];

  public Park(int buildableWidth = DefaultMapSize, int buildableHeight = DefaultMapSize) {
    float halfWidth = (buildableWidth * TileSize) / 2.0f;
    float borderOffset = OutOfBoundsBorder * TileSize;

    BuildableBounds = (
      new Vector2(-halfWidth, borderOffset),
      new Vector2(halfWidth, borderOffset + (buildableHeight * TileSize))
    );
  }

  /// <summary>
  /// Attempts to place <paramref name="tile"/> at <c>(tileX, tileY)</c>.
  /// </summary>
  /// <remarks>
  /// An at-grade tile (<see cref="PathTile.Raised"/> is <c>false</c>) is rejected if the underlying
  /// <paramref name="terrain"/> tile is missing or steeper than <see cref="AtGradePathMaxRise"/> across
  /// its four corners; a raised tile is never constrained by terrain steepness.
  /// </remarks>
  /// <returns><c>true</c> if the tile was placed, <c>false</c> if the placement was rejected.</returns>
  public bool TryPlacePath(int tileX, int tileY, Terrain terrain, PathTile tile) {
    var x = (tileX + 0.5f) * TileSize;
    var y = (tileY + 0.5f) * TileSize;
    if (x < BuildableBounds.Min.X || y < BuildableBounds.Min.Y ||
        x > BuildableBounds.Max.X || y > BuildableBounds.Max.Y) return false;
    if (Rides.Any(ride => ride.Column == tileX && ride.Row == tileY)) return false;
    if (!tile.Raised && !IsAtGradePathPlaceable(tileX, tileY, terrain)) return false;

    Paths[(tileX, tileY)] = tile;
    return true;
  }

  /// <summary>
  /// Whether terrain at <c>(tileX, tileY)</c> is flat enough (rise under <see cref="AtGradePathMaxRise"/>
  /// across the tile's four corners) to place an at-grade path on.
  /// </summary>
  public static bool IsAtGradePathPlaceable(int tileX, int tileY, Terrain terrain) {
    if (!terrain.HasTile(tileX, tileY)) return false;

    var corners = terrain.GetCorners(tileX, tileY);
    var min = ushort.MaxValue;
    var max = ushort.MinValue;
    foreach (var corner in corners) {
      if (corner.Height < min) min = corner.Height;
      if (corner.Height > max) max = corner.Height;
    }
    return max - min < AtGradePathMaxRise;
  }

  /// <summary>
  /// Whether the path tile at <c>(tileX, tileY)</c> connects to its neighbor across <paramref name="edge"/>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Both tiles must have a placed path, and must agree on <see cref="PathTile.Raised"/> — a raised
  /// path never auto-connects to an at-grade one.
  /// </para>
  /// <para>
  /// Raised tiles connect when their shared edge height matches exactly (see
  /// <see cref="PathTile.GetRaisedEdgeHeight"/>). At-grade tiles connect when the underlying
  /// <paramref name="terrain"/> corner heights on the shared edge differ by no more than half of
  /// <see cref="AtGradePathMaxRise"/> — looser than an exact match, since gentle terrain undulation
  /// under 1m is still placeable at-grade in the first place.
  /// </para>
  /// </remarks>
  public bool IsPathConnected(int tileX, int tileY, Edge edge, Terrain terrain) {
    if (!Paths.TryGetValue((tileX, tileY), out var tile)) return false;

    var (dx, dy) = edge.Offset();
    var neighborX = tileX + dx;
    var neighborY = tileY + dy;
    if (!Paths.TryGetValue((neighborX, neighborY), out var neighbor)) return false;
    if (tile.Raised != neighbor.Raised) return false;

    if (tile.Raised) {
      return tile.GetRaisedEdgeHeight(edge) == neighbor.GetRaisedEdgeHeight(edge.Opposite());
    }

    var (thisC1, thisC2) = terrain.GetEdgeCornerHeights(tileX, tileY, edge);
    var (thatC1, thatC2) = terrain.GetEdgeCornerHeights(neighborX, neighborY, edge.Opposite());
    var diff = Math.Max(Math.Abs(thisC1 - thatC1), Math.Abs(thisC2 - thatC2));
    return diff <= AtGradePathMaxRise / 2;
  }

  /// <summary>
  /// Places a <see cref="WaterPool"/> covering exactly <paramref name="tiles"/>, at a flat surface
  /// height of <paramref name="height"/>.
  /// </summary>
  /// <remarks>
  /// Terrain height is untouched by this call; a pool is a separate overlay traced over existing
  /// terrain shape at creation time (see <c>.agents/plans/features/terrain-heightmap.md</c>, "Water is
  /// per-pool"). Perimeter-tracing/flood-fill from a seed tile is not implemented here — the caller
  /// supplies the already-decided tile set, the same way <see cref="TryPlacePath"/> takes an
  /// already-decided <see cref="PathTile"/> rather than routing one.
  /// </remarks>
  /// <returns>
  /// <c>true</c> if the pool was placed; <c>false</c> if <paramref name="tiles"/> is empty, any tile is
  /// off-grid, or any tile already belongs to another pool.
  /// </returns>
  public bool TryPlaceWaterPool(IEnumerable<(int X, int Y)> tiles, ushort height, Terrain terrain, bool isOcean = false) {
    var tileList = tiles as ICollection<(int X, int Y)> ?? [.. tiles];
    if (tileList.Count == 0) return false;

    foreach (var tile in tileList) {
      if (!terrain.HasTile(tile.X, tile.Y)) return false;
      if (WaterTiles.ContainsKey(tile)) return false;
    }

    var pool = new WaterPool(height, tileList, isOcean);
    WaterPools.Add(pool);
    foreach (var tile in tileList) WaterTiles[tile] = pool;
    return true;
  }

  /// <summary>
  /// Removes the <see cref="WaterPool"/> covering <c>(tileX, tileY)</c>, if any, along with every other
  /// tile it covers.
  /// </summary>
  /// <remarks>
  /// A terrain edit invalidates the whole pool it touches, not just the edited tile — see
  /// <c>.agents/plans/features/terrain-heightmap.md</c>, "Terrain edits invalidate whole pools, not
  /// partial regions." Re-creating a pool after an edit means re-running placement, not reshaping this
  /// one.
  /// </remarks>
  /// <returns><c>true</c> if a pool was found and removed.</returns>
  public bool InvalidateWaterPoolAt(int tileX, int tileY) {
    if (!WaterTiles.TryGetValue((tileX, tileY), out var pool)) return false;

    WaterPools.Remove(pool);
    foreach (var tile in pool.Tiles) WaterTiles.Remove(tile);
    return true;
  }

  /// <summary>
  /// Raises a terrain corner via <see cref="Terrain.RaiseCorner"/>, then invalidates any
  /// <see cref="WaterPool"/> covering a tile whose height actually changed as a result (the edited tile
  /// and every neighbor sharing that corner).
  /// </summary>
  public void RaiseTerrainCorner(
    Terrain terrain,
    int tileX,
    int tileY,
    TerrainCornerSlot slot,
    int delta,
    Func<int, int, TerrainCornerSlot, ushort>? maxHeightQuery = null) {
    terrain.RaiseCorner(tileX, tileY, slot, delta, maxHeightQuery);
    InvalidateWaterPoolsSharingCorner(terrain, tileX, tileY, slot);
  }

  /// <summary>
  /// Lowers a terrain corner via <see cref="Terrain.LowerCorner"/>, then invalidates any
  /// <see cref="WaterPool"/> covering a tile whose height actually changed as a result (the edited tile
  /// and every neighbor sharing that corner).
  /// </summary>
  public void LowerTerrainCorner(
    Terrain terrain,
    int tileX,
    int tileY,
    TerrainCornerSlot slot,
    int delta,
    Func<int, int, TerrainCornerSlot, ushort>? minHeightQuery = null) {
    terrain.LowerCorner(tileX, tileY, slot, delta, minHeightQuery);
    InvalidateWaterPoolsSharingCorner(terrain, tileX, tileY, slot);
  }

  /// <summary>
  /// Sets a terrain corner height via <see cref="Terrain.SetCornerHeight"/> (detaching the edge, unlike
  /// <see cref="RaiseTerrainCorner"/>/<see cref="LowerTerrainCorner"/>), then invalidates any
  /// <see cref="WaterPool"/> covering <c>(tileX, tileY)</c>.
  /// </summary>
  /// <remarks>
  /// Only the edited tile's own pool is invalidated: unlike raise/lower, this doesn't propagate to
  /// neighboring tiles, so no other tile's height actually changed.
  /// </remarks>
  public void SetTerrainCornerHeight(Terrain terrain, int tileX, int tileY, TerrainCornerSlot slot, ushort height) {
    terrain.SetCornerHeight(tileX, tileY, slot, height);
    InvalidateWaterPoolAt(tileX, tileY);
  }

  private void InvalidateWaterPoolsSharingCorner(Terrain terrain, int tileX, int tileY, TerrainCornerSlot slot) {
    foreach (var (x, y) in terrain.GetTilesSharingCorner(tileX, tileY, slot))
      InvalidateWaterPoolAt(x, y);
  }

  /// <summary>
  /// Attempts to place a scenery instance per <paramref name="placement"/>.
  /// </summary>
  /// <remarks>
  /// A multi-tile <see cref="Simulation.Placement.FullTile"/> footprint (see
  /// <see cref="SceneryDefinition.FootprintWidth"/>/<see cref="SceneryDefinition.FootprintHeight"/>)
  /// requires a level pad: every corner across the rotated footprint's covered tiles must agree, or
  /// placement is rejected outright — mirroring the "Flatten for Scenery and Rides" terrain tool and
  /// the same flatness-gate shape <see cref="IsAtGradePathPlaceable"/> uses for paths, rather than
  /// averaging or picking an anchor corner. Single-tile footprints and edge-mounted/sub-tile
  /// placements (which conform to slope, see <see cref="GetSceneryHeight"/>) have no such constraint.
  /// </remarks>
  /// <returns>
  /// <c>true</c> if the placement was recorded; <c>false</c> if <see cref="SceneryPlacement.ObjectKey"/>
  /// isn't registered, the anchor tile is off-grid, or a multi-tile footprint isn't level.
  /// </returns>
  public bool TryPlaceScenery(SceneryPlacement placement, SceneryRegistry registry, Terrain terrain) {
    if (!registry.TryGetDefinition(placement.ObjectKey, out var definition)) return false;
    if (!terrain.HasTile(placement.TileX, placement.TileY)) return false;

    if (definition.Placement == Placement.FullTile) {
      var (width, height) = GetRotatedFootprint(definition, placement.Rotation);
      if ((width > 1 || height > 1) && !IsFootprintLevel(placement.TileX, placement.TileY, width, height, terrain))
        return false;
    }

    SceneryPlacements.Add(placement);
    return true;
  }

  /// <summary>
  /// Returns the terrain height(s) a placed scenery instance should render at, per the sampling rule
  /// its <see cref="Simulation.Placement"/> implies.
  /// </summary>
  /// <remarks>
  /// <see cref="Simulation.Placement.FullTile"/>/<see cref="Simulation.Placement.Quarter"/>/
  /// <see cref="Simulation.Placement.Half"/>/<see cref="Simulation.Placement.Corner"/>/
  /// <see cref="Simulation.Placement.PathCenter"/> are single-sample: both returned values are the
  /// average height across the anchor tile's four corners (exactly the anchor corner's height when the
  /// tile is flat, which a multi-tile <c>FullTile</c> footprint is guaranteed to be by
  /// <see cref="TryPlaceScenery"/>). <see cref="Simulation.Placement.PathEdgeInner"/>/
  /// <see cref="Simulation.Placement.PathEdgeOuter"/>/<see cref="Simulation.Placement.PathEdgeJoin"/>/
  /// <see cref="Simulation.Placement.Wall"/> are edge-conforming: the two returned values are the
  /// heights of the two corners bounding <see cref="SceneryPlacement.Rotation"/>'s edge, so the
  /// object's mesh can follow the terrain's slope along that edge instead of sitting at one flat
  /// height.
  /// </remarks>
  public static (ushort Near, ushort Far) GetSceneryHeight(SceneryPlacement placement, SceneryDefinition definition, Terrain terrain) {
    switch (definition.Placement) {
      case Placement.PathEdgeInner:
      case Placement.PathEdgeOuter:
      case Placement.PathEdgeJoin:
      case Placement.Wall: {
        var (c1, c2) = terrain.GetEdgeCornerHeights(placement.TileX, placement.TileY, placement.Rotation);
        return (c1, c2);
      }
      default: {
        var sum = 0;
        foreach (var corner in terrain.GetCorners(placement.TileX, placement.TileY)) sum += corner.Height;
        var average = (ushort)(sum / Terrain.CornersPerTile);
        return (average, average);
      }
    }
  }

  /// <summary>
  /// Returns <paramref name="definition"/>'s footprint, swapping width/height when
  /// <paramref name="rotation"/> is <see cref="Edge.West"/>/<see cref="Edge.East"/> — a 90°/270° turn
  /// relative to the unrotated <see cref="Edge.South"/>/<see cref="Edge.North"/> orientations.
  /// </summary>
  private static (int Width, int Height) GetRotatedFootprint(SceneryDefinition definition, Edge rotation)
    => rotation is Edge.West or Edge.East
      ? (definition.FootprintHeight, definition.FootprintWidth)
      : (definition.FootprintWidth, definition.FootprintHeight);

  /// <summary>
  /// Whether every corner of the <paramref name="width"/>x<paramref name="height"/> tile rectangle
  /// anchored at <paramref name="tileX"/>, <paramref name="tileY"/> is on-grid and shares the same
  /// height.
  /// </summary>
  private static bool IsFootprintLevel(int tileX, int tileY, int width, int height, Terrain terrain) {
    ushort? reference = null;
    for (var dy = 0; dy < height; dy++) {
      for (var dx = 0; dx < width; dx++) {
        var x = tileX + dx;
        var y = tileY + dy;
        if (!terrain.HasTile(x, y)) return false;

        foreach (var corner in terrain.GetCorners(x, y)) {
          reference ??= corner.Height;
          if (corner.Height != reference) return false;
        }
      }
    }
    return true;
  }
}
