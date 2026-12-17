// Park Message
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

namespace OpenRCT3.Simulation;

/// <summary>
/// One message console entry, from the park file's ObjectMessageConsoleEntry.
/// </summary>
/// <param name="Time">In-game time the message was posted, as the file stores it.</param>
/// <param name="Text">
/// The message text. The archive stores a localization key (e.g.
/// <c>RideFixedMessage:txt</c>) rather than the words, so that is what is kept.
/// </param>
/// <param name="ObjectId">Archive id of the object the message is about, or 0.</param>
/// <param name="Panel">The console panel the message belongs to.</param>
public sealed record ParkMessage(double Time, string Text, ulong ObjectId = 0, int Panel = 0);

/// <summary>
/// The running park's message log: event lines stamped with the clock, newest kept.
/// Message text is written in plain words since the archive's localization table
/// is not available to look keys up.
/// </summary>
public sealed class ParkMessages(ParkClock clock) {
  /// <summary>How many recent messages are kept.</summary>
  public const int MaxKept = 50;

  private readonly List<ParkMessage> recent = [];
  /// <summary>Messages kept so far, oldest first.</summary>
  public IReadOnlyList<ParkMessage> Recent => recent;
  /// <summary>Messages posted since the park loaded.</summary>
  public long Posted { get; private set; }

  /// <summary>Adds a message stamped with the current in-game time of day.</summary>
  public void Post(string text) {
    Posted++;
    recent.Add(new ParkMessage(clock.Now.TimeOfDay.TotalMinutes, text));
    if (recent.Count > MaxKept) recent.RemoveAt(0);
  }

  /// <summary>Drops the kept messages; the posted total stays for the record.</summary>
  /// <returns>How many messages were dropped.</returns>
  public int Clear() {
    var count = recent.Count;
    recent.Clear();
    return count;
  }
}
