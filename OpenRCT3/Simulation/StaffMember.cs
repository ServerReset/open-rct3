// Staff Member
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

namespace OpenRCT3.Simulation;

/// <summary>One staff member as the inspector sees them.</summary>
/// <param name="Role">What the member does, e.g. <c>Handyman</c>, <c>Vendor</c> or <c>Mechanic</c>.</param>
/// <param name="X">Tile column, or -1 when the role has no position of its own.</param>
/// <param name="Y">Tile row, or -1.</param>
/// <param name="PatrolX">Patrol tile column, or -1 when no patrol is assigned.</param>
/// <param name="PatrolY">Patrol tile row, or -1.</param>
/// <param name="WagePerMonth">Monthly wage of the role, in game units.</param>
/// <param name="RideIndex">Attraction the member works, for vendors; else -1.</param>
/// <param name="Service">The staff system the member belongs to, e.g. <c>Security</c>.</param>
/// <param name="Index">Index of the member inside that system's list, or -1.</param>
public sealed record StaffMember(string Role, int X = -1, int Y = -1, int PatrolX = -1,
  int PatrolY = -1, int WagePerMonth = 0, int RideIndex = -1, string Service = "", int Index = -1);
