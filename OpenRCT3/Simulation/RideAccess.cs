// Ride Access
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.
namespace OpenRCT3.Simulation;

/// <summary>What a guest who reached a ride can do there.</summary>
public enum RideAccess {
  /// <summary>Take the ride now.</summary>
  Board,
  /// <summary>Join, or stay in, the ride's queue.</summary>
  Wait,
  /// <summary>The queue is full; look for another ride.</summary>
  GiveUp
}
