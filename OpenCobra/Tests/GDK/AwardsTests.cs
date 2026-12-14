// Awards Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class AwardsTests {
  [Test]
  public void Awards_ThrillFollowsTheRides() {
    var park = new Park();
    park.Rides.Add(new ParkRide("ride", "Thrilling", "test:anr", Column: 6, Row: 0, Excitement: 6));
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rating = new ParkRating(park, guests, clock);
    var awards = new ParkAwards(park, clock, guests, rating);

    awards.Evaluate();
    Assert.That(awards.Held, Does.Contain("Thrilling Park"));
    Assert.That(awards.Gained, Is.EqualTo(1));

    // A calm ride is not thrilling enough any more.
    park.Rides[0] = park.Rides[0] with { Excitement = 1 };
    awards.Evaluate();
    Assert.That(awards.Held, Does.Not.Contain("Thrilling Park"));
    Assert.That(awards.Lost, Is.EqualTo(1));
  }

  [Test]
  public void Awards_CleanNeedsGuestsAndNoLitter() {
    var park = new Park();
    for (var i = 0; i < 4; i++)
      park.Rides.Add(new ParkRide("ride", $"Ride {i}", "test:anr", Column: 6, Row: 0));
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rating = new ParkRating(park, guests, clock);
    var litter = new ParkLitter();
    var awards = new ParkAwards(park, clock, guests, rating, litter);

    // No guests yet, so there is nothing to keep clean.
    awards.Evaluate();
    Assert.That(awards.Held, Does.Not.Contain("Cleanest Park"));

    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);
    awards.Evaluate();
    Assert.That(awards.Held, Does.Contain("Cleanest Park"));

    for (var i = 0; i < guests.Count + 1; i++) litter.Drop(i, 0);
    awards.Evaluate();
    Assert.That(awards.Held, Does.Not.Contain("Cleanest Park"), "too much litter per guest");
  }

  [Test]
  public void Awards_ReputationEarnsParkOfTheMonth() {
    var park = new Park();
    for (var i = 0; i < 30; i++)
      park.Rides.Add(new ParkRide("ride", $"Ride {i}", "test:anr", Column: 6, Row: 0));
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rating = new ParkRating(park, guests, clock);
    var awards = new ParkAwards(park, clock, guests, rating);

    // The rating drifts up toward its target over a couple of in-game hours.
    clock.Update(TimeSpan.FromSeconds(120 * 60));
    rating.Update(TimeSpan.Zero);
    awards.Evaluate();

    Assert.That(rating.Rating, Is.GreaterThanOrEqualTo(ParkAwards.MonthlyRating));
    Assert.That(awards.Held, Does.Contain("Park of the Month"));
  }

  [Test]
  public void Awards_RecheckHourly() {
    var park = new Park();
    for (var i = 0; i < 30; i++)
      park.Rides.Add(new ParkRide("ride", $"Ride {i}", "test:anr", Column: 6, Row: 0));
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy);
    var rating = new ParkRating(park, guests, clock);
    var awards = new ParkAwards(park, clock, guests, rating);

    awards.Update(TimeSpan.Zero);
    var gained = awards.Gained;
    // Within the same hour nothing is re-evaluated.
    awards.Update(TimeSpan.Zero);
    Assert.That(awards.Gained, Is.EqualTo(gained));

    clock.Update(TimeSpan.FromSeconds(61));
    awards.Update(TimeSpan.Zero);
    Assert.That(awards.Gained, Is.GreaterThanOrEqualTo(gained));
  }
}
