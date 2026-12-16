// Staff Window
//
// One staff member at a time: role, where they stand, their patrol area and
// wage, plus the park's payroll totals. Fed by the ParkStaff snapshot; the
// Prev/Next buttons pick who is shown.

using Hexa.NET.ImGui;
using OpenCobra.GDK.GUI;
using OpenRCT3.Simulation;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenRCT3.Android;

/// <summary>Per-staff inspector over the running staff simulation.</summary>
public sealed class StaffWindow(Func<IReadOnlyList<ParkStaff.StaffMember>> staff,
  Func<string[]> summary) : IWindow {
  /// <summary>Raised with the window position and size whenever the layout moves; hosts use it for diagnostics.</summary>
  public static Action<Vector2, Vector2>? LayoutChanged;
  /// <summary>Raised with each button's label and rect; hosts use it to aim taps.</summary>
  public static Action<string, Vector2, Vector2>? ButtonRect;

  private Vector2 lastPos = new(float.NaN, float.NaN);
  private Vector2 lastSize = new(float.NaN, float.NaN);
  private int selected = -1;

  public bool Open { get; private set; } = true;

  public void Render() {
    if (!Open) return;
    var open = Open;
    ImGui.SetNextWindowPos(new Vector2(1080, 300), ImGuiCond.Once);
    // Fixed width, auto height: y=0 every frame keeps the panel fitted to its content.
    ImGui.SetNextWindowSize(new Vector2(430, 0), ImGuiCond.Always);
    ImGui.Begin("Staff", ref open, ImGuiWindowFlags.NoCollapse);

    var list = staff();
    if (selected >= list.Count) selected = list.Count - 1;
    if (ImGui.Button("< Prev", new Vector2(120, 48))) {
      selected = selected <= 0 ? list.Count - 1 : selected - 1;
    }
    ButtonRect?.Invoke("StaffPrev", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    ImGui.SameLine();
    if (ImGui.Button("Next >", new Vector2(120, 48))) {
      selected = selected + 1 >= list.Count ? 0 : selected + 1;
    }
    ButtonRect?.Invoke("StaffNext", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

    if (selected < 0 || selected >= list.Count) {
      ImGui.Text(list.Count == 0 ? "No staff employed." : "Use Next to pick a staff member.");
    } else {
      var member = list[selected];
      ImGui.Separator();
      ImGui.Text($"#{selected} {member.Role}   at " +
        $"{(member.X >= 0 ? $"{member.X},{member.Y}" : "-")}");
      ImGui.Text($"Patrol: {(member.PatrolX >= 0 ? $"{member.PatrolX},{member.PatrolY}" : "none")}   " +
        $"Wage: {member.WagePerMonth:N0}/month");
      if (member.RideIndex >= 0) ImGui.Text($"Works stall {member.RideIndex}");
    }

    ImGui.Separator();
    foreach (var line in summary()) ImGui.Text(line);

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
