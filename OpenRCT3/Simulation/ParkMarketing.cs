// Park Marketing
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Runs the park's advertising campaigns and tells the guest simulation how
/// many extra guests they pull in.
/// </summary>
/// <remarks>
/// Each campaign costs a flat fee when it launches and runs for
/// <see cref="DaysPerCampaign"/> in-game days. There is one channel per
/// campaign kind and one campaign per channel at a time; running campaigns
/// multiply their arrival boosts. Advertising is not free: the fee comes out
/// of the park's cash and a campaign cannot start without it.
/// </remarks>
public class ParkMarketing(ParkClock clock, ParkEconomy economy) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>The advertising channels a campaign can run on.</summary>
  public enum Channel {
    /// <summary>Spots on the park's own radio station.</summary>
    ParkRadio,
    /// <summary>Billboards along the roads around the park.</summary>
    Billboard,
    /// <summary>Television commercials.</summary>
    TvSpot,
    /// <summary>Ads in the newspapers.</summary>
    Newspaper
  }

  /// <summary>What a campaign on one channel costs and brings in.</summary>
  /// <param name="Cost">Flat fee charged when the campaign launches, in game units.</param>
  /// <param name="Boost">Multiplier applied to guest arrivals while the campaign runs.</param>
  public sealed record Campaign(long Cost, double Boost);

  /// <summary>In-game days one campaign runs before it ends on its own.</summary>
  public const double DaysPerCampaign = 7;
  /// <summary>In-game minutes one campaign runs.</summary>
  public const double MinutesPerCampaign = DaysPerCampaign * 24 * 60;

  private static readonly Campaign[] campaigns = [
    new(20000, 1.2),  // ParkRadio
    new(30000, 1.3),  // Billboard
    new(50000, 1.5),  // TvSpot
    new(40000, 1.4)   // Newspaper
  ];

  private readonly Dictionary<Channel, double> remaining = [];
  private TimeSpan lastGameTime;

  /// <summary>The cost and boost of a campaign on a channel.</summary>
  public static Campaign Info(Channel channel) => campaigns[Convert.ToInt32(channel)];

  /// <summary>Campaigns running right now.</summary>
  public int Active => remaining.Count(pair => pair.Value > 0);
  /// <summary>In-game minutes left on a channel's campaign, 0 when it is not running.</summary>
  public double Remaining(Channel channel) => remaining.GetValueOrDefault(channel);
  /// <summary>Whether a campaign is running on a channel.</summary>
  public bool IsAdvertising(Channel channel) => Remaining(channel) > 0;
  /// <summary>Money spent on advertising since the park loaded.</summary>
  public long Spent { get; private set; }
  /// <summary>Campaigns launched since the park loaded.</summary>
  public int Launches { get; private set; }
  /// <summary>Campaigns that ran out since the park loaded.</summary>
  public int Finished { get; private set; }

  /// <summary>Share of the usual guest arrivals the running campaigns pull in; 1 with none.</summary>
  public double ArrivalFactor {
    get {
      var factor = 1.0;
      foreach (var pair in remaining)
        if (pair.Value > 0) factor *= Info(pair.Key).Boost;
      return factor;
    }
  }

  /// <summary>
  /// Starts a campaign on <paramref name="channel"/>, charging its fee.
  /// </summary>
  /// <returns>False when that channel is already advertising or the park cannot pay.</returns>
  public bool Launch(Channel channel) {
    if (IsAdvertising(channel)) return false;
    var campaign = Info(channel);
    if (economy.Cash < campaign.Cost) return false;
    economy.Charge(campaign.Cost);
    remaining[channel] = MinutesPerCampaign;
    Spent += campaign.Cost;
    Launches++;
    return true;
  }

  /// <summary>
  /// Stops a running campaign early; the fee is not refunded.
  /// </summary>
  /// <returns>False when nothing was running on that channel.</returns>
  public bool Cancel(Channel channel) {
    if (!IsAdvertising(channel)) return false;
    remaining[channel] = 0;
    return true;
  }

  /// <summary>Stops every running campaign.</summary>
  /// <returns>How many campaigns were stopped.</returns>
  public int CancelAll() {
    var stopped = 0;
    foreach (var channel in remaining.Keys.ToList())
      if (Cancel(channel)) stopped++;
    return stopped;
  }

  public override void Update(TimeSpan delta) {
    // Follow the park clock, so pausing and the clock speed apply to campaigns too.
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0) return;
    foreach (var channel in remaining.Keys.ToList()) {
      if (remaining[channel] <= 0) continue;
      remaining[channel] -= minutes;
      if (remaining[channel] > 0) continue;
      remaining[channel] = 0;
      Finished++;
    }
  }
}
