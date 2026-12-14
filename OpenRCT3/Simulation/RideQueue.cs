// Ride Queue
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Limits how many guests a ride takes between dispatches, so guests queue
/// at the entrance instead of all boarding at once.
/// </summary>
/// <remarks>
/// Each ride dispatches a train every <see cref="DispatchMinutes"/> and seats
/// <see cref="RidersPerCar"/> per car. The guest simulation consults
/// <see cref="CanBoard"/> before boarding and reports boardings through
/// <see cref="OnBoarded"/>. Stalls serve instantly.
/// </remarks>
public class RideQueue(Park park, ParkClock clock) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>In-game minutes between two dispatches of one ride.</summary>
  public const double DispatchMinutes = 5;
  /// <summary>Riders one car seats.</summary>
  public const int RidersPerCar = 4;

  private readonly double[] nextDispatch = new double[park.Rides.Count];
  private readonly int[] served = new int[park.Rides.Count];
  private TimeSpan lastGameTime;
  private double gameMinutes;

  /// <summary>Riders the ride serves in one dispatch (at least one).</summary>
  public int SeatsFor(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= park.Rides.Count) return 0;
    var ride = park.Rides[rideIndex];
    return Math.Max(1, ride.CarsPerTrain * ride.Trains * RidersPerCar);
  }

  /// <summary>Riders boarded since the park loaded.</summary>
  public long Boardings { get; private set; }
  /// <summary>Riders turned away because the last dispatch was full, since the park loaded.</summary>
  public long TurnedAway { get; private set; }

  /// <summary>Riders served since the ride's last dispatch.</summary>
  public int ServedFor(int rideIndex) =>
    rideIndex >= 0 && rideIndex < served.Length ? served[rideIndex] : 0;

  /// <summary>
  /// Whether the ride can take another rider before its next dispatch.
  /// </summary>
  public bool CanBoard(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= park.Rides.Count) return true;
    // Shops and stalls serve everyone who walks up.
    if (park.Rides[rideIndex].Kind == "stall") return true;
    Advance(rideIndex);
    if (served[rideIndex] < SeatsFor(rideIndex)) return true;
    TurnedAway++;
    return false;
  }

  /// <summary>Counts one boarded rider against the ride's dispatch.</summary>
  public void OnBoarded(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= served.Length) return;
    if (park.Rides[rideIndex].Kind == "stall") return;
    Advance(rideIndex);
    if (served[rideIndex] >= SeatsFor(rideIndex)) return;
    served[rideIndex]++;
    Boardings++;
  }

  private void Advance(int rideIndex) {
    if (gameMinutes < nextDispatch[rideIndex]) return;
    nextDispatch[rideIndex] = gameMinutes + DispatchMinutes;
    served[rideIndex] = 0;
  }

  public override void Update(TimeSpan delta) {
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes > 0) gameMinutes += minutes;
  }
}
