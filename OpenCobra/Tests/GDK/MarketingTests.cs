// Marketing Tests
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using NUnit.Framework;
using OpenRCT3.Simulation;

namespace OpenCobra.Tests.GDK;

[TestFixture]
public class MarketingTests {
  private static (ParkClock Clock, ParkEconomy Economy, ParkMarketing Marketing) NewPark() {
    var park = new Park();
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    return (clock, economy, new ParkMarketing(clock, economy));
  }

  [Test]
  public void Campaign_ChargesItsFeeAndBoostsArrivals() {
    var (_, economy, marketing) = NewPark();
    var tv = ParkMarketing.Info(ParkMarketing.Channel.TvSpot);
    economy.Collect(tv.Cost);

    Assert.That(marketing.Launch(ParkMarketing.Channel.TvSpot), Is.True);
    Assert.That(marketing.Active, Is.EqualTo(1));
    Assert.That(marketing.ArrivalFactor, Is.EqualTo(tv.Boost));
    Assert.That(marketing.Spent, Is.EqualTo(tv.Cost));
    Assert.That(economy.Cash, Is.Zero, "the fee is paid up front");
  }

  [Test]
  public void Campaign_EndsAfterItsDays() {
    var (clock, economy, marketing) = NewPark();
    economy.Collect(ParkMarketing.Info(ParkMarketing.Channel.Billboard).Cost);
    marketing.Launch(ParkMarketing.Channel.Billboard);
    marketing.Update(TimeSpan.Zero);

    // One real second is one in-game minute: the campaign runs for its days.
    clock.Update(TimeSpan.FromSeconds(ParkMarketing.MinutesPerCampaign - 10));
    marketing.Update(TimeSpan.Zero);
    Assert.That(marketing.IsAdvertising(ParkMarketing.Channel.Billboard), Is.True);
    Assert.That(marketing.ArrivalFactor, Is.GreaterThan(1.0));

    clock.Update(TimeSpan.FromSeconds(20));
    marketing.Update(TimeSpan.Zero);
    Assert.That(marketing.IsAdvertising(ParkMarketing.Channel.Billboard), Is.False);
    Assert.That(marketing.ArrivalFactor, Is.EqualTo(1.0));
    Assert.That(marketing.Finished, Is.EqualTo(1));
  }

  [Test]
  public void Campaign_RefusesWithoutCashOrOnABusyChannel() {
    var (_, economy, marketing) = NewPark();
    Assert.That(marketing.Launch(ParkMarketing.Channel.ParkRadio), Is.False, "no cash, no ads");

    economy.Collect(ParkMarketing.Info(ParkMarketing.Channel.ParkRadio).Cost);
    Assert.That(marketing.Launch(ParkMarketing.Channel.ParkRadio), Is.True);
    Assert.That(marketing.Launch(ParkMarketing.Channel.ParkRadio), Is.False, "one campaign per channel");
    Assert.That(marketing.Launch(ParkMarketing.Channel.Newspaper), Is.False, "the cash is gone");
  }

  [Test]
  public void Channels_StackTheirBoosts() {
    var (_, economy, marketing) = NewPark();
    var radio = ParkMarketing.Info(ParkMarketing.Channel.ParkRadio);
    var tv = ParkMarketing.Info(ParkMarketing.Channel.TvSpot);
    economy.Collect(radio.Cost + tv.Cost);

    Assert.That(marketing.Launch(ParkMarketing.Channel.ParkRadio), Is.True);
    Assert.That(marketing.Launch(ParkMarketing.Channel.TvSpot), Is.True);
    Assert.That(marketing.Active, Is.EqualTo(2));
    Assert.That(marketing.ArrivalFactor, Is.EqualTo(radio.Boost * tv.Boost).Within(1e-9));
  }

  [Test]
  public void Cancel_StopsTheBoostWithoutARefund() {
    var (_, economy, marketing) = NewPark();
    economy.Collect(ParkMarketing.Info(ParkMarketing.Channel.Newspaper).Cost);
    marketing.Launch(ParkMarketing.Channel.Newspaper);
    var cash = economy.Cash;

    Assert.That(marketing.Cancel(ParkMarketing.Channel.Newspaper), Is.True);
    Assert.That(marketing.Cancel(ParkMarketing.Channel.Newspaper), Is.False);
    Assert.That(marketing.ArrivalFactor, Is.EqualTo(1.0));
    Assert.That(economy.Cash, Is.EqualTo(cash), "cancelling does not refund");
  }

  [Test]
  public void Guests_ArrivalsFollowTheMarketingFactor() {
    var park = new Park();
    for (var i = 0; i < 4; i++)
      park.Rides.Add(new ParkRide("ride", $"Ride {i}", "test:anr", Column: 6, Row: 0));
    var clock = new ParkClock();
    var economy = new ParkEconomy(park, clock);
    var marketing = new ParkMarketing(clock, economy);
    var guests = new ParkGuests(park, clock, economy) { ArrivalFactor = () => marketing.ArrivalFactor };
    economy.Collect(ParkMarketing.Info(ParkMarketing.Channel.TvSpot).Cost);

    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);
    var without = guests.Arrivals;

    marketing.Launch(ParkMarketing.Channel.TvSpot);
    clock.Update(TimeSpan.FromSeconds(600));
    guests.Update(TimeSpan.Zero);
    var with = guests.Arrivals - without;

    Assert.That(with, Is.GreaterThan(without), "the TV spot pulls in more guests");
  }
}
