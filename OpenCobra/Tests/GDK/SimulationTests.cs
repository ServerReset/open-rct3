// SimulationTests
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class SimulationTests {
  private static Park NewPark(int rides = 0) {
    var park = new Park();
    for (var i = 0; i < rides; i++)
      park.Rides.Add(new ParkRide("ride", $"Ride {i}", "test:anr", RunningCost: 80,
        Column: 6, Row: 0, TicketPrice: 100));
    return park;
  }

  [Test]
  public void Clock_AdvancesByRealTimeAtNormalSpeed() {
    var clock = new OpenRCT3.Simulation.ParkClock();
    clock.Update(TimeSpan.FromSeconds(60));

    Assert.That(clock.GameTime, Is.EqualTo(TimeSpan.FromMinutes(60)).Within(TimeSpan.FromSeconds(1)));
    Assert.That(clock.Now, Is.EqualTo(OpenRCT3.Simulation.ParkClock.Epoch + TimeSpan.FromMinutes(60)));
  }

  [Test]
  public void Clock_SpeedMultipliesTime() {
    var clock = new OpenRCT3.Simulation.ParkClock { Speed = 10 };
    clock.Update(TimeSpan.FromSeconds(60));

    Assert.That(clock.GameTime, Is.EqualTo(TimeSpan.FromMinutes(600)).Within(TimeSpan.FromMinutes(1)));
  }

  [Test]
  public void Guests_ArriveWithRides() {
    var park = NewPark(rides: 4);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    // 600 game minutes = 600 real seconds at normal speed, with 4 rides and one arrival per 30 minutes.
    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Arrivals, Is.EqualTo(80));
    // Guests arrive in groups, so the population is at least the arrival count.
    Assert.That(guests.Count, Is.GreaterThanOrEqualTo(80));
  }

  [Test]
  public void Guests_WalkAlongPaths() {
    var park = NewPark(rides: 4);
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(1200));   // 1200 game minutes
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Guests.Any(guest => guest.TileX >= 0), Is.True, "Guests should stand on path tiles");
    Assert.That(guests.Guests.Sum(guest => guest.Walked), Is.GreaterThan(0), "Guests should have walked");
    Assert.That(guests.Guests.All(guest => park.Paths.ContainsKey((guest.TileX, guest.TileY))), Is.True);
  }

  [Test]
  public void Rides_OnlyEarnWhenGuestsCanPay() {
    var park = NewPark(rides: 2);
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);

    clock.Update(TimeSpan.FromSeconds(60));
    rides.Update(TimeSpan.Zero);
    Assert.That(rides.Income, Is.Zero, "No guests, no ticket income");

    // Guests walk to the placed rides and board them, paying the ticket price.
    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);
    rides.Update(TimeSpan.Zero);
    Assert.That(rides.Riders, Is.GreaterThan(0));
    Assert.That(rides.Income, Is.GreaterThan(0));
  }

  [Test]
  public void Economy_ChargesAtMonthBoundaries() {
    var park = NewPark(rides: 2);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var before = economy.Cash;

    // The first observation only records the month; the next crossing charges.
    clock.Update(TimeSpan.FromDays(40));
    economy.Update(TimeSpan.Zero);
    clock.Update(TimeSpan.FromDays(40));
    economy.Update(TimeSpan.Zero);

    Assert.That(economy.MonthsProcessed, Is.GreaterThan(0));
    Assert.That(economy.Cash, Is.LessThan(before));
  }

  [Test]
  public void Guests_BoardRidesWhoseTileIsNotAPath() {
    // The ride sits one row off the path: a guest can never stand on its tile,
    // only next to it.
    var park = new Park();
    park.Rides.Add(new ParkRide("ride", "Ride", "test:anr", TicketPrice: 100, Column: 6, Row: 1));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);

    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);

    Assert.That(rides.Riders, Is.GreaterThan(0));
    Assert.That(rides.Income, Is.GreaterThan(0));
  }

  [Test]
  public void Guests_StayOnRidesForTheRideTime() {
    var park = NewPark(rides: 2);
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var queue = new RideQueue(park, clock);
    guests.Access = (rideIndex, waiting) => queue.Access(rideIndex, waiting);
    guests.RideBoarded += rideIndex => queue.OnBoarded(rideIndex);
    guests.QueueAbandoned += rideIndex => queue.OnAbandoned(rideIndex);

    var lastSeen = new Dictionary<long, double>();
    var counted = 0;
    for (var step = 0; step < 600; step++) {
      clock.Update(TimeSpan.FromSeconds(2));
      guests.Update(TimeSpan.Zero);
      rides.Update(TimeSpan.Zero);
      queue.Update(TimeSpan.Zero);
      foreach (var guest in guests.Guests) {
        // Mid-ride, the time left drops by exactly one walk step per update.
        if (lastSeen.TryGetValue(guest.Id, out var before) && before > 0 && guest.OnRide > 0) {
          Assert.That(before - guest.OnRide, Is.EqualTo(OpenRCT3.Simulation.ParkGuests.MinutesPerTile)
            .Within(0.001), $"guest {guest.Id} ride time");
          counted++;
        }
        lastSeen[guest.Id] = guest.OnRide;
      }
    }

    Assert.That(counted, Is.GreaterThan(0), "some guest was observed on a ride");
    Assert.That(rides.Riders, Is.GreaterThan(0));
  }

  [Test]
  public void Guests_DoNotJoinAClosedRidesQueue() {
    var park = NewPark(rides: 2);
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    park.QueueLines.Add(new ParkQueueLine(0, (0, 0), 20, [(0, 0), (0, 1)]));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    // Would queue forever if the ride were open.
    var guests = new ParkGuests(park, clock, economy) { Access = (_, _) => RideAccess.Wait };
    guests.IsRideClosed = _ => true;

    for (var step = 0; step < 300; step++) {
      clock.Update(TimeSpan.FromSeconds(2));
      guests.Update(TimeSpan.Zero);
    }
    Assert.That(guests.InQueueLines, Is.Zero, "a closed ride takes no one");
  }

  [Test]
  public void Guests_LeaveRidesAtTheStationExit() {
    // The exit gate sits off the path row, so only a guest stepping off the ride
    // ever stands on it.
    var park = new Park();
    park.Rides.Add(new ParkRide("ride", "Ride", "test:anr", TicketPrice: 100,
      Column: 6, Row: 1, StationExit: (7, 3)));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);

    var stoodAtExit = false;
    // Two real seconds are two in-game minutes, one walk step, so no rider
    // leaves the exit tile between checks.
    for (var i = 0; i < 2000 && !stoodAtExit; i++) {
      clock.Update(TimeSpan.FromSeconds(2));
      guests.Update(TimeSpan.Zero);
      stoodAtExit = guests.Guests.Any(g => g.LastRide >= 0 && g.TileX == 7 && g.TileY == 3);
    }

    Assert.That(rides.Riders, Is.GreaterThan(0), "a guest rode the ride");
    Assert.That(stoodAtExit, Is.True, "a rider stepped out at the station exit");
  }

  [Test]
  public void Guests_GetHungrierOverTime() {
    var park = NewPark(rides: 4);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(100));
    guests.Update(TimeSpan.Zero);
    var before = guests.Guests.Max(g => g.Hunger);

    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Guests.Max(g => g.Hunger), Is.GreaterThan(before));
    Assert.That(guests.Guests.Max(g => g.Thirst), Is.GreaterThan(0));
  }

  [Test]
  public void Guests_EatAtStalls() {
    var park = new Park();
    park.Rides.Add(new ParkRide("stall", "Fries", "test:anr", TicketPrice: 50, Column: 6, Row: 0));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);

    // One-minute steps like real frames: guests get hungry, then buy at the stall.
    for (var i = 0; i < 720; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
    }

    Assert.That(rides.StatsFor(0).Riders, Is.GreaterThan(0), "guests should buy at the stall");
    Assert.That(rides.Income, Is.GreaterThan(0));
  }

  [Test]
  public void Guests_CanBeReadWhileTheParkRuns() {
    var park = NewPark(rides: 1);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var guests = new ParkGuests(park, clock, new ParkEconomy(park, clock));
    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);

    // The UI thread reads the guest list while the game loop advances the park,
    // as happens when a guest is tapped mid-frame; the list must not change under it.
    System.Action read = () => guests.Guests.Where(guest => {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
      return guest.TileX >= 0;
    }).ToList();
    Assert.DoesNotThrow(read);
  }

  [Test]
  public void Guests_UseEveryParkEntrance() {
    var park = NewPark();
    for (var x = 0; x < 21; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    park.Entrances.Add((0, 0));
    park.Entrances.Add((20, 0));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var guests = new ParkGuests(park, clock, new ParkEconomy(park, clock));

    Assert.That(guests.EntranceTiles(), Is.EquivalentTo(new[] { (0, 0), (20, 0) }),
      "each entrance gets the path beside it");
  }

  [Test]
  public void Guests_ThinkAboutWhatBothersThem() {
    // A long wait becomes the guest's thought.
    var park = NewPark(rides: 1);
    park.QueueLines.Add(new ParkQueueLine(0, (0, 0), 100, [(0, 0)]));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    guests.Access = (_, _) => RideAccess.Wait;
    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);
    clock.Update(TimeSpan.FromSeconds(40));
    guests.Update(TimeSpan.Zero);
    Assert.That(guests.Guests.Any(g => g.Thought == "The line is too long"), Is.True);

    // A plain park run: the first complaint is the fading mood.
    var park2 = NewPark(rides: 4);
    var clock2 = new OpenRCT3.Simulation.ParkClock();
    var guests2 = new ParkGuests(park2, clock2, new ParkEconomy(park2, clock2));
    clock2.Update(TimeSpan.FromSeconds(60));
    guests2.Update(TimeSpan.Zero);
    // Guests arrive during the first update; the next one ages them.
    clock2.Update(TimeSpan.FromSeconds(50));
    guests2.Update(TimeSpan.Zero);
    Assert.That(guests2.Guests.Any(g => g.Satisfaction < ParkGuests.ThoughtThreshold), Is.True);
    Assert.That(guests2.Guests.Any(g => g.Thought == "I want to go home"), Is.True);

    // A fresh guest has no complaint yet.
    var park3 = NewPark(rides: 1);
    var clock3 = new OpenRCT3.Simulation.ParkClock();
    var guests3 = new ParkGuests(park3, clock3, new ParkEconomy(park3, clock3));
    clock3.Update(TimeSpan.FromSeconds(1));
    guests3.Update(TimeSpan.Zero);
    Assert.That(guests3.Guests.All(g => g.Thought.Length == 0), Is.True);
  }

  [Test]
  public void Stalls_ChargeTheirItemPrices() {
    var park = NewPark();
    park.Rides.Add(new ParkRide("stall", "Fries", "test:anr", Column: 6, Row: 0));
    // The stall's real price lives in its shop items, not its ticket price.
    park.ShopItems.Add(new ParkShopItem(RideIndex: 0, Price: 60));
    park.ShopItems.Add(new ParkShopItem(RideIndex: 0, Price: 240));
    Assert.That(park.PriceFor(0), Is.EqualTo(150), "the average item price");

    park.AdjustPrice(0, 30);
    Assert.That(park.ShopItems.Select(item => item.Price), Is.EqualTo(new[] { 90, 270 }));
    Assert.That(park.Rides[0].TicketPrice, Is.Zero, "the ticket price is untouched");

    park.AdjustPrice(0, -1000);
    Assert.That(park.ShopItems.All(item => item.Price == 0), Is.True, "prices clamp at zero");

    // A ride without items keeps using its ticket price.
    park.Rides[0] = park.Rides[0] with { Kind = "ride", TicketPrice = 100 };
    Assert.That(park.PriceFor(0), Is.EqualTo(100));
    park.AdjustPrice(0, 50);
    Assert.That(park.Rides[0].TicketPrice, Is.EqualTo(150));
  }

  [Test]
  public void Rides_RaiseTheirBreakdownAndRepairEvents() {
    var park = NewPark(rides: 1);
    // A saved ride state of down marks the ride broken on load.
    park.Rides[0] = park.Rides[0] with { ArchiveState = 2 };
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var repaired = new List<int>();
    rides.RideRepaired += rideIndex => repaired.Add(rideIndex);

    Assert.That(rides.IsBroken(0), Is.True);
    Assert.That(rides.Repair(0), Is.True);
    Assert.That(repaired, Is.EqualTo(new[] { 0 }), "repairing a ride reports it");
    Assert.That(rides.Repair(0), Is.False, "an operating ride needs no repair");
    Assert.That(repaired, Has.Count.EqualTo(1));
  }

  [Test]
  public void Guests_SpendFromTheirWallet() {
    var park = new Park();
    // Cheap enough that no guest empties their wallet and leaves.
    park.Rides.Add(new ParkRide("ride", "Ride", "test:anr", TicketPrice: 10, Column: 6, Row: 0));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);

    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);

    Assert.That(rides.Riders, Is.GreaterThan(0));
    var spender = guests.Guests.First(g => g.Spent > 0);
    Assert.That(spender.Wallet, Is.EqualTo(OpenRCT3.Simulation.ParkGuests.StartingWallet - spender.Spent));
  }

  [Test]
  public void Guests_CannotSpendMoreThanTheirWallet() {
    // A ticket above every guest's wallet earns nothing.
    var park = new Park();
    park.Rides.Add(new ParkRide("ride", "Gold", "test:anr",
      TicketPrice: (int)OpenRCT3.Simulation.ParkGuests.StartingWallet + 1, Column: 6, Row: 0));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);

    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);

    Assert.That(rides.Income, Is.Zero);
  }

  [Test]
  public void BrokeGuestsLeaveThePark() {
    var park = NewPark(rides: 4);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    clock.Update(TimeSpan.FromSeconds(100));
    guests.Update(TimeSpan.Zero);
    Assert.That(guests.Count, Is.GreaterThan(0));

    // Empty every wallet.
    for (var i = 0; i < guests.Count; i++)
      guests.TrySpend(OpenRCT3.Simulation.ParkGuests.StartingWallet, out _);
    Assert.That(guests.TrySpend(1, out _), Is.False);

    clock.Update(TimeSpan.FromSeconds(1));
    guests.Update(TimeSpan.Zero);
    Assert.That(guests.Count, Is.Zero);
    Assert.That(guests.BrokeDepartures, Is.GreaterThan(0));
  }

  [Test]
  public void GuestsAvoidBrokenRides() {
    var park = NewPark(rides: 2);
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    guests.IsRideBroken = rideIndex => rideIndex == 0;

    clock.Update(TimeSpan.FromSeconds(120));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Guests, Is.Not.Empty);
    Assert.That(guests.Guests.All(g => g.TargetRide == 1), Is.True);
  }

  [Test]
  public void Guests_AvoidRidesWithLongQueues() {
    var park = NewPark(rides: 2);
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    // A big queue line, so ride 0 can build up a long wait.
    park.QueueLines.Add(new ParkQueueLine(0, (0, 0), 100, [(0, 0)]));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var queue = new RideQueue(park, clock);
    guests.QueueMinutes = rideIndex => queue.WaitMinutes(rideIndex);

    // Fill ride 0's dispatch, then pile guests into its queue past the wait limit.
    for (var i = 0; i < queue.SeatsFor(0); i++) {
      queue.Access(0, waiting: false);
      queue.OnBoarded(0);
    }
    while (queue.WaitMinutes(0) <= ParkGuests.MaxWaitMinutes)
      queue.Access(0, waiting: false);

    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);

    var picked = guests.Guests.Where(g => g.TargetRide >= 0).ToList();
    Assert.That(picked, Is.Not.Empty, "guests arrived and picked a ride");
    Assert.That(picked.Any(g => g.TargetRide == 0), Is.False,
      "nobody heads for the long line while ride 1 is free");
    Assert.That(picked.Any(g => g.TargetRide == 1), Is.True);

    // When every line is long, guests still pick one instead of giving up.
    guests.QueueMinutes = _ => 999;
    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);
    Assert.That(guests.Guests.Any(g => g.TargetRide >= 0), Is.True);
  }

  [Test]
  public void Guests_DoNotBoardBrokenRides() {
    var park = new Park();
    park.Rides.Add(new ParkRide("ride", "Ride", "test:anr", TicketPrice: 100, Column: 6, Row: 0));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    guests.IsRideBroken = _ => true;

    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);

    Assert.That(rides.Riders, Is.Zero);
    Assert.That(rides.Income, Is.Zero);
    Assert.That(guests.Guests.All(g => g.RidesTaken == 0), Is.True);
  }

  [Test]
  public void Guests_PayTheEntranceFeeFromTheirWallet() {
    var park = NewPark(rides: 4);
    park.SetEntranceFee(150);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Count, Is.GreaterThan(0));
    Assert.That(guests.EntranceIncome, Is.EqualTo(150 * guests.Count));
    Assert.That(guests.Guests.All(g => g.Wallet == OpenRCT3.Simulation.ParkGuests.StartingWallet - 150), Is.True);
  }

  [Test]
  public void GuestsWhoCannotAffordTheFeeStayOutside() {
    var park = NewPark(rides: 4);
    park.SetEntranceFee(OpenRCT3.Simulation.ParkGuests.StartingWallet + 500);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Count, Is.Zero);
    Assert.That(guests.EntranceIncome, Is.Zero);
  }

  [Test]
  public void Guests_ArriveInGroups() {
    var park = NewPark(rides: 4);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Count, Is.GreaterThan(guests.Arrivals));
  }

  [Test]
  public void Guests_TireAsTheyWalk() {
    var park = NewPark(rides: 4);
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Guests.Where(g => g.Walked > 0).All(g => g.Energy < 100), Is.True);
  }

  [Test]
  public void Guests_RecoverEnergyWhenTheyStopWalking() {
    var park = NewPark(rides: 4);
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(120));
    guests.Update(TimeSpan.Zero);
    var tired = guests.Guests.Where(g => g.Walked > 0).ToDictionary(g => g.Id, g => g.Energy);
    Assert.That(tired, Is.Not.Empty);

    // Without paths nobody walks, so energy only recovers.
    park.Paths.Clear();
    clock.Update(TimeSpan.FromSeconds(10));
    guests.Update(TimeSpan.Zero);

    var compared = 0;
    foreach (var guest in guests.Guests)
      if (tired.TryGetValue(guest.Id, out var before)) {
        Assert.That(guest.Energy, Is.GreaterThan(before));
        compared++;
      }
    Assert.That(compared, Is.GreaterThan(0));
  }

  [Test]
  public void Guests_EatingAtAStallResetsTheirNeeds() {
    var park = new Park();
    park.Rides.Add(new ParkRide("stall", "Fries", "test:anr", TicketPrice: 50, Column: 6, Row: 0));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    new ParkRides(park, clock, guests, economy);

    // Step a full park day and watch the guests who are mid-meal.
    var sawEater = false;
    var eatersWereFed = true;
    for (var i = 0; i < 720; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
      foreach (var eater in guests.Guests.Where(g => g.Consuming > 0)) {
        sawEater = true;
        if (eater.Hunger > 0 || eater.Thirst > 0) eatersWereFed = false;
      }
    }

    Assert.That(sawEater, Is.True, "guests should eat at the stall");
    Assert.That(eatersWereFed, Is.True, "eaters are not hungry while consuming");
  }

  [Test]
  public void GroupMembersShareTheirTarget() {
    var park = NewPark(rides: 4);
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(120));
    guests.Update(TimeSpan.Zero);

    var groups = guests.Guests.Where(g => g.GroupId != 0).GroupBy(g => g.GroupId).ToList();
    Assert.That(groups, Is.Not.Empty);
    foreach (var group in groups)
      Assert.That(group.Select(g => g.TargetRide).Distinct().Count(), Is.EqualTo(1),
        $"group {group.Key} should share one target");
  }

  [Test]
  public void GroupsLeaveTogether() {
    var park = NewPark(rides: 4);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);
    var sizes = guests.Guests.Where(g => g.GroupId != 0)
      .GroupBy(g => g.GroupId).ToDictionary(g => g.Key, g => g.Count());
    Assert.That(sizes, Is.Not.Empty);

    // A long jump ends every scheduled stay.
    clock.Update(TimeSpan.FromSeconds(1000));
    guests.Update(TimeSpan.Zero);

    foreach (var (id, size) in sizes) {
      var now = guests.Guests.Count(g => g.GroupId == id);
      Assert.That(now, Is.Zero.Or.EqualTo(size), $"group {id} should leave whole");
    }
  }

  [Test]
  public void GuestsWalkAroundCornersToTheirRide() {
    // A U-shaped path: greedy walking toward the ride would oscillate on the near arm.
    var park = new Park();
    park.Rides.Add(new ParkRide("ride", "Ride", "test:anr", TicketPrice: 100, Column: 0, Row: 0));
    for (var y = 0; y <= 4; y++) {
      park.Paths[(0, y)] = new OpenRCT3.Simulation.PathTile();
      park.Paths[(4, y)] = new OpenRCT3.Simulation.PathTile();
    }
    for (var x = 1; x < 4; x++) park.Paths[(x, 4)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    new ParkRides(park, clock, guests, economy);

    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Guests.Sum(g => g.RidesTaken), Is.GreaterThan(0),
      "guests should reach the ride around the U");
  }

  [Test]
  public void ArrivalsSlowDownAboveTheIdealGuestCount() {
    // Both runs are deterministic (fixed seed), so only the ideal count differs.
    static long ArrivalsAfter(int idealGuests) {
      var park = NewPark(rides: 4);
      if (idealGuests > 0) park.SetIdealGuests(idealGuests);
      var clock = new OpenRCT3.Simulation.ParkClock();
      var economy = new ParkEconomy(park, clock);
      var guests = new ParkGuests(park, clock, economy);
      // 600 game minutes in small steps so the intake reacts to the population.
      for (var i = 0; i < 30; i++) {
        clock.Update(TimeSpan.FromSeconds(20));
        guests.Update(TimeSpan.Zero);
      }
      return guests.Arrivals;
    }

    Assert.That(ArrivalsAfter(40), Is.LessThan(ArrivalsAfter(0)));
  }

  [Test]
  public void RidesCanBePlacedOnFreeTiles() {
    var park = NewPark(rides: 0);

    Assert.That(park.TryPlaceRide(3, 6), Is.True);
    Assert.That(park.Rides, Has.Count.EqualTo(1));
    Assert.That(park.Rides[0].Column, Is.EqualTo(3));
    Assert.That(park.Rides[0].Row, Is.EqualTo(6));

    Assert.That(park.TryPlaceRide(3, 6), Is.False, "a tile holds one ride");
    Assert.That(park.TryPlaceRide(1000, 1000), Is.False, "outside the buildable area");
    park.Paths[(8, 8)] = new OpenRCT3.Simulation.PathTile();
    Assert.That(park.TryPlaceRide(8, 8), Is.False, "a path is in the way");
    Assert.That(park.Rides, Has.Count.EqualTo(1));
  }

  [Test]
  public void GuestsLeaveWhenTheParkCloses() {
    var park = NewPark(rides: 4);
    park.SetOpeningHours(0, 545);             // closes at 09:05 (minutes since midnight)
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(60));  // 09:00, before closing
    guests.Update(TimeSpan.Zero);
    var present = guests.Count;
    Assert.That(present, Is.GreaterThan(0));

    // Ten minutes later the park is closed; no stay is that short, so every
    // departure must come from closing.
    clock.Update(TimeSpan.FromSeconds(10));
    guests.Update(TimeSpan.Zero);
    Assert.That(guests.Count, Is.Zero);
    Assert.That(guests.Departures, Is.EqualTo(present));
  }

  [Test]
  public void RidesTrackTheirDownTime() {
    var park = new Park();
    park.Rides.Add(new ParkRide("ride", "Ride", "test:anr", Column: 6, Row: 0, ArchiveState: 2));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);

    // The ride starts broken for the repair period, so all elapsed time is downtime.
    clock.Update(TimeSpan.FromSeconds(30));
    rides.Update(TimeSpan.Zero);
    Assert.That(rides.DownTimePercent(0), Is.EqualTo(100f).Within(0.5f));

    // After it is repaired the share falls.
    clock.Update(TimeSpan.FromSeconds(60));
    rides.Update(TimeSpan.Zero);
    Assert.That(rides.DownTimePercent(0), Is.LessThan(100f));
    Assert.That(rides.DownTimePercent(0), Is.GreaterThan(0f));
  }

  [Test]
  public void GuestsWaitOutsideBeforeOpening() {
    var park = NewPark(rides: 4);
    park.SetOpeningHours(600, 1200);          // opens at 10:00
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(60));  // 09:00, before opening
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Arrivals, Is.Zero);
    Assert.That(guests.Count, Is.Zero);
  }

  [Test]
  public void ClosingTheParkStopsArrivals() {
    var park = NewPark(rides: 4);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);
    Assert.That(guests.Arrivals, Is.GreaterThan(0), "the park is open");

    guests.Closed = true;
    var arrived = guests.Arrivals;
    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);
    Assert.That(guests.Arrivals, Is.EqualTo(arrived), "a closed park takes no arrivals");

    guests.Closed = false;
    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);
    Assert.That(guests.Arrivals, Is.GreaterThan(arrived), "reopening lets them in again");
  }

  [Test]
  public void PlacedPathsAndRidesCanBeRemoved() {
    var park = NewPark(rides: 0);
    park.Paths[(2, 3)] = new OpenRCT3.Simulation.PathTile();
    Assert.That(park.TryRemovePath(2, 3), Is.True);
    Assert.That(park.TryRemovePath(2, 3), Is.False);
    Assert.That(park.Paths, Is.Empty);

    Assert.That(park.TryPlaceRide(4, 6), Is.True);
    Assert.That(park.TryRemoveRide(4, 6), Is.True);
    Assert.That(park.TryRemoveRide(4, 6), Is.False);
    Assert.That(park.Rides, Is.Empty);
  }

  [Test]
  public void Guests_LeaveUnhappyWhenSatisfactionRunsOut() {
    // Rides exist so guests arrive, but there are no paths, so they never ride
    // and their satisfaction can only decay.
    var park = NewPark(rides: 4);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    // One real second is one game minute: 100 s = 100 game minutes.
    clock.Update(TimeSpan.FromSeconds(100));
    guests.Update(TimeSpan.Zero);
    Assert.That(guests.Count, Is.GreaterThan(0));

    // After 160 minutes in the park the satisfaction budget (150) is exhausted
    // while guests with the longest stays are still present.
    clock.Update(TimeSpan.FromSeconds(100));
    guests.Update(TimeSpan.Zero);
    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.UnhappyDepartures, Is.GreaterThan(0));
  }

  [Test]
  public void RidesStoredDownStartBroken() {
    var park = new Park();
    park.Rides.Add(new ParkRide("ride", "Ride", "test:anr", TicketPrice: 100,
      Column: 6, Row: 0, ArchiveState: 2));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    guests.IsRideBroken = rideIndex => rides.IsBroken(rideIndex);

    // Within the repair period nobody can board.
    clock.Update(TimeSpan.FromSeconds(30));
    guests.Update(TimeSpan.Zero);
    Assert.That(rides.IsBroken(0), Is.True);
    Assert.That(rides.Riders, Is.Zero);

    // After the repair period the ride works again.
    clock.Update(TimeSpan.FromSeconds(600));
    rides.Update(TimeSpan.Zero);
    Assert.That(rides.IsBroken(0), Is.False);
    clock.Update(TimeSpan.FromSeconds(120));
    guests.Update(TimeSpan.Zero);
    Assert.That(rides.Riders, Is.GreaterThan(0));
  }

  [Test]
  public void Rating_DropsWhenGuestsLeaveUnhappy() {
    // No paths: guests cannot ride, so their satisfaction drains out.
    var park = NewPark(rides: 4);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rating = new ParkRating(park, guests, clock);

    clock.Update(TimeSpan.FromSeconds(60));
    rating.Update(TimeSpan.Zero);
    var baseline = rating.Target;

    clock.Update(TimeSpan.FromSeconds(100));
    guests.Update(TimeSpan.Zero);
    // 160 more minutes: satisfaction hits zero while the longest stays are active.
    clock.Update(TimeSpan.FromSeconds(160));
    guests.Update(TimeSpan.Zero);
    rating.Update(TimeSpan.Zero);

    Assert.That(guests.UnhappyDepartures, Is.GreaterThan(0));
    Assert.That(rating.Target, Is.LessThan(baseline));
  }

  [Test]
  public void Rating_DriftsTowardItsTarget() {
    var park = NewPark(rides: 6);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rating = new ParkRating(park, guests, clock);

    clock.Update(TimeSpan.FromHours(2));
    rating.Update(TimeSpan.Zero);

    Assert.That(rating.Rating, Is.GreaterThan(500));
    Assert.That(rating.Rating, Is.LessThanOrEqualTo(1000));
  }

  [Test]
  public void Rating_FallsWhenRidesBreakDown() {
    var park = NewPark(rides: 4);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var healthy = new ParkRating(park, guests, clock, rides);

    clock.Update(TimeSpan.FromSeconds(60));
    healthy.Update(TimeSpan.Zero);
    var healthyTarget = healthy.Target;

    // A ride stored as down starts out broken, which costs the park rating.
    park.Rides[0] = park.Rides[0] with { ArchiveState = 2 };
    var brokenRides = new ParkRides(park, clock, guests, economy);
    var broken = new ParkRating(park, guests, clock, brokenRides);
    broken.Update(TimeSpan.Zero);

    Assert.That(brokenRides.IsBroken(0), Is.True);
    Assert.That(broken.Target, Is.LessThan(healthyTarget));
  }

  [Test]
  public void Rating_RewardsSatisfiedGuests() {
    var park = NewPark(rides: 4);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var empty = new ParkRating(park, guests, clock);

    clock.Update(TimeSpan.FromSeconds(60));
    empty.Update(TimeSpan.Zero);
    var emptyTarget = empty.Target;

    // Freshly arrived guests are fully satisfied, so they lift the target.
    guests.Update(TimeSpan.Zero);
    var happy = new ParkRating(park, guests, clock);
    happy.Update(TimeSpan.Zero);

    Assert.That(guests.Count, Is.GreaterThan(0));
    Assert.That(happy.Target, Is.GreaterThan(emptyTarget));
  }

  [Test]
  public void Goals_CompleteWhenConditionsAreMet() {
    var park = NewPark(rides: 2);
    park.Objectives.Add(new ParkObjective(0, 7, [new ParkGoalCondition("ParkGuestsCondition", 1, 0)]));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var rating = new ParkRating(park, guests, clock, rides);
    var goals = new ParkGoals(park, clock, guests, rides, rating, economy);

    goals.Update(TimeSpan.Zero);
    Assert.That(goals.Completed, Is.Empty, "no guests yet");

    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);
    goals.Update(TimeSpan.Zero);

    Assert.That(goals.Completed, Has.Count.EqualTo(1));
    Assert.That(goals.Completed[0].Prize, Is.EqualTo(7));
  }

  [Test]
  public void Goals_HoldTimeNeedsSustainedMonths() {
    var park = NewPark(rides: 1);
    // The rating is always at least 0, so only the hold time delays completion.
    park.Objectives.Add(new ParkObjective(0, 0, [new ParkGoalCondition("ParkRatingCondition", 0, 1)]));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var rating = new ParkRating(park, guests, clock, rides);
    var goals = new ParkGoals(park, clock, guests, rides, rating, economy);

    goals.Update(TimeSpan.Zero);
    // One real second is one in-game minute, so a game day is 1440 real seconds.
    clock.Update(TimeSpan.FromSeconds(1440));
    goals.Update(TimeSpan.Zero);
    Assert.That(goals.Completed, Is.Empty, "the month has not passed yet");

    clock.Update(TimeSpan.FromSeconds(44160));   // the rest of March, into April
    goals.Update(TimeSpan.Zero);
    Assert.That(goals.Completed, Has.Count.EqualTo(1));
  }

  [Test]
  public void Litter_AccumulatesAndCleans() {
    var litter = new ParkLitter();
    litter.Drop(3, 4);
    litter.Drop(3, 4);
    litter.Drop(5, 6);

    Assert.That(litter.Total, Is.EqualTo(3));
    Assert.That(litter.CountAt(3, 4), Is.EqualTo(2));
    Assert.That(litter.Clean(3, 4), Is.EqualTo(2));
    Assert.That(litter.Total, Is.EqualTo(1));
    Assert.That(litter.Clean(3, 4), Is.Zero, "a cleaned tile has nothing left");
  }

  [Test]
  public void Staff_HandymanCleansLitter() {
    var park = NewPark(rides: 1);
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var litter = new ParkLitter();
    litter.Drop(9, 0);
    litter.Drop(9, 0);
    var staff = new ParkStaff(park, clock, economy, litter);

    economy.Collect(ParkStaff.HireCost);
    Assert.That(staff.Hire(), Is.True);
    Assert.That(staff.Handymen, Is.EqualTo(1));
    Assert.That(economy.Cash, Is.Zero, "hiring costs one month's wage");

    // 30 in-game minutes: nine tiles to walk plus the cleaning step.
    clock.Update(TimeSpan.FromSeconds(30));
    staff.Update(TimeSpan.Zero);

    Assert.That(litter.Total, Is.Zero);
    Assert.That(staff.Cleaned, Is.EqualTo(2));
  }

  [Test]
  public void Staff_HiresAndFiresVendors() {
    var park = NewPark(rides: 1);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var staff = new ParkStaff(park, clock, economy, new ParkLitter());
    Assert.That(staff.Vendors, Is.Zero);
    Assert.That(staff.HasVendor(0), Is.False);

    economy.Collect(ParkStaff.HireCost * 2);
    Assert.That(staff.HireVendor(0), Is.True);
    Assert.That(staff.Vendors, Is.EqualTo(1));
    Assert.That(staff.HasVendor(0), Is.True);
    Assert.That(economy.Cash, Is.EqualTo(ParkStaff.HireCost), "hiring charges the hire cost");
    Assert.That(staff.HireVendor(0), Is.False, "a staffed ride needs no second vendor");
    Assert.That(staff.HireVendor(9), Is.False, "there is no such ride");

    // Vendors are paid with the other staff each month.
    var before = economy.Cash;
    clock.Update(TimeSpan.FromDays(40));
    staff.Update(TimeSpan.Zero);
    clock.Update(TimeSpan.FromDays(40));
    staff.Update(TimeSpan.Zero);
    Assert.That(before - economy.Cash, Is.EqualTo(ParkStaff.WagePerMonth));
    Assert.That(staff.Wages, Is.EqualTo(ParkStaff.WagePerMonth));

    Assert.That(staff.FireVendor(0), Is.True);
    Assert.That(staff.Vendors, Is.Zero);
    Assert.That(staff.FireVendor(0), Is.False);
  }

  [Test]
  public void Animals_KeepDucksOnTheWater() {
    var park = NewPark();
    // One pond tile is all a duck may swim to.
    park.WaterTiles[(5, 5)] = new OpenRCT3.Simulation.WaterPool(0, [(5, 5)]);
    park.Animals.Add(new ParkAnimal("duck", new System.Numerics.Vector3(0, 0, 0)));
    park.Animals.Add(new ParkAnimal("seagull", new System.Numerics.Vector3(20, 0, 5)));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var animals = new ParkAnimals(park, clock, mapWidth: 40, mapHeight: 40);

    // Twenty in-game minutes: the duck swims ten tiles, more than enough.
    clock.Update(TimeSpan.FromSeconds(20));
    animals.Update(TimeSpan.Zero);

    var duck = park.Animals[0];
    Assert.That((int)duck.Position.X, Is.EqualTo(5));
    Assert.That((int)duck.Position.Y, Is.EqualTo(5));
    // The seagull flies anywhere but stays on the map.
    var gull = park.Animals[1];
    Assert.That(gull.Position.X, Is.InRange(0f, 39f));
    Assert.That(gull.Position.Y, Is.InRange(0f, 39f));
    Assert.That(gull.Position.Z, Is.EqualTo(5f), "flying keeps its height");
  }

  [Test]
  public void Messages_KeepTheNewestAndStampTheClock() {
    var clock = new OpenRCT3.Simulation.ParkClock();
    clock.Update(TimeSpan.FromMinutes(90));
    var messages = new ParkMessages(clock);
    for (var i = 0; i < ParkMessages.MaxKept + 10; i++) messages.Post($"line {i}");

    Assert.That(messages.Posted, Is.EqualTo(ParkMessages.MaxKept + 10));
    Assert.That(messages.Recent, Has.Count.EqualTo(ParkMessages.MaxKept));
    Assert.That(messages.Recent[0].Text, Is.EqualTo("line 10"), "the oldest lines fall off");
    Assert.That(messages.Recent[^1].Text, Is.EqualTo($"line {ParkMessages.MaxKept + 9}"));
    Assert.That(messages.Recent[^1].Time,
      Is.EqualTo(clock.Now.TimeOfDay.TotalMinutes), "stamped with the in-game time");
  }

  [Test]
  public void Messages_ClearDropsTheKeptLines() {
    var messages = new ParkMessages(new OpenRCT3.Simulation.ParkClock());
    messages.Post("one");
    messages.Post("two");

    Assert.That(messages.Clear(), Is.EqualTo(2));
    Assert.That(messages.Recent, Is.Empty);
    Assert.That(messages.Posted, Is.EqualTo(2), "the posted total stays for the record");
    Assert.That(messages.Clear(), Is.Zero);
  }

  [Test]
  public void Guests_OnlyPickRidesTheyCanAfford() {
    var park = NewPark(rides: 2);
    park.Rides[1] = park.Rides[1] with { TicketPrice = 1_000_000 };
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);

    var picked = guests.Guests.Where(g => g.TargetRide >= 0).ToList();
    Assert.That(picked, Is.Not.Empty);
    Assert.That(picked.Any(g => g.TargetRide == 1), Is.False, "nobody targets a ride they cannot pay for");
  }

  [Test]
  public void Guests_QueueTimeGrowsWhileWaiting() {
    var park = NewPark(rides: 1);
    park.QueueLines.Add(new ParkQueueLine(0, (0, 0), 100, [(0, 0)]));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    // The ride never dispatches, so everyone who reaches it waits.
    guests.Access = (_, _) => RideAccess.Wait;

    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);
    var first = guests.Guests.Max(g => g.QueueMinutes);
    Assert.That(first, Is.Zero, "queue time starts counting the update after joining");

    clock.Update(TimeSpan.FromSeconds(20));
    guests.Update(TimeSpan.Zero);
    var second = guests.Guests.Max(g => g.QueueMinutes);
    Assert.That(second, Is.EqualTo(20), "twenty in-game minutes waiting");

    clock.Update(TimeSpan.FromSeconds(20));
    guests.Update(TimeSpan.Zero);
    Assert.That(guests.Guests.Max(g => g.QueueMinutes), Is.EqualTo(40), "and it keeps growing");
  }

  [Test]
  public void Research_SpendsTheBudgetAndAdvancesLevels() {
    var park = NewPark();
    park.ResearchMonthlyBudget = 100;
    park.ResearchCategories.Add(new ParkResearchCategory("A", Level: 0, DevelopCost: 10, Available: true));
    park.ResearchCategories.Add(new ParkResearchCategory("B", Level: 0, DevelopCost: 10, Available: true));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var cash = economy.Cash;
    var research = new ParkResearch(park, clock, economy);

    // The first month boundary only records the month; the next one pays out.
    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);
    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);

    Assert.That(research.Spent, Is.EqualTo(100), "one month's budget");
    Assert.That(economy.Cash, Is.EqualTo(cash - 100), "research comes out of the park's cash");
    Assert.That(park.ResearchCategories[0].Level, Is.EqualTo(1));
    Assert.That(park.ResearchCategories[1].Level, Is.EqualTo(1));
    Assert.That(research.LevelsGained, Is.EqualTo(2));
    // Each category got half the budget and paid its 10-unit item.
    Assert.That(park.ResearchCategories[0].Budget, Is.EqualTo(40));
    Assert.That(park.ResearchCategories[0].Invented, Is.True);
  }

  [Test]
  public void Research_UnlocksThemedScenery() {
    var park = NewPark();
    park.ResearchMonthlyBudget = 100;
    park.ResearchCategories.Add(new ParkResearchCategory("Adventure", Level: 0, DevelopCost: 10, Available: true));
    park.SceneryTypes.Add(new ParkSceneryType("AdvTree",
      "Style\\Themed\\Adventure\\style", Available: true, Invented: false));
    park.SceneryTypes.Add(new ParkSceneryType("SpaceTree",
      "Style\\Themed\\Space\\style", Available: true, Invented: false));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var research = new ParkResearch(park, clock, economy);

    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);
    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);

    Assert.That(research.LevelsGained, Is.EqualTo(1));
    Assert.That(park.SceneryTypes[0].Invented, Is.True, "the category's themed item is invented");
    Assert.That(park.SceneryTypes[1].Invented, Is.False, "other themes stay locked");
    Assert.That(research.Invented, Is.EqualTo(1));
  }

  [Test]
  public void Research_UnlockableCategoriesMatchTheirTheme() {
    var park = NewPark();
    park.ResearchMonthlyBudget = 100;
    park.ResearchCategories.Add(new ParkResearchCategory("FrightNight_Unlockable",
      Level: 0, DevelopCost: 10, Available: true));
    park.SceneryTypes.Add(new ParkSceneryType("SpookyTree",
      "Style\\Themed\\FrightNight\\style", Available: true, Invented: false));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var research = new ParkResearch(park, clock, new ParkEconomy(park, clock));

    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);
    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);

    Assert.That(park.SceneryTypes[0].Invented, Is.True);
  }

  [Test]
  public void Research_UnlocksThemedAttractions() {
    var park = NewPark();
    park.ResearchMonthlyBudget = 100;
    park.ResearchCategories.Add(new ParkResearchCategory("Adventure",
      Level: 0, DevelopCost: 10, Available: true));
    park.AttractionTypes.Add(new ParkAttractionType("AdvStall",
      "Style\\Themed\\Adventure\\style", Available: true, Invented: false));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var research = new ParkResearch(park, clock, new ParkEconomy(park, clock));

    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);
    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);

    Assert.That(park.AttractionTypes[0].Invented, Is.True, "the themed attraction is invented");
    Assert.That(research.Invented, Is.EqualTo(1));
  }

  [Test]
  public void Research_PriorityGetsMoreOfTheBudget() {
    var park = NewPark();
    park.ResearchMonthlyBudget = 100;
    park.ResearchPriorities.AddRange([3, 1]);
    park.ResearchCategories.Add(new ParkResearchCategory("A", Level: 0, DevelopCost: 1000, Available: true));
    park.ResearchCategories.Add(new ParkResearchCategory("B", Level: 0, DevelopCost: 1000, Available: true));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var research = new ParkResearch(park, clock, economy);

    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);
    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);

    Assert.That(park.ResearchCategories[0].Budget, Is.EqualTo(75), "priority 3 of 4");
    Assert.That(park.ResearchCategories[1].Budget, Is.EqualTo(25), "priority 1 of 4");
  }

  [Test]
  public void Research_WithoutABudgetChangesNothing() {
    var park = NewPark();
    park.ResearchCategories.Add(new ParkResearchCategory("A", Level: 0, DevelopCost: 10, Available: true));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var research = new ParkResearch(park, clock, economy);

    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);
    clock.Update(TimeSpan.FromDays(40));
    research.Update(TimeSpan.Zero);

    Assert.That(research.Spent, Is.Zero);
    Assert.That(park.ResearchCategories[0].Level, Is.Zero);
  }

  [Test]
  public void Guests_DropLitterAfterEating() {
    var park = NewPark();
    park.Rides.Add(new ParkRide("stall", "Food", "test:anr", Column: 11, Row: 0, TicketPrice: 50));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var litter = new ParkLitter();
    guests.Littered += tile => litter.Drop(tile.X, tile.Y);

    // 600 in-game minutes in one-minute steps (like real frames): guests get hungry,
    // eat at the stall, finish the meal and drop wrappers.
    for (var i = 0; i < 600; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
    }

    Assert.That(litter.Total, Is.GreaterThan(0));
  }

  [Test]
  public void Guests_PreferMoreExcitingRides() {
    var park = NewPark();
    park.Rides.Add(new ParkRide("ride", "Boring", "test:anr", Column: 6, Row: 0,
      TicketPrice: 100, Excitement: 0.1f));
    park.Rides.Add(new ParkRide("ride", "Exciting", "test:anr", Column: 6, Row: 0,
      TicketPrice: 100, Excitement: 8f));
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);

    for (var i = 0; i < 600; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
      rides.Update(TimeSpan.Zero);
    }

    Assert.That(rides.StatsFor(1).Riders, Is.GreaterThan(rides.StatsFor(0).Riders),
      "the exciting ride draws more riders");
  }

  // A park in the rain, with or without a shop to sell umbrellas.
  private static ParkGuests RunInTheRain(bool withShop) {
    var park = NewPark(rides: 4);
    if (withShop)
      park.Rides.Add(new ParkRide("stall", "Shop", "test:anr", Column: 11, Row: 0, TicketPrice: 50));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy) { IsRaining = () => true };
    for (var i = 0; i < 600; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
    }
    return guests;
  }

  [Test]
  public void Guests_BuyUmbrellasInTheRain() {
    var guests = RunInTheRain(withShop: true);

    Assert.That(guests.UmbrellasSold, Is.GreaterThan(0));
    Assert.That(guests.UmbrellaHolders, Is.GreaterThan(0));
  }

  [Test]
  public void Guests_NeedAShopToBuyUmbrellas() {
    var guests = RunInTheRain(withShop: false);

    Assert.That(guests.UmbrellasSold, Is.Zero);
  }

  [Test]
  public void Guests_StayWhenTheParkClosesAfterMidnight() {
    var park = NewPark(rides: 4);
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    park.SetOpeningHours(420, 120); // 07:00 to 02:00 the next day
    var clock = new OpenRCT3.Simulation.ParkClock(new DateTime(2004, 3, 1, 9, 0, 0));
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Count, Is.GreaterThan(0), "the park is open at 09:00");
  }

  [Test]
  public void Guests_LeaveWhenTheParkIsClosed() {
    var park = NewPark(rides: 4);
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    park.SetOpeningHours(600, 1200); // 10:00 to 20:00
    var clock = new OpenRCT3.Simulation.ParkClock(new DateTime(2004, 3, 1, 9, 0, 0));
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    clock.Update(TimeSpan.FromSeconds(1));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Count, Is.Zero, "the park is shut before it opens");
  }

  [Test]
  public void Guests_ArriveAtTheEntrance() {
    var park = NewPark(rides: 8);
    park.Entrances.Add((0, 0));
    for (var x = 0; x < 20; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    // Ten minutes: a few groups arrive and start walking from the gate.
    for (var i = 0; i < 10; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
    }

    Assert.That(guests.Count, Is.GreaterThan(0));
    Assert.That(guests.Guests.All(guest => guest.TileX <= 5), Is.True,
      "everyone came in through the entrance");
  }

  [Test]
  public void Guests_WalkToTheEntranceBeforeLeaving() {
    var park = NewPark(rides: 8);
    park.Entrances.Add((0, 0));
    for (var x = 0; x < 20; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    var sawLeaving = false;
    for (var i = 0; i < 400 && !sawLeaving; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
      sawLeaving = guests.Guests.Any(guest => guest.Leaving);
    }

    Assert.That(sawLeaving, Is.True, "a guest heads for the entrance instead of vanishing");
    // Give the walker time to reach the gate.
    for (var i = 0; i < 100; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
    }
    Assert.That(guests.Departures, Is.GreaterThan(0));
  }

  [Test]
  public void Build_ChargesForPathsAndRides() {
    var park = new Park();
    var terrain = new Terrain();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);

    Assert.That(park.TryBuildPath(5, 5, terrain, new OpenRCT3.Simulation.PathTile(), economy),
      Is.False, "no cash, no build");
    Assert.That(park.TryBuildRide(5, 5, economy), Is.False);

    economy.Collect(Park.PathCost + Park.RideCost);
    Assert.That(park.TryBuildPath(5, 5, terrain, new OpenRCT3.Simulation.PathTile(), economy), Is.True);
    Assert.That(economy.Cash, Is.EqualTo(Park.RideCost), "the path was paid for");
    Assert.That(park.TryBuildRide(8, 8, economy), Is.True);
    Assert.That(economy.Cash, Is.Zero, "the ride was paid for");
  }

  [Test]
  public void Goals_CountCoastersTowardTheirTarget() {
    var park = NewPark(rides: 1);
    park.Rides.Add(new ParkRide("coaster", "Coaster", "test:anr", Column: 7, Row: 0));
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var rating = new ParkRating(park, guests, clock);
    var goals = new ParkGoals(park, clock, guests, rides, rating, economy);

    var oneCoaster = new ParkGoalCondition("CoasterCondition", 1, 0);
    var twoCoasters = new ParkGoalCondition("CoasterCondition", 2, 0);
    Assert.That(goals.IsMet(oneCoaster), Is.True);
    Assert.That(goals.IsMet(twoCoasters), Is.False);

    park.Rides.Add(new ParkRide("coaster", "Second", "test:anr", Column: 8, Row: 0));
    Assert.That(goals.IsMet(twoCoasters), Is.True);
    // Plain rides are not coasters.
    Assert.That(goals.CurrentFor(new ParkGoalCondition("CoasterCondition", 0, 0)), Is.EqualTo(2));
  }

  [Test]
  public void Goals_CheckLoanRepaymentAndShopProfit() {
    var park = NewPark();
    park.Rides.Add(new ParkRide("stall", "Fries", "test:anr", Column: 6, Row: 0, TicketPrice: 50));
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    // Cash on hand and an outstanding loan, as a saved park has.
    park.UpdateMoney(5000, 1000);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    var rating = new ParkRating(park, guests, clock);
    var goals = new ParkGoals(park, clock, guests, rides, rating, economy);

    var repay = new ParkGoalCondition("RepayLoanCondition", 0, 0);
    Assert.That(goals.IsMet(repay), Is.False, "the loan is outstanding");
    Assert.That(economy.RepayLoan(1000), Is.True);
    Assert.That(goals.IsMet(repay), Is.True, "no loan left to repay");

    var shopProfit = new ParkGoalCondition("ShopProfitCondition", 1, 0);
    Assert.That(goals.IsMet(shopProfit), Is.False, "no sales yet");
    for (var i = 0; i < 720; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
    }
    Assert.That(rides.StatsFor(0).Income, Is.GreaterThan(0), "a guest bought something");
    Assert.That(goals.IsMet(shopProfit), Is.True);
  }

  [Test]
  public void Rides_HandleRidesBuiltLater() {
    var park = NewPark();
    for (var x = 0; x < 12; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rides = new ParkRides(park, clock, guests, economy);
    // The Ride tool adds a ride while the park runs.
    park.Rides.Add(new ParkRide("ride", "Late", "test:anr",
      Column: 6, Row: 0, TicketPrice: 100));

    for (var i = 0; i < 600; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
    }

    Assert.That(rides.StatsFor(0).Riders, Is.GreaterThan(0), "the new ride served guests");
    Assert.That(rides.Riders, Is.GreaterThan(0));
  }

  [Test]
  public void Rides_KeepTheTypeTheyWereBuiltWith() {
    var park = NewPark();
    var economy = new ParkEconomy(park, new OpenRCT3.Simulation.ParkClock());
    economy.Collect(Park.RideCost);

    Assert.That(park.TryBuildRide(8, 8, economy, name: "Carousel", type: "Carousel:anr"), Is.True);
    var ride = park.Rides[^1];
    Assert.That(ride.Name, Is.EqualTo("Carousel"));
    Assert.That(ride.Type, Is.EqualTo("Carousel:anr"), "the chosen attraction type is kept");
  }

  [Test]
  public void Economy_CannotBorrowBeyondTheLimitOrRepayNothing() {
    var park = new Park();
    var economy = new ParkEconomy(park, new OpenRCT3.Simulation.ParkClock());

    Assert.That(economy.MaxLoan, Is.Zero);
    Assert.That(economy.TakeLoan(100), Is.False, "no loan limit, no borrowing");
    Assert.That(economy.RepayLoan(100), Is.False, "nothing owed");
  }

  [Test]
  public void Guests_StayOnRidesForTheirDuration() {
    var park = NewPark(rides: 8);
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);

    var sawOnRide = false;
    for (var i = 0; i < 60 && !sawOnRide; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
      sawOnRide = guests.OnRides > 0;
    }

    Assert.That(sawOnRide, Is.True, "guests spend time on the rides they board");
  }

  [Test]
  public void Park_SetsTicketPrices() {
    var park = NewPark(rides: 2);
    Assert.That(park.Rides[0].TicketPrice, Is.EqualTo(100));

    Assert.That(park.SetTicketPrice(0, 450), Is.True);
    Assert.That(park.Rides[0].TicketPrice, Is.EqualTo(450));
    Assert.That(park.Rides[1].TicketPrice, Is.EqualTo(100), "other rides keep theirs");

    Assert.That(park.SetTicketPrice(0, -5), Is.True);
    Assert.That(park.Rides[0].TicketPrice, Is.Zero, "prices never go negative");
    Assert.That(park.SetTicketPrice(9, 100), Is.False, "no such ride");
  }

  [Test]
  public void Rating_FallsWithLitter() {
    var park = NewPark(rides: 4);
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var litter = new ParkLitter();
    var clean = new ParkRating(park, guests, clock, litter: litter);

    clock.Update(TimeSpan.FromSeconds(60));
    clean.Update(TimeSpan.Zero);
    var cleanTarget = clean.Target;

    for (var i = 0; i < 10; i++) litter.Drop(i, 0);
    var dirty = new ParkRating(park, guests, clock, litter: litter);
    dirty.Update(TimeSpan.Zero);

    Assert.That(litter.Total, Is.EqualTo(10));
    Assert.That(dirty.Target, Is.LessThan(cleanTarget));
  }

  // A park whose guests can never board, so their satisfaction drains out while
  // they walk the paths. Identical runs except for guard coverage and entertainment.
  private static ParkGuests RunUnhappyGuests(bool guarded,
    Func<(int X, int Y), double>? entertainment = null) {
    var park = NewPark(rides: 8);
    for (var x = 0; x < 10; x++) park.Paths[(x, 0)] = new OpenRCT3.Simulation.PathTile();
    var clock = new OpenRCT3.Simulation.ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy) {
      Access = (_, _) => RideAccess.GiveUp,
      IsGuarded = _ => guarded,
      Entertainment = entertainment
    };
    for (var i = 0; i < 1500; i++) {
      clock.Update(TimeSpan.FromSeconds(1));
      guests.Update(TimeSpan.Zero);
    }
    return guests;
  }

  [Test]
  public void Guests_UnhappyGuestsVandalize() {
    var guests = RunUnhappyGuests(guarded: false);

    Assert.That(guests.VandalAttempts, Is.GreaterThan(0), "unhappy guests lash out");
    Assert.That(guests.Vandalisms, Is.EqualTo(guests.VandalAttempts), "nothing stops them");
  }

  [Test]
  public void Guests_GuardsPreventVandalism() {
    var unguarded = RunUnhappyGuests(guarded: false);
    var guarded = RunUnhappyGuests(guarded: true);

    Assert.That(guarded.VandalAttempts, Is.EqualTo(unguarded.VandalAttempts), "the same guests lash out");
    Assert.That(guarded.VandalAttempts, Is.GreaterThan(0));
    Assert.That(guarded.Vandalisms, Is.Zero, "a guard covers every tile");
  }

  [Test]
  public void Guests_EntertainersLiftSatisfaction() {
    var bored = RunUnhappyGuests(guarded: false);
    var entertained = RunUnhappyGuests(guarded: false,
      entertainment: _ => ParkEntertainers.BonusPerMinute);

    Assert.That(entertained.EntertainedMinutes, Is.GreaterThan(0), "guests walked near the show");
    Assert.That(entertained.VandalAttempts, Is.LessThan(bored.VandalAttempts),
      "cheered guests lash out less");
    Assert.That(entertained.UnhappyDepartures, Is.LessThan(bored.UnhappyDepartures),
      "cheered guests leave less often");
  }
}
