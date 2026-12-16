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
public sealed class StaffWindow(Func<IReadOnlyList<StaffMember>> staff,
  Func<string[]> summary,
  Action<string, int, int, int>? setPatrol = null,
  Action<string, int>? fireStaff = null,
  Action<string>? hireStaff = null,
  Action<int, int>? focus = null) : IWindow {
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

    // Hiring goes through the same window as firing: one button per service.
    if (hireStaff != null) {
      var hires = new (string Label, string Service)[] {
        ("Hire handyman", "Park"), ("Hire guard", "Security"),
        ("Hire entertainer", "Entertainers"), ("Hire mechanic", "Mechanics")
      };
      for (var i = 0; i < hires.Length; i++) {
        if (i % 2 == 1) ImGui.SameLine();
        if (ImGui.Button(hires[i].Label, new Vector2(200, 40))) hireStaff(hires[i].Service);
        ButtonRect?.Invoke($"Hire{hires[i].Service}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
      }
    }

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
      // Patrols belong to handymen, guards and entertainers; vendors and mechanics roam.
      if (setPatrol != null && member.Index >= 0 && member.X >= 0 && member.Service != "Mechanics") {
        if (ImGui.Button("Patrol here", new Vector2(160, 48)))
          setPatrol(member.Service, member.Index, member.X, member.Y);
        ButtonRect?.Invoke("PatrolHere", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();
        if (ImGui.Button("Clear patrol", new Vector2(160, 48)))
          setPatrol(member.Service, member.Index, -1, -1);
        ButtonRect?.Invoke("ClearPatrol", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
      }
      if (fireStaff != null && member.Index >= 0) {
        if (ImGui.Button("Fire", new Vector2(120, 48))) fireStaff(member.Service, member.Index);
        ButtonRect?.Invoke("FireStaff", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
      }
      if (focus != null && member.X >= 0) {
        if (ImGui.Button("Focus", new Vector2(120, 48))) focus(member.X, member.Y);
        ButtonRect?.Invoke("StaffFocus", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
      }
    }

    ImGui.Separator();
    foreach (var line in summary()) ImGui.TextWrapped(line);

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
