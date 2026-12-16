// Ride Queue
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// Limits how many guests a ride takes between dispatches, and how many may
/// wait in its queue lines.
/// </summary>
/// <remarks>
/// Each ride dispatches a train every <see cref="DispatchMinutes"/> and seats
/// <see cref="RidersPerCar"/> per car. The guest simulation asks
/// <see cref="Access"/> what a guest at a ride can do and reports boardings
/// through <see cref="OnBoarded"/>; a ride's queue lines from the park file set
/// how many guests may wait. Stalls serve instantly.
/// </remarks>
public class RideQueue(Park park, ParkClock clock) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>In-game minutes between two dispatches of one ride.</summary>
  public const double DispatchMinutes = 5;
  /// <summary>Riders one car seats.</summary>
  public const int RidersPerCar = 4;
  /// <summary>Guests who may wait when the park has no queue line for a ride.</summary>
  public const int DefaultQueueCapacity = 20;

  private double[] nextDispatch = new double[park.Rides.Count];
  private int[] served = new int[park.Rides.Count];
  private int[] waitingGuests = new int[park.Rides.Count];
  private readonly HashSet<int> closed = [];
  private TimeSpan lastGameTime;
  private double gameMinutes;

  /// <summary>Whether the weather shuts the rides right now; hosts wire this to the weather.</summary>
  public Func<bool>? RidesClosed;
  /// <summary>Whether a stall still has something to sell; hosts wire this to the shops.</summary>
  public Func<int, bool>? StallOpen;

  /// <summary>Guests turned away because the park closed the ride, since the park loaded.</summary>
  public long ClosedByPark { get; private set; }

  /// <summary>Whether the park has closed a ride.</summary>
  public bool IsClosed(int rideIndex) => closed.Contains(rideIndex);

  /// <summary>
  /// Opens or closes a ride. A closed ride takes no guests, whatever its kind,
  /// and dispatches nothing until it is opened again.
  /// </summary>
  public void SetClosed(int rideIndex, bool isClosed) {
    if (rideIndex < 0 || rideIndex >= park.Rides.Count) return;
    if (isClosed) closed.Add(rideIndex); else closed.Remove(rideIndex);
  }

  /// <summary>Riders the ride serves in one dispatch (at least one).</summary>
  public int SeatsFor(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= park.Rides.Count) return 0;
    var ride = park.Rides[rideIndex];
    return Math.Max(1, ride.CarsPerTrain * ride.Trains * RidersPerCar);
  }

  /// <summary>Riders boarded since the park loaded.</summary>
  public long Boardings { get; private set; }
  /// <summary>Riders turned away because the queue was full, since the park loaded.</summary>
  public long TurnedAway { get; private set; }
  /// <summary>Times a guest was turned away because the weather had shut the ride, since the park loaded.</summary>
  public long ClosedForWeather { get; private set; }
  /// <summary>Guests waiting in all the park's queues right now.</summary>
  public int Waiting => waitingGuests.Sum();

  /// <summary>Guests waiting in a ride's queue right now.</summary>
  public int WaitingFor(int rideIndex) =>
    rideIndex >= 0 && rideIndex < waitingGuests.Length ? waitingGuests[rideIndex] : 0;

  /// <summary>Guests a ride's queue lines hold; <see cref="DefaultQueueCapacity"/> when the park has none for it.</summary>
  public int QueueCapacity(int rideIndex) {
    var size = park.QueueLines.Where(line => line.RideIndex == rideIndex).Sum(line => line.Size);
    return size > 0 ? size : DefaultQueueCapacity;
  }

  /// <summary>Riders served since the ride's last dispatch.</summary>
  public int ServedFor(int rideIndex) =>
    rideIndex >= 0 && rideIndex < served.Length ? served[rideIndex] : 0;

  /// <summary>
  /// In-game minutes a guest joining a ride's queue now would wait: one
  /// dispatch per batch of seats ahead of it. Stalls and empty queues wait none.
  /// </summary>
  public double WaitMinutes(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= park.Rides.Count) return 0;
    EnsureRide(rideIndex);
    if (park.Rides[rideIndex].Kind == "stall") return 0;
    var seats = SeatsFor(rideIndex);
    if (seats <= 0) return 0;
    return Math.Ceiling(waitingGuests[rideIndex] / (double)seats) * DispatchMinutes;
  }

  /// <summary>
  /// Riders a ride can serve per in-game hour while it runs: its seats per
  /// dispatch times the dispatches in an hour.
  /// </summary>
  public double RidersPerHour(int rideIndex) =>
    rideIndex >= 0 && rideIndex < park.Rides.Count
      ? SeatsFor(rideIndex) * 60.0 / DispatchMinutes
      : 0;

  /// <summary>
  /// Decides what a guest at a ride does: board now, wait in the queue, or give
  /// up when the queue is full.
  /// </summary>
  /// <param name="rideIndex">Index into Park.Rides.</param>
  /// <param name="waiting">Whether the guest is already waiting in this ride's queue.</param>
  public RideAccess Access(int rideIndex, bool waiting) {
    if (rideIndex < 0 || rideIndex >= park.Rides.Count) return RideAccess.Board;
    EnsureRide(rideIndex);
    // The park's own closure stops every kind of ride, stall or not.
    if (IsClosed(rideIndex)) {
      ClosedByPark++;
      return RideAccess.GiveUp;
    }
    // Shops and stalls serve everyone who walks up, while they have stock.
    if (park.Rides[rideIndex].Kind == "stall")
      return (StallOpen?.Invoke(rideIndex) ?? true) ? RideAccess.Board : RideAccess.GiveUp;
    // Storms shut the outdoor rides; indoor ones keep running.
    if ((RidesClosed?.Invoke() ?? false) && !park.Rides[rideIndex].UnderCover) {
      ClosedForWeather++;
      return RideAccess.GiveUp;
    }
    Advance(rideIndex);
    if (served[rideIndex] < SeatsFor(rideIndex)) {
      // A waiting guest leaves the queue to board.
      if (waiting) waitingGuests[rideIndex] = Math.Max(0, waitingGuests[rideIndex] - 1);
      return RideAccess.Board;
    }
    if (waiting) return RideAccess.Wait;
    if (waitingGuests[rideIndex] >= QueueCapacity(rideIndex)) {
      TurnedAway++;
      return RideAccess.GiveUp;
    }
    waitingGuests[rideIndex]++;
    return RideAccess.Wait;
  }

  /// <summary>Counts one boarded rider against the ride's dispatch.</summary>
  public void OnBoarded(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= park.Rides.Count) return;
    EnsureRide(rideIndex);
    if (park.Rides[rideIndex].Kind == "stall") return;
    Advance(rideIndex);
    if (served[rideIndex] >= SeatsFor(rideIndex)) return;
    served[rideIndex]++;
    Boardings++;
  }

  /// <summary>Removes a waiting guest that left the queue without boarding.</summary>
  public void OnAbandoned(int rideIndex) {
    if (rideIndex < 0 || rideIndex >= park.Rides.Count) return;
    EnsureRide(rideIndex);
    waitingGuests[rideIndex] = Math.Max(0, waitingGuests[rideIndex] - 1);
  }

  // Rides can be built after this system starts; its per-ride state grows to match.
  private void EnsureRide(int rideIndex) {
    if (rideIndex < nextDispatch.Length) return;
    var size = Math.Max(rideIndex + 1, park.Rides.Count);
    Array.Resize(ref nextDispatch, size);
    Array.Resize(ref served, size);
    Array.Resize(ref waitingGuests, size);
  }

  private void Advance(int rideIndex) {
    // A closed ride dispatches nothing; its train waits until it opens again.
    if (IsClosed(rideIndex)) return;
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
