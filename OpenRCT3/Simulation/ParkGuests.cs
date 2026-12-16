// Park Guests
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;
using System.Collections.Generic;
using System.Linq;

namespace OpenRCT3.Simulation;

/// <summary>
/// One guest in the park.
/// </summary>
/// <param name="Id">Unique guest number.</param>
/// <param name="ArrivedAt">In-game minute the guest entered.</param>
/// <param name="StayMinutes">How long the guest stays, drawn around <see cref="ParkGuests.StayMinutes"/>.</param>
/// <param name="Spent">Money the guest has spent in the park.</param>
/// <param name="TileX">Path tile column the guest is on, or -1.</param>
/// <param name="TileY">Path tile row the guest is on, or -1.</param>
/// <param name="Walked">Path tiles the guest has walked.</param>
/// <param name="TargetRide">Index into Park.Rides the guest is heading for, or -1.</param>
/// <param name="Satisfaction">How happy the guest is; at 0 the guest leaves immediately (100 is fully satisfied).</param>
/// <param name="Hunger">How hungry the guest is, 0 (full) to 100 (starving).</param>
/// <param name="Thirst">How thirsty the guest is, 0 (sated) to 100 (parched).</param>
/// <param name="Wallet">Money the guest can still spend in the park.</param>
/// <param name="Energy">How rested the guest is, 0 (exhausted) to 100.</param>
/// <param name="Nausea">How sick the guest feels, 0 (fine) to 100.</param>
/// <param name="FavouriteRide">Object id of the guest's favourite ride, or 0.</param>
/// <param name="RidesTaken">Rides and stalls the guest has visited.</param>
/// <param name="GroupId">The group (family, friends) the guest moves with, or 0.</param>
/// <param name="Consuming">In-game minutes the guest is still eating or drinking.</param>
/// <param name="NauseaTolerance">How well the guest handles rides; higher gets less sick.</param>
/// <param name="QueueRide">Index into Park.Rides the guest is waiting in line for, or -1.</param>
/// <param name="Umbrella">Whether the guest is carrying an umbrella bought in the rain.</param>
/// <param name="SourceIndex">Position among the park file's Guest objects, or -1 for guests who arrived later.</param>
/// <param name="Leaving">Whether the guest is walking to the park entrance to leave.</param>
/// <param name="OnRide">In-game minutes left on the ride the guest is on, or 0.</param>
/// <param name="LastRide">Index into Park.Rides of the ride the guest was last on, or -1.</param>
/// <param name="QueueMinutes">In-game minutes the guest has waited in its current queue, or 0.</param>
/// <param name="Thought">What the guest is most concerned about right now, or empty.</param>
public sealed record ParkGuest(long Id, double ArrivedAt, double StayMinutes, long Spent = 0,
  int TileX = -1, int TileY = -1, long Walked = 0, int TargetRide = -1, double Satisfaction = 100,
  double Hunger = 0, double Thirst = 0, long Wallet = ParkGuests.StartingWallet, double Energy = 100,
  double Nausea = 0, ulong FavouriteRide = 0, int RidesTaken = 0, int NauseaTolerance = 0,
  ulong GroupId = 0, double Consuming = 0, int QueueRide = -1, bool Umbrella = false,
  int SourceIndex = -1, bool Leaving = false, double OnRide = 0, int LastRide = -1,
  double QueueMinutes = 0, string Thought = "") {
  /// <summary>In-game minute the guest leaves.</summary>
  public double LeavesAt => ArrivedAt + StayMinutes;
}

