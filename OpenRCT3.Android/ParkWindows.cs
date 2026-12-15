// Park Windows
//
// Game-facing information windows for the hosted game: one tabbed panel over the
// live simulation (park, finances, rides, guests, staff). The original desktop UI
// is not available on the Android head, so this surfaces the same state as
// touch-sized ImGui tabs.

using Hexa.NET.ImGui;
using OpenCobra.GDK.GUI;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenRCT3.Android;

/// <summary>Tabbed park information panel over the running simulation.</summary>
public sealed class ParkWindows(Func<string[]> park, Func<string[]> finances,
  Func<string[]> rides, Func<string[]> guests, Func<string[]> staff,
  Action? borrow = null, Action? repay = null) : IWindow {
  /// <summary>The tab labels, in display order.</summary>
  public static readonly string[] Tabs = ["Park", "Finances", "Rides", "Guests", "Staff"];

  /// <summary>Raised with the window position and size whenever the layout moves; hosts use it for diagnostics.</summary>
  public static Action<Vector2, Vector2>? LayoutChanged;
  /// <summary>Raised with each button's label and rect; hosts use it to aim taps.</summary>
  public static Action<string, Vector2, Vector2>? ButtonRect;

  private Vector2 lastPos = new(float.NaN, float.NaN);
  private Vector2 lastSize = new(float.NaN, float.NaN);
  private int selected;

  public bool Open { get; private set; } = true;

  /// <summary>The selected tab's index into <see cref="Tabs"/>.</summary>
  public int Selected => selected;

  public void Render() {
    if (!Open) return;
    var open = Open;
    ImGui.SetNextWindowPos(new Vector2(40, 300), ImGuiCond.Once);
    ImGui.SetNextWindowSize(new Vector2(560, 0), ImGuiCond.Once);
    ImGui.Begin("Park Info", ref open, ImGuiWindowFlags.NoCollapse);

    // Touch-sized tabs, one per page.
    for (var i = 0; i < Tabs.Length; i++) {
      if (i > 0) ImGui.SameLine();
      var selectedTab = selected == i;
      if (selectedTab) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.26f, 0.59f, 0.98f, 1f));
      if (ImGui.Button(Tabs[i], new Vector2(96, 48))) selected = i;
      if (selectedTab) ImGui.PopStyleColor();
      ButtonRect?.Invoke(Tabs[i], ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }
    ImGui.Separator();

    // Loan actions live with the finances they change.
    if (selected == 1 && (borrow != null || repay != null)) {
      if (borrow != null && ImGui.Button("Borrow $1k", new Vector2(180, 48))) borrow();
      if (borrow != null) ButtonRect?.Invoke("Borrow", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
      if (borrow != null && repay != null) ImGui.SameLine();
      if (repay != null && ImGui.Button("Repay $1k", new Vector2(180, 48))) repay();
      if (repay != null) ButtonRect?.Invoke("Repay", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    var lines = selected switch {
      0 => park(),
      1 => finances(),
      2 => rides(),
      3 => guests(),
      _ => staff()
    };
    // Long lists scroll instead of stretching the window off the screen.
    ImGui.BeginChild("page", new Vector2(0, 420));
    foreach (var line in lines) ImGui.Text(line);
    ImGui.EndChild();

    var pos = ImGui.GetWindowPos();
    var windowSize = ImGui.GetWindowSize();
    if (pos != lastPos || windowSize != lastSize) {
      lastPos = pos;
      lastSize = windowSize;
      LayoutChanged?.Invoke(pos, windowSize);
    }
    ImGui.End();
    if (open != Open) Open = open;
  }
}
