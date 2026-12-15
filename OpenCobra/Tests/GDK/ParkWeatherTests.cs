// Park Weather Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class ParkWeatherTests {
  [Test]
  public void Weather_ResumesFromTheSavedState() {
    var saved = new ParkWeatherState { Type = 2, Temperature = 27 };
    var weather = new ParkWeather(new ParkClock(), saved);
    Assert.That(weather.Weather, Is.EqualTo(ParkWeather.Kind.Rain));
    Assert.That(weather.ArchiveType, Is.EqualTo(2), "the archive type round-trips");
    Assert.That(weather.Temperature, Is.EqualTo(27));
    Assert.That(weather.ClosesRides, Is.False, "only storms close the rides");

    saved.Type = 3;
    Assert.That(new ParkWeather(new ParkClock(), saved).ClosesRides, Is.True);

    // Nothing saved: the usual sunny start.
    var fresh = new ParkWeather(new ParkClock());
    Assert.That(fresh.Weather, Is.EqualTo(ParkWeather.Kind.Sunny));
    Assert.That(fresh.ArchiveType, Is.Zero);
  }

  [Test]
  public void Weather_RollsOverTheDay() {
    var clock = new ParkClock();
    var weather = new ParkWeather(clock);
    Assert.That(weather.ArrivalFactor, Is.EqualTo(1.0), "the day starts sunny");

    // One game day: 1440 in-game minutes = 1440 real seconds.
    clock.Update(TimeSpan.FromSeconds(1440));
    weather.Update(TimeSpan.Zero);

    Assert.That(weather.Changes, Is.GreaterThan(0), "the weather is rolled every few hours");
    Assert.That(weather.ArrivalFactor, Is.InRange(0.25, 1.0));
  }

  [Test]
  public void Weather_ArrivalFactorMatchesTheState() {
    var weather = new ParkWeather(new ParkClock());
    for (var i = 0; i < 100; i++) weather.Roll();
    var expected = weather.Weather switch {
      ParkWeather.Kind.Sunny => 1.0,
      ParkWeather.Kind.Cloudy => 0.85,
      ParkWeather.Kind.Rain => 0.5,
      _ => 0.25
    };
    Assert.That(weather.ArrivalFactor, Is.EqualTo(expected));
  }

  [Test]
  public void Guests_ArrivalsFollowTheWeatherFactor() {
    var park = new Park();
    for (var i = 0; i < 4; i++)
      park.Rides.Add(new ParkRide("ride", $"Ride {i}", "test:anr", Column: 6, Row: 0));
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var guests = new ParkGuests(park, clock, economy) { ArrivalFactor = () => 0.0 };

    clock.Update(TimeSpan.FromSeconds(60));
    guests.Update(TimeSpan.Zero);

    Assert.That(guests.Arrivals, Is.Zero, "nobody arrives in a storm of factor zero");
  }

  [Test]
  public void Weather_ClosesRidesInAStorm() {
    var weather = new ParkWeather(new ParkClock());
    for (var i = 0; i < 10000 && weather.Weather != ParkWeather.Kind.Storm; i++) weather.Roll();
    Assert.That(weather.Weather, Is.EqualTo(ParkWeather.Kind.Storm), "the cycle reaches storms");
    Assert.That(weather.ClosesRides, Is.True);

    for (var i = 0; i < 10000 && weather.Weather == ParkWeather.Kind.Storm; i++) weather.Roll();
    Assert.That(weather.Weather, Is.Not.EqualTo(ParkWeather.Kind.Storm), "the cycle leaves storms");
    Assert.That(weather.ClosesRides, Is.False);
  }
}
