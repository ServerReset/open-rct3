// Guest Window
//
// The selected guest at a glance: where they are, what they head for, how long
// they have queued, what they think and what they carry. Fed by the ParkGuests
// snapshot; a map tap or the Prev/Next buttons pick who is shown.

using Hexa.NET.ImGui;
using OpenCobra.GDK.GUI;
using OpenRCT3.Simulation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace OpenRCT3.Android;

/// <summary>Per-guest inspector over the running guest simulation.</summary>
public sealed class GuestWindow(Func<IReadOnlyList<ParkGuest>> guests, Func<long> selected,
  Action<long> select, Func<int, string> rideName, Action<int, int>? focus = null) : IWindow {
  /// <summary>Raised with the window position and size whenever the layout moves; hosts use it for diagnostics.</summary>
  public static Action<Vector2, Vector2>? LayoutChanged;
  /// <summary>Raised with each button's label and rect; hosts use it to aim taps.</summary>
  public static Action<string, Vector2, Vector2>? ButtonRect;

  private Vector2 lastPos = new(float.NaN, float.NaN);
  private Vector2 lastSize = new(float.NaN, float.NaN);
  // The last guest shown, kept after they leave so the panel stays inspectable.
  private ParkGuest? lastShown;

  public bool Open { get; private set; } = true;

  public void Render() {
    if (!Open) return;
    var open = Open;
    ImGui.SetNextWindowPos(new Vector2(620, 300), ImGuiCond.Once);
    // Fixed width, auto height: y=0 every frame keeps the panel fitted to its content.
    ImGui.SetNextWindowSize(new Vector2(430, 0), ImGuiCond.Always);
    ImGui.Begin("Guest", ref open, ImGuiWindowFlags.NoCollapse);

    var list = guests();
    var id = selected();
    var index = list.ToList().FindIndex(guest => guest.Id == id);
    if (ImGui.Button("< Prev", new Vector2(120, 48)) && list.Count > 0) {
      select(list[index <= 0 ? list.Count - 1 : index - 1].Id);
    }
    ButtonRect?.Invoke("GuestPrev", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    ImGui.SameLine();
    if (ImGui.Button("Next >", new Vector2(120, 48)) && list.Count > 0) {
      select(list[index < 0 || index + 1 >= list.Count ? 0 : index + 1].Id);
    }
    ButtonRect?.Invoke("GuestNext", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

    var guest = index >= 0 ? list[index] : null;
    if (guest != null) lastShown = guest;
    // A guest who has left is still shown, so the panel does not vanish under the player.
    else if (lastShown is { } previous && previous.Id == id) guest = previous;
    if (guest == null) {
      ImGui.Text(list.Count == 0 ? "No guests in the park." : "Tap a guest or use Next.");
    } else {
      if (index < 0) ImGui.Text("(left the park)");
      ImGui.Separator();
      ImGui.Text($"Guest {guest.Id}   at {guest.TileX},{guest.TileY}   walked {guest.Walked} tiles");
      ImGui.Text($"Target: {(guest.TargetRide >= 0 ? rideName(guest.TargetRide) : "-")}");
      ImGui.Text($"Queue: {(guest.QueueRide >= 0 ? rideName(guest.QueueRide) : "-")} " +
        $"({guest.QueueMinutes:F0} min)");
      ImGui.Text($"On ride: {guest.OnRide:F0} min   Last ride: " +
        $"{(guest.LastRide >= 0 ? rideName(guest.LastRide) : "-")}   taken {guest.RidesTaken}");
      ImGui.Text($"Leaving: {(guest.Leaving ? "yes" : "no")}   Group: {guest.GroupId}");
      ImGui.Separator();
      ImGui.Text($"Thought: {(guest.Thought.Length > 0 ? guest.Thought : "-")}");
      ImGui.Text($"Mood {guest.Satisfaction:F0}   Wallet {guest.Wallet}   Spent {guest.Spent}");
      ImGui.Text($"Hunger {guest.Hunger:F0}   Thirst {guest.Thirst:F0}   " +
        $"Energy {guest.Energy:F0}   Nausea {guest.Nausea:F0}");
      ImGui.Text($"Umbrella: {(guest.Umbrella ? "yes" : "no")}   " +
        $"Nausea tolerance: {guest.NauseaTolerance}");
      if (focus != null && guest.TileX >= 0 && guest.TileY >= 0) {
        if (ImGui.Button("Focus", new Vector2(120, 48))) focus(guest.TileX, guest.TileY);
        ButtonRect?.Invoke("GuestFocus", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
      }
    }

    var pos = ImGui.GetWindowPos();
    var size = ImGui.GetWindowSize();
    if (pos != lastPos || size != lastSize) {
      lastPos = pos;
      lastSize = size;
      LayoutChanged?.Invoke(pos, size);
    }
    ImGui.End();
    if (open != Open) Open = open;
  }
}