/// <summary>
/// Moves the park's guest population: arrivals attracted by the park's rides, departures
/// after each guest's stay, per-guest spending, and the entrance fee each arriving guest pays.
/// </summary>
/// <remarks>
/// Guests are individual entities with a randomized stay; arrivals scale with the ride
/// count and the initial population from the park file is spread across the stay window.
/// </remarks>
public class ParkGuests(Park park, ParkClock clock, ParkEconomy economy) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>Average in-game minutes a guest stays.</summary>
  public const double StayMinutes = 120;
  /// <summary>In-game minutes a guest spends on one ride.</summary>
  public const double RideMinutes = 5;
  /// <summary>In-game minutes between arrivals per ride.</summary>
  public const double MinutesPerArrivalPerRide = 30;
  /// <summary>In-game minutes a guest takes to walk from one path tile to the next.</summary>
  public const double MinutesPerTile = 2;
  /// <summary>Satisfaction lost per in-game minute in the park (fully drained over a 2.5-hour visit).</summary>
  public const double SatisfactionDecayPerMinute = 100.0 / 150;
  /// <summary>Satisfaction gained by reaching a ride.</summary>
  public const double SatisfactionPerRide = 40;
  /// <summary>Hunger gained per in-game minute (starving over a four-hour visit).</summary>
  public const double HungerPerMinute = 100.0 / 240;
  /// <summary>Thirst gained per in-game minute (parched faster than hungry).</summary>
  public const double ThirstPerMinute = 100.0 / 180;
  /// <summary>Money each guest brings into the park.</summary>
  public const long StartingWallet = 2000;
  /// <summary>Energy lost per path tile walked.</summary>
  public const double EnergyPerTile = 0.5;
  /// <summary>Energy recovered per in-game minute while resting.</summary>
  public const double EnergyRecoveryPerMinute = 0.2;
  /// <summary>Nausea gained per ride taken.</summary>
  public const double NauseaPerRide = 5;
  /// <summary>Nausea recovered per in-game minute.</summary>
  public const double NauseaRecoveryPerMinute = 0.5;
  /// <summary>In-game minutes a meal or drink keeps a guest sated.</summary>
  public const double ConsumingMinutes = 10;
  /// <summary>In-game minutes of queueing that double the mood drain.</summary>
  public const double QueuePatienceMinutes = 30;
  /// <summary>How far a need must go (0-100) before it becomes the guest's thought.</summary>
  public const double ThoughtThreshold = 70;
  /// <summary>Chance in 1/1000 per guest-minute that a walking guest drops litter.</summary>
  public const int LitterChancePerMille = 1;
  /// <summary>Satisfaction below which a guest may vandalize the park.</summary>
  public const double VandalSatisfaction = 30;
  /// <summary>Chance in 1/1000 per unhappy guest-minute that a guest vandalizes something.</summary>
  public const int VandalChancePerMille = 1;
  /// <summary>Price of an umbrella, in game units.</summary>
  public const long UmbrellaPrice = 300;
  /// <summary>Chance in 1/1000 per guest-minute that a guest in the rain buys an umbrella.</summary>
  public const int UmbrellaChancePerMille = 5;
  /// <summary>Extra satisfaction decay for a guest caught in the rain without an umbrella.</summary>
  public const double RainDecayMultiplier = 1.5;

  private readonly List<ParkGuest> inPark = [];
  private double gameMinutes;
  private double arrivalCredit;
  private long nextId;
  private ulong nextGroupId = 1;
  private int nextSpender;
  private uint random = 0x9E3779B9;
  private bool seeded;
  private TimeSpan lastGameTime;
  private double walkCredit;
  private readonly (int X, int Y)[] steps = [(1, 0), (-1, 0), (0, 1), (0, -1)];
  // Path distance to each ride, rebuilt when the path network changes.
  private readonly Dictionary<int, (int PathCount, Dictionary<(int X, int Y), int> Field)> distanceFields = [];
  // Archive guest indexes that have left the park, marked out of it on the next save.
  private readonly HashSet<int> departedSources = [];
  // The entrance tile guests walk in and out on, and the distance to it.
  private readonly List<(int X, int Y)> entranceTiles = [];
  private Dictionary<(int X, int Y), int>? entranceField;
  private int entrancePaths = -1;
  // Guests waiting in each queue line, head first, keyed like Park.QueueLines.
  private readonly List<List<long>> queueLineGuests = [];

  private ParkGuest[] snapshot = [];

  /// <summary>
  /// Guests currently in the park, as of the last update. This is a copy, so
  /// another thread may read it while the simulation runs.
  /// </summary>
  public IReadOnlyList<ParkGuest> Guests => snapshot;

  /// <summary>Raised with the ride index when a guest reaches (boards) its target ride.</summary>
  public event Action<int>? RideBoarded;
  /// <summary>Raised with the ride index when a waiting guest leaves its queue without boarding.</summary>
  public event Action<int>? QueueAbandoned;
  /// <summary>Raised with a path tile when a guest drops a piece of litter there.</summary>
  public event Action<(int X, int Y)>? Littered;
  /// <summary>Raised with a path tile when an unhappy guest vandalizes it.</summary>
  public event Action<(int X, int Y)>? Vandalized;
  /// <summary>Whether a guard covers a tile, which prevents vandalism there; hosts wire this to security.</summary>
  public Func<(int X, int Y), bool>? IsGuarded;
  /// <summary>Satisfaction per minute entertainers add at a tile; hosts wire this to the entertainers.</summary>
  public Func<(int X, int Y), double>? Entertainment;
  /// <summary>Whether it is raining; hosts wire this to the weather. Guests buy umbrellas and get soaked.</summary>
  public Func<bool>? IsRaining;
  /// <summary>Whether a ride is broken down; hosts wire this to the rides system.</summary>
  public Func<int, bool>? IsRideBroken;
  /// <summary>Whether the park has closed a ride; hosts wire this to the ride queue.</summary>
  public Func<int, bool>? IsRideClosed;
  /// <summary>Decides what a guest at a ride does; the flag says it is already queued. Hosts wire this to the ride queue.</summary>
  public Func<int, bool, RideAccess>? Access;
  /// <summary>Estimated queue wait for a ride, in in-game minutes; hosts wire this to the ride queue.</summary>
  public Func<int, double>? QueueMinutes;
  /// <summary>In-game minutes of queueing a guest accepts before trying another ride.</summary>
  public const double MaxWaitMinutes = 20;
  /// <summary>Scales guest arrivals, e.g. by the weather; hosts wire this to the weather system.</summary>
  public Func<double>? ArrivalFactor;
  /// <summary>
  /// Whether the player has closed the park. Closed gates stop arrivals even
  /// during opening hours; the guests already inside keep going and leave.
  /// </summary>
  public bool Closed { get; set; }
  /// <summary>Raised after each update with a snapshot of the guests; hosts use it for rendering.</summary>
  public event Action<IReadOnlyList<ParkGuest>>? Updated;
  /// <summary>Guests currently in the park.</summary>
  public int Count => inPark.Count;
  /// <summary>Guests that have entered since the park loaded.</summary>
  public long Arrivals { get; private set; }
  /// <summary>Guests that have left since the park loaded.</summary>
  public long Departures { get; private set; }
  /// <summary>Guests who left before their stay ended because they were unhappy.</summary>
  public long UnhappyDepartures { get; private set; }
  /// <summary>Guests who left before their stay ended because their wallet was empty.</summary>
  public long BrokeDepartures { get; private set; }
  /// <summary>Vandalism attempts by unhappy guests since the park loaded.</summary>
  public long VandalAttempts { get; private set; }
  /// <summary>Vandalisms that actually happened since the park loaded.</summary>
  public long Vandalisms { get; private set; }
  /// <summary>Guest-minutes spent near an entertainer since the park loaded.</summary>
  public double EntertainedMinutes { get; private set; }
  /// <summary>Umbrellas sold to guests since the park loaded.</summary>
  public long UmbrellasSold { get; private set; }
  /// <summary>Guests in the park carrying an umbrella.</summary>
  public int UmbrellaHolders => inPark.Count(guest => guest.Umbrella);
  /// <summary>Guests standing in the park's queue lines right now.</summary>
  public int InQueueLines => queueLineGuests.Sum(list => list.Count);
  /// <summary>Guests walking to the entrance to leave right now.</summary>
  public int Leaving => inPark.Count(guest => guest.Leaving);
  /// <summary>Guests on a ride right now.</summary>
  public int OnRides => inPark.Count(guest => guest.OnRide > 0);

  /// <summary>
  /// The live state of the guests the park file seeded, keyed by file order, for saving.
  /// Departed guests are reported out of the park; guests who arrived later have no
  /// archive object and are left out.
  /// </summary>
  public IReadOnlyList<Park.GuestState> GuestStates() {
    var states = inPark.Where(guest => guest.SourceIndex >= 0)
      .Select(guest => new Park.GuestState(guest.SourceIndex, guest.Wallet,
        (float)(guest.Satisfaction / 100), (float)(guest.Nausea / 100),
        (float)(guest.Energy / 100), guest.TileX, guest.TileY))
      .ToList();
    states.AddRange(departedSources.Select(index =>
      new Park.GuestState(index, 0, 0, 0, 0, InPark: false)));
    return states;
  }
  /// <summary>Entrance fees collected since the park loaded.</summary>
  public long EntranceIncome { get; private set; }
  /// <summary>Money the guests in the park have spent since the park loaded.</summary>
  public long GuestSpending { get; private set; }
  /// <summary>Average planned stay of the guests in the park, in in-game minutes.</summary>
  public double AverageStay => inPark.Count == 0 ? 0 : inPark.Average(guest => guest.StayMinutes);
  /// <summary>Average money spent per guest in the park.</summary>
  public double AverageSpent => inPark.Count == 0 ? 0 : inPark.Average(guest => guest.Spent);

  // Deterministic xorshift so runs are reproducible.
  private uint NextRandom() {
    random ^= random << 13;
    random ^= random >> 17;
    random ^= random << 5;
    return random;
  }

  private double NextStay() => StayMinutes * (0.5 + (NextRandom() % 1000) / 1000.0);

  // The queue line serving a ride, or -1 when the park has none for it.
  private int QueueLineFor(int rideIndex) {
    for (var i = 0; i < park.QueueLines.Count; i++)
      if (park.QueueLines[i].RideIndex == rideIndex) return i;
    return -1;
  }

  // Guests one queue tile holds: the line's capacity spread over its tiles.
  private static int GuestsPerQueueTile(ParkQueueLine line) =>
    Math.Max(1, (int)Math.Ceiling(line.Size / (double)Math.Max(1, line.Tiles.Count)));

  // Guests a queue line holds.
  private static int QueueLineCapacity(ParkQueueLine line) =>
    line.Size > 0 ? line.Size : GuestsPerQueueTile(line) * line.Tiles.Count;

  // The tile a guest at the given place in line stands on.
  private static (int X, int Y) QueueTile(ParkQueueLine line, int rank) =>
    line.Tiles[Math.Min(rank / GuestsPerQueueTile(line), line.Tiles.Count - 1)];

  // The guests in a queue line, head first, created on first use.
  private List<long> QueueLineList(int lineIndex) {
    while (queueLineGuests.Count <= lineIndex) queueLineGuests.Add([]);
    return queueLineGuests[lineIndex];
  }

  // Takes a guest out of whatever queue line it stands in.
  private void LeaveQueueLine(ParkGuest guest) {
    var lineIndex = QueueLineFor(guest.QueueRide);
    if (lineIndex < 0 || lineIndex >= queueLineGuests.Count) return;
    queueLineGuests[lineIndex].Remove(guest.Id);
  }

  // Applies a ride to the guest: its thrill, its nausea, and food when it is a stall.
  private ParkGuest Board(ParkGuest guest) {
    RideBoarded?.Invoke(guest.TargetRide);
    var stall = guest.TargetRide >= 0 && guest.TargetRide < park.Rides.Count &&
      park.Rides[guest.TargetRide].Kind == "stall";
    var fed = stall && (guest.Hunger > 20 || guest.Thirst > 20);
    return guest with {
      Satisfaction = Math.Min(100, guest.Satisfaction + RideSatisfaction(guest)),
      Hunger = fed ? 0 : guest.Hunger,
      Thirst = fed ? 0 : guest.Thirst,
      Consuming = fed ? ConsumingMinutes : guest.Consuming,
      Nausea = fed ? guest.Nausea : Math.Min(100, guest.Nausea + RideNausea(guest)),
      RidesTaken = guest.RidesTaken + 1,
      // A real ride keeps the guest on it for a while; a stall is a quick stop.
      OnRide = stall ? 0 : RideMinutes,
      LastRide = guest.TargetRide
    };
  }

  // Whether the park is outside its opening hours right now. A park may close
  // after midnight, in which case it is open across the day boundary.
  private bool IsClosed(DateTime now) {
    var opening = park.OpeningTimeMinutes;
    var closing = park.ClosingTimeMinutes;
    if (opening <= 0 && closing <= 0) return false;
    // Equal hours mean the park never closes.
    if (opening == closing) return false;
    var minutes = now.TimeOfDay.TotalMinutes;
    if (opening > closing) return minutes >= closing && minutes < opening;
    return minutes < opening || minutes >= closing;
  }

  // Places a guest on a path tile (at the park entrance when known), heading for a placed ride.
  private ParkGuest Enter(long id, double arrivedAt, double stay) {
    var guest = new ParkGuest(id, arrivedAt, stay);
    if (park.Paths.Count == 0) return guest;
    var tile = EntranceTile() ?? park.Paths.Keys.ElementAt((int)(NextRandom() % park.Paths.Count));
    return guest with { TileX = tile.X, TileY = tile.Y, TargetRide = PickRide(guest) };
  }

  // The path tiles guests walk in and out on: the one closest to each park entrance.
  public IReadOnlyList<(int X, int Y)> EntranceTiles() {
    if (entrancePaths != park.Paths.Count) {
      entrancePaths = park.Paths.Count;
      entranceTiles.Clear();
      entranceField = null;
    }
    if (entranceTiles.Count > 0 || park.Entrances.Count == 0 || park.Paths.Count == 0) return entranceTiles;
    foreach (var entrance in park.Entrances)
      entranceTiles.Add(park.Paths.Keys.OrderBy(path =>
        Math.Abs(path.X - entrance.X) + Math.Abs(path.Y - entrance.Y)).First());
    return entranceTiles;
  }

  // Arriving guests come in at a random gate.
  private (int X, int Y)? EntranceTile() {
    var tiles = EntranceTiles();
    return tiles.Count == 0 ? null : tiles[(int)(NextRandom() % tiles.Count)];
  }

  // Walking distance from every path tile to the nearest entrance.
  private Dictionary<(int X, int Y), int> EntranceField() {
    if (entranceField != null) return entranceField;
    var field = new Dictionary<(int X, int Y), int>();
    var queue = new Queue<(int X, int Y)>();
    foreach (var gate in EntranceTiles()) {
      field[gate] = 0;
      queue.Enqueue(gate);
    }
    while (queue.Count > 0) {
      var tile = queue.Dequeue();
      var next = field[tile] + 1;
      foreach (var step in steps) {
        var neighbour = (X: tile.X + step.X, Y: tile.Y + step.Y);
        if (!park.Paths.ContainsKey(neighbour) || field.ContainsKey(neighbour)) continue;
        field[neighbour] = next;
        queue.Enqueue(neighbour);
      }
    }
    return entranceField = field;
  }

  // A random ride that has a placement, or -1.
  // Breadth-first walking distance from every path tile to the ride, so guests
  // follow the path around corners instead of walking into dead ends.
  private Dictionary<(int X, int Y), int> DistanceField(int rideIndex) {
    if (distanceFields.TryGetValue(rideIndex, out var cached) && cached.PathCount == park.Paths.Count)
      return cached.Field;
    var field = new Dictionary<(int X, int Y), int>();
    var ride = rideIndex >= 0 && rideIndex < park.Rides.Count ? park.Rides[rideIndex] : null;
    if (ride != null && ride.Column >= 0 && ride.Row >= 0 && park.Paths.Count > 0) {
      // Guests head for a queue line's tail when the ride has one, else for the
      // ride tile (or the nearest path tile).
      var lineIndex = QueueLineFor(rideIndex);
      var queueTail = lineIndex >= 0 && park.QueueLines[lineIndex].Tiles.Count > 0
        ? park.QueueLines[lineIndex].Tiles[^1] : ((int X, int Y)?)null;
      var start = queueTail is { } tail && park.Paths.ContainsKey(tail)
        ? tail
        : ride.StationEntrance is { } gate && park.Paths.ContainsKey(gate)
          ? gate
          : park.Paths.ContainsKey((ride.Column, ride.Row))
            ? (X: ride.Column, Y: ride.Row)
            : park.Paths.Keys.OrderBy(tile =>
                Math.Abs(tile.X - ride.Column) + Math.Abs(tile.Y - ride.Row)).First();
      var queue = new Queue<(int X, int Y)>();
      field[start] = 0;
      queue.Enqueue(start);
      while (queue.Count > 0) {
        var tile = queue.Dequeue();
        var next = field[tile] + 1;
        foreach (var step in steps) {
          var neighbour = (X: tile.X + step.X, Y: tile.Y + step.Y);
          if (!park.Paths.ContainsKey(neighbour) || field.ContainsKey(neighbour)) continue;
          field[neighbour] = next;
          queue.Enqueue(neighbour);
        }
      }
    }
    distanceFields[rideIndex] = (park.Paths.Count, field);
    return field;
  }

  private int PickRide(ParkGuest guest) {
    var placed = park.Rides.Select((ride, index) => (ride, index))
      .Where(pair => pair.ride.Column >= 0 && pair.ride.Row >= 0)
      // A broken ride attracts nobody while it is down.
      .Where(pair => !(IsRideBroken?.Invoke(pair.index) ?? false)).ToList();
    if (placed.Count == 0) return -1;
    // A guest only heads for what it can afford; riding without paying serves nobody.
    placed = placed.Where(pair => pair.ride.TicketPrice <= guest.Wallet).ToList();
    if (placed.Count == 0) return -1;
    var hungry = guest.Hunger > 50 || guest.Thirst > 50;
    // Hungry or thirsty guests head for a stall when one is placed.
    if (hungry) {
      var stalls = placed.Where(pair => pair.ride.Kind == "stall").ToList();
      if (stalls.Count > 0) return stalls[(int)(NextRandom() % stalls.Count)].index;
    } else {
      // Otherwise only real rides are worth walking to.
      var rides = placed.Where(pair => pair.ride.Kind != "stall").ToList();
      if (rides.Count == 0) return -1;
      // Guests skip rides whose queue would make them wait too long, as long
      // as a shorter line exists.
      if (QueueMinutes != null) {
        var shortLines = rides.Where(pair => QueueMinutes(pair.index) <= MaxWaitMinutes).ToList();
        if (shortLines.Count > 0) rides = shortLines;
      }
      placed = rides;
    }
    // The favourite ride wins when it is placed.
    if (guest.FavouriteRide != 0) {
      var favourite = placed.FirstOrDefault(pair => pair.ride.ObjectId == guest.FavouriteRide);
      if (favourite.ride != null) return favourite.index;
    }
    // Otherwise weight the pick: exciting rides draw guests, intense ones put them off.
    var total = placed.Sum(pair => Appeal(pair.ride));
    var roll = NextRandom() / (double)uint.MaxValue * total;
    foreach (var pair in placed) {
      roll -= Appeal(pair.ride);
      if (roll > 0) continue;
      return pair.index;
    }
    return placed[^1].index;
  }

  // How much a guest wants a ride: excitement draws them in, intensity puts them off.
  private static double Appeal(ParkRide ride) =>
    Math.Max(0.1, ride.Excitement) / (1 + Math.Max(0, ride.Intensity) / 5.0);

  // The thrill a ride gives, from its excitement rating; stalls give the base amount.
  private double RideSatisfaction(ParkGuest guest) {
    var ride = guest.TargetRide >= 0 && guest.TargetRide < park.Rides.Count
      ? park.Rides[guest.TargetRide] : null;
    if (ride == null || ride.Kind == "stall") return SatisfactionPerRide;
    return SatisfactionPerRide * Math.Clamp(0.5 + ride.Excitement / 10.0, 0.2, 2.0);
  }

  // A sickening ride adds more nausea; a tolerant guest shrugs it off.
  private double RideNausea(ParkGuest guest) {
    var ride = guest.TargetRide >= 0 && guest.TargetRide < park.Rides.Count
      ? park.Rides[guest.TargetRide] : null;
    var rating = ride == null ? 1 : Math.Max(0.5, ride.Nausea);
    return NauseaPerRide * rating / (1 + guest.NauseaTolerance);
  }

  private void Arrive() {
    // Guests enter in small groups (families, friends) that move together.
    var group = 1 + (int)(NextRandom() % 4);
    var groupId = nextGroupId++;
    var first = inPark.Count;
    for (var i = 0; i < group; i++)
      inPark.Add(Enter(nextId++, gameMinutes, NextStay()) with { GroupId = groupId });
    Arrivals++;
    if (park.EntranceFee <= 0) return;
    // Every guest in the group pays the entrance fee from their wallet; those who
    // cannot afford it stay outside.
    for (var i = inPark.Count - 1; i >= first; i--) {
      if (inPark[i].Wallet < park.EntranceFee) {
        inPark.RemoveAt(i);
        continue;
      }
      inPark[i] = inPark[i] with {
        Wallet = inPark[i].Wallet - park.EntranceFee,
        Spent = inPark[i].Spent + park.EntranceFee
      };
      economy.Collect(park.EntranceFee);
      EntranceIncome += park.EntranceFee;
    }
  }

  /// <summary>
  /// Charges <paramref name="amount"/> to the next guest in turn.
  /// </summary>
  /// <returns>False when the park has no guests.</returns>
  public bool TrySpend(long amount, out ParkGuest guest) {
    // Cycle through the guests until one can afford it.
    for (var i = 0; i < inPark.Count; i++) {
      var index = nextSpender++ % inPark.Count;
      if (inPark[index].Wallet < amount) continue;
      guest = inPark[index] = inPark[index] with {
        Spent = inPark[index].Spent + amount,
        Wallet = inPark[index].Wallet - amount
      };
      GuestSpending += amount;
      return true;
    }
    guest = null!;
    return false;
  }

  public override void Update(TimeSpan delta) {
    // Follow the park clock, so the clock's speed (and pausing) applies to the guests too.
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0) return;
    gameMinutes += minutes;
    var raining = IsRaining?.Invoke() ?? false;
    var hasStall = raining && park.Rides.Any(ride => ride.Kind == "stall");

    // Satisfaction decays with time (faster when hungry); reaching rides replenishes it.
    for (var i = 0; i < inPark.Count; i++) {
      var guest = inPark[i];
      // A guest who is still eating or drinking does not get hungrier.
      var eating = guest.Consuming > 0;
      var hunger = eating ? guest.Hunger : Math.Min(100, guest.Hunger + HungerPerMinute * minutes);
      var thirst = eating ? guest.Thirst : Math.Min(100, guest.Thirst + ThirstPerMinute * minutes);
      var soaking = raining && !guest.Umbrella;
      // Waiting in line is tedious: the mood drains faster the longer the wait.
      var queueMinutes = guest.QueueRide >= 0 ? guest.QueueMinutes + minutes : 0;
      var queueDrain = 1 + queueMinutes / QueuePatienceMinutes;
      // Hunger, thirst and tiredness all make the stay less enjoyable, and rain soaks guests without an umbrella.
      var decay = SatisfactionDecayPerMinute * minutes *
        (1 + (hunger + thirst) / 200 + (100 - guest.Energy) / 200 + guest.Nausea / 100) *
        queueDrain *
        (soaking ? RainDecayMultiplier : 1);
      var consuming = Math.Max(0, guest.Consuming - minutes);
      // A soaked guest with money and a shop in the park buys an umbrella.
      if (soaking && hasStall && guest.Wallet >= UmbrellaPrice &&
          NextRandom() % 1000 < UmbrellaChancePerMille * minutes) {
        guest = guest with {
          Wallet = guest.Wallet - UmbrellaPrice,
          Spent = guest.Spent + UmbrellaPrice,
          Umbrella = true
        };
        economy.Collect(UmbrellaPrice);
        GuestSpending += UmbrellaPrice;
        UmbrellasSold++;
      }
      // Finishing a meal leaves litter behind, and walkers drop some now and then.
      if (guest.TileX >= 0 && ((eating && consuming <= 0) ||
          NextRandom() % 1000 < LitterChancePerMille * minutes))
        Littered?.Invoke((guest.TileX, guest.TileY));
      var mood = Math.Max(0, guest.Satisfaction - decay);
      // The most pressing concern becomes the guest's thought, most urgent first.
      var thought = queueMinutes > QueuePatienceMinutes ? "The line is too long"
        : hunger > ThoughtThreshold ? "I'm hungry"
        : thirst > ThoughtThreshold ? "I'm thirsty"
        : guest.Nausea > ThoughtThreshold ? "I feel sick"
        : guest.Energy < 100 - ThoughtThreshold ? "I'm tired"
        : guest.OnRide > 0 ? "What a ride!"
        : mood < ThoughtThreshold ? "I want to go home"
        : string.Empty;
      // Entertainers nearby lift the mood instead of letting it drain.
      var fun = guest.TileX < 0 ? 0 : Entertainment?.Invoke((guest.TileX, guest.TileY)) ?? 0;
      if (fun > 0) EntertainedMinutes += minutes;
      mood = Math.Min(100, mood + fun * minutes);
      // Unhappy guests damage the park now and then, unless a guard covers them.
      if (guest.TileX >= 0 && mood < VandalSatisfaction &&
          NextRandom() % 1000 < VandalChancePerMille * minutes) {
        VandalAttempts++;
        if (!(IsGuarded?.Invoke((guest.TileX, guest.TileY)) ?? false)) {
          Vandalisms++;
          Vandalized?.Invoke((guest.TileX, guest.TileY));
        }
      }
      inPark[i] = guest with {
        Hunger = hunger,
        Thirst = thirst,
        Consuming = consuming,
        QueueMinutes = queueMinutes,
        Thought = thought,
        Energy = Math.Min(100, guest.Energy + EnergyRecoveryPerMinute * minutes),
        Nausea = Math.Max(0, guest.Nausea - NauseaRecoveryPerMinute * minutes),
        Satisfaction = mood
      };
    }

    if (!seeded) {
      seeded = true;
      // Spread the guests the park file starts with across the stay window,
      // keeping the wallets the archive stored for them.
      for (var i = 0; i < park.Guests; i++) {
        // Guests the file has on their way in or out are not in the park yet,
        // and the player's avatar is not an ordinary guest.
        if (i < park.GuestInPark.Count && !park.GuestInPark[i]) continue;
        if (i < park.GuestIsAvatar.Count && park.GuestIsAvatar[i]) continue;
        var wallet = i < park.GuestWallets.Count ? park.GuestWallets[i] : StartingWallet;
        var energy = i < park.GuestEnergy.Count ? Math.Clamp(park.GuestEnergy[i] * 100.0, 0, 100) : 100;
        var happiness = i < park.GuestHappiness.Count ? Math.Clamp(park.GuestHappiness[i] * 100.0, 0, 100) : 100;
        // An angry guest does not start out happy whatever the stored mood says.
        if (i < park.GuestAngry.Count && park.GuestAngry[i]) happiness = Math.Min(happiness, 40);
        var nausea = i < park.GuestNausea.Count ? Math.Clamp(park.GuestNausea[i] * 100.0, 0, 100) : 0;
        // A guest who recently ate something bad feels sick.
        if (i < park.GuestBadFood.Count && park.GuestBadFood[i] > 0) nausea = Math.Max(nausea, 30);
        // Guests the file has mid-meal keep eating for a while.
        var consuming = i < park.GuestConsuming.Count && park.GuestConsuming[i] > 0 ? ConsumingMinutes : 0;
        var favourite = i < park.GuestFavouriteRides.Count ? park.GuestFavouriteRides[i] : 0;
        var tolerance = i < park.GuestNauseaTolerance.Count ? park.GuestNauseaTolerance[i] : 0;
        var guest = Enter(nextId++, gameMinutes - (StayMinutes * i / Math.Max(park.Guests, 1)), NextStay())
          with {
            Wallet = wallet, Energy = energy, Satisfaction = happiness, Nausea = nausea,
            FavouriteRide = favourite, NauseaTolerance = tolerance, Consuming = consuming,
            SourceIndex = i
          };
        // Keep the stored position when it is a walkable path tile.
        var column = i < park.GuestTileX.Count ? park.GuestTileX[i] : -1;
        var row = i < park.GuestTileY.Count ? park.GuestTileY[i] : -1;
        if (park.Paths.ContainsKey((column, row))) guest = guest with { TileX = column, TileY = row };
        inPark.Add(guest);
      }
      // Arrival groups get ids past the ones the archive already uses.
      if (park.GuestGroups.Count > 0) nextGroupId = Math.Max(nextGroupId, park.GuestGroups.Max() + 1);
    }

    // Outside opening hours nobody enters, and the park empties for the night.
    // The player's own closure stops arrivals the same way.
    var closed = Closed || IsClosed(clock.Now);
    if (!closed) {
      // Arrivals slow down once the park has more guests than it is designed for.
      var intake = (park.IdealGuests > 0 && inPark.Count >= park.IdealGuests ? 0.25 : 1.0) * (ArrivalFactor?.Invoke() ?? 1.0);
      arrivalCredit += minutes * park.Rides.Count / MinutesPerArrivalPerRide * intake;
      while (arrivalCredit >= 1) {
        arrivalCredit -= 1;
        Arrive();
      }
    }

    // Walk: every MinutesPerTile each guest steps to a neighbouring path tile.
    walkCredit += minutes;
    while (walkCredit >= MinutesPerTile) {
      walkCredit -= MinutesPerTile;
      for (var i = 0; i < inPark.Count; i++) {
        var guest = inPark[i];
        if (guest.TileX < 0 || park.Paths.Count == 0) continue;

        // A guest on a ride stays there until it ends, then looks for the next one.
        if (guest.OnRide > 0) {
          var left = guest.OnRide - MinutesPerTile;
          if (left > 0) {
            inPark[i] = guest with { OnRide = left };
          } else {
            // Riders step out at the station exit gate before picking their next ride.
            var exit = guest.LastRide >= 0 && guest.LastRide < park.Rides.Count
              ? park.Rides[guest.LastRide].StationExit : null;
            inPark[i] = guest with {
              OnRide = 0,
              TileX = exit?.Column ?? guest.TileX,
              TileY = exit?.Row ?? guest.TileY,
              TargetRide = PickRide(guest)
            };
          }
          continue;
        }

        // A guest standing in a queue line holds its place instead of walking.
        var queuedLine = guest.QueueRide >= 0 ? QueueLineFor(guest.QueueRide) : -1;
        if (queuedLine >= 0) {
          var line = park.QueueLines[queuedLine];
          var list = QueueLineList(queuedLine);
          var rank = list.IndexOf(guest.Id);
          if (rank < 0) {
            list.Add(guest.Id);
            rank = list.Count - 1;
          }
          // A broken or closed ride serves nobody: leave the line.
          if ((IsRideBroken?.Invoke(guest.QueueRide) ?? false) ||
              (IsRideClosed?.Invoke(guest.QueueRide) ?? false)) {
            list.RemoveAt(rank);
            QueueAbandoned?.Invoke(guest.QueueRide);
            inPark[i] = guest with { QueueRide = -1, TargetRide = PickRide(guest) };
            continue;
          }
          // Only the guest at the head of the line can board.
          if (rank == 0) {
            var access = Access?.Invoke(guest.QueueRide, true) ?? RideAccess.Board;
            if (access != RideAccess.Wait) {
              list.RemoveAt(0);
              if (access == RideAccess.Board)
                guest = Board(guest with { TargetRide = guest.QueueRide });
              inPark[i] = guest with { QueueRide = -1, TargetRide = PickRide(guest) };
              continue;
            }
          }
          // Everyone else stands on the tile their place in line maps to.
          var place = QueueTile(line, rank);
          inPark[i] = guest with { TileX = place.X, TileY = place.Y };
          continue;
        }

        // Head for the target ride (or the entrance when leaving): prefer the
        // neighbour that gets closer to it.
        var target = (X: -1, Y: -1);
        if (guest.Leaving) {
          // Leave by the nearest gate.
          var exits = EntranceTiles();
          if (exits.Count > 0) target = exits.OrderBy(gate =>
            Math.Abs(gate.X - guest.TileX) + Math.Abs(gate.Y - guest.TileY)).First();
        } else if (guest.TargetRide >= 0 && guest.TargetRide < park.Rides.Count) {
          var ride = park.Rides[guest.TargetRide];
          if (ride.Column >= 0 && ride.Row >= 0) target = (ride.Column, ride.Row);
        }
        var field = guest.Leaving
          ? EntranceField()
          : target.X < 0 ? null : DistanceField(guest.TargetRide);
        var start = (int)(NextRandom() % 4);
        (int X, int Y)? best = null;
        var bestDistance = int.MaxValue;
        for (var attempt = 0; attempt < 4; attempt++) {
          var step = steps[(start + attempt) % 4];
          var next = (X: guest.TileX + step.X, Y: guest.TileY + step.Y);
          if (!park.Paths.ContainsKey(next)) continue;
          var distance = target.X < 0
            ? 0
            : field != null && field.TryGetValue(next, out var pathDistance)
              ? pathDistance
              : Math.Abs(next.X - target.X) + Math.Abs(next.Y - target.Y);
          if (distance >= bestDistance) continue;
          bestDistance = distance;
          best = next;
        }
        if (best == null) continue;
        // Guests on their way out just walk; the departure pass removes them at the gate.
        if (guest.Leaving) {
          inPark[i] = guest with {
            TileX = best.Value.X,
            TileY = best.Value.Y,
            Walked = guest.Walked + 1,
            Energy = Math.Max(0, guest.Energy - EnergyPerTile)
          };
          continue;
        }
        // The ride's tile may not be walkable, so standing next to it counts as arriving.
        var reachedTarget = target.X >= 0 && bestDistance <= 1;
        // Reaching a ride with a real queue line joins the line at its tail.
        var joinLine = reachedTarget && guest.QueueRide < 0 &&
          !(IsRideBroken?.Invoke(guest.TargetRide) ?? false) &&
          !(IsRideClosed?.Invoke(guest.TargetRide) ?? false)
          ? QueueLineFor(guest.TargetRide) : -1;
        if (joinLine >= 0) {
          var line = park.QueueLines[joinLine];
          var list = QueueLineList(joinLine);
          if (list.Count < QueueLineCapacity(line)) {
            list.Add(guest.Id);
            var place = QueueTile(line, list.Count - 1);
            inPark[i] = guest with { QueueRide = guest.TargetRide, TileX = place.X, TileY = place.Y };
          } else {
            // The line is full: look for another ride.
            inPark[i] = guest with { TargetRide = PickRide(guest) };
          }
          continue;
        }

        var boarded = false;
        var queued = false;
        var queueRide = guest.QueueRide;
        if (reachedTarget) {
          var wasWaiting = queueRide == guest.TargetRide;
          // A broken or closed ride serves nobody, so a waiting guest leaves its queue.
          if ((IsRideBroken?.Invoke(guest.TargetRide) ?? false) ||
              (IsRideClosed?.Invoke(guest.TargetRide) ?? false)) {
            if (wasWaiting) QueueAbandoned?.Invoke(guest.TargetRide);
            queueRide = -1;
          } else {
            var access = Access?.Invoke(guest.TargetRide, wasWaiting) ?? RideAccess.Board;
            boarded = access == RideAccess.Board;
            queued = access == RideAccess.Wait;
            if (access == RideAccess.GiveUp && wasWaiting) QueueAbandoned?.Invoke(guest.TargetRide);
            queueRide = queued ? guest.TargetRide : -1;
          }
        }
        if (boarded) guest = Board(guest);
        inPark[i] = guest with {
          TileX = best.Value.X,
          TileY = best.Value.Y,
          Walked = guest.Walked + 1,
          Energy = Math.Max(0, guest.Energy - EnergyPerTile),
          // A fed guest leaves the stall; a queued guest stays; otherwise look for a ride.
          TargetRide = queued ? guest.TargetRide
            : reachedTarget || guest.TargetRide < 0 ? PickRide(guest) : guest.TargetRide,
          QueueRide = queueRide
        };
      }
    }

    // Group members stay together: everyone follows the group's lead target.
    foreach (var group in inPark.Where(guest => guest.GroupId != 0).GroupBy(guest => guest.GroupId)) {
      var lead = group.First();
      foreach (var member in group.Where(member => member.TargetRide != lead.TargetRide).ToList()) {
        var index = inPark.IndexOf(member);
        if (index < 0) continue;
        // A member who was queuing elsewhere leaves that queue.
        if (member.QueueRide >= 0 && member.QueueRide != lead.TargetRide) {
          LeaveQueueLine(member);
          QueueAbandoned?.Invoke(member.QueueRide);
        }
        inPark[index] = member with { TargetRide = lead.TargetRide, QueueRide = -1 };
      }
    }

    // Queue time only counts while queuing: a guest who just left the line starts over.
    for (var i = 0; i < inPark.Count; i++)
      if (inPark[i].QueueRide < 0 && inPark[i].QueueMinutes != 0)
        inPark[i] = inPark[i] with { QueueMinutes = 0 };

    // Guests leave when the stay ends, or early when unhappy or broke, and a
    // group leaves as a whole. They walk to the entrance before they are gone.
    var leavingGroups = inPark
      .Where(guest => guest.GroupId != 0 &&
        (guest.LeavesAt <= gameMinutes || guest.Satisfaction <= 0 || guest.Wallet <= 0))
      .Select(guest => guest.GroupId).ToHashSet();
    var gates = EntranceTiles();
    for (var i = inPark.Count - 1; i >= 0; i--) {
      var guest = inPark[i];
      var wantsOut = guest.LeavesAt <= gameMinutes || guest.Satisfaction <= 0 ||
        guest.Wallet <= 0 || (guest.GroupId != 0 && leavingGroups.Contains(guest.GroupId));
      if (!guest.Leaving) {
        if (!wantsOut) continue;
        // Count the reason once, when the guest turns to leave.
        var early = guest.LeavesAt > gameMinutes;
        if (early && guest.Satisfaction <= 0) UnhappyDepartures++;
        if (early && guest.Wallet <= 0) BrokeDepartures++;
        // A guest who leaves the park also leaves its queue.
        if (guest.QueueRide >= 0) {
          LeaveQueueLine(guest);
          QueueAbandoned?.Invoke(guest.QueueRide);
        }
        guest = guest with { Leaving = true, QueueRide = -1, TargetRide = -1 };
        inPark[i] = guest;
      }
      // The guest is gone once it reaches a gate (or at once when there is none).
      if (gates.Count > 0 && gates.All(gate =>
          Math.Abs(guest.TileX - gate.X) + Math.Abs(guest.TileY - gate.Y) > 1)) continue;
      inPark.RemoveAt(i);
      Departures++;
      // Its archive entry is marked out of the park on the next save.
      if (guest.SourceIndex >= 0) departedSources.Add(guest.SourceIndex);
    }

    // Closing time sends everyone home.
    if (closed) {
      foreach (var guest in inPark) {
        if (guest.QueueRide >= 0) {
          LeaveQueueLine(guest);
          QueueAbandoned?.Invoke(guest.QueueRide);
        }
        if (guest.SourceIndex >= 0) departedSources.Add(guest.SourceIndex);
      }
      Departures += inPark.Count;
      inPark.Clear();
    }

    // A copy, so hosts can read it from another thread.
    snapshot = inPark.ToArray();
    Updated?.Invoke(snapshot);
  }
}
