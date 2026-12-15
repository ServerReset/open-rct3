// Park Shop Item
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

namespace OpenRCT3.Simulation;

/// <summary>
/// One item a stall sells, from the park file's ShopItemInstance.
/// </summary>
/// <param name="RideIndex">Index into <see cref="Park.Rides"/> of the stall selling it.</param>
/// <param name="Price">What the item costs, in game units.</param>
/// <param name="TotalSold">How many the stall had sold when the park was saved.</param>
public sealed record ParkShopItem(int RideIndex, int Price, int TotalSold = 0);
