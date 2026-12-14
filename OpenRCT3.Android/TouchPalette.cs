// Touch Palette
//
// The custom HUD is not drawn while the original Game is hosted, so this small
// ImGui window (added to the hosted scene) exposes the touch tools instead.

using Hexa.NET.ImGui;
using OpenCobra.GDK.GUI;
using System;
using System.Numerics;

namespace OpenRCT3.Android;

/// <summary>Selects the active touch tool for the hosted game.</summary>
public sealed class TouchPalette(Action<string, string?> onTool, IReadOnlyList<string>? symbols = null)
  : IWindow {
  /// <summary>The tools in display order; "Camera" is the plain look-around mode.</summary>
  public static readonly string[] Tools = ["Camera", "Path", "Ride", "Scenery"];

  /// <summary>The scenery symbol chosen in the picker.</summary>
  public string? SelectedSymbol { get; private set; }

  /// <summary>Raised with the window position and size whenever the layout moves; hosts use it for diagnostics.</summary>
  public static Action<Vector2, Vector2>? LayoutChanged;

  /// <summary>Raised for every button with its rectangle; hosts use it to aim touches.</summary>
  public static Action<string, Vector2, Vector2>? ButtonRect;

  private Vector2 lastPos = new(float.NaN, float.NaN);
  private Vector2 lastSize = new(float.NaN, float.NaN);

  public bool Open { get; private set; } = true;

  /// <summary>The selected tool.</summary>
  public string Tool { get; private set; } = Tools[0];

  public void Render() {
    if (!Open) return;
    var open = Open;
    var size = ImGui.GetIO().DisplaySize;
    ImGui.SetNextWindowPos(new Vector2(size.X - 400, 400), ImGuiCond.Once);
    ImGui.SetNextWindowSize(new Vector2(360, 0), ImGuiCond.Once);
    ImGui.Begin("Tools", ref open, ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse);

    // Report the on-screen rectangle once per position change so device tests can
    // target the buttons with exact coordinates.
    var pos = ImGui.GetWindowPos();
    var winSize = ImGui.GetWindowSize();
    // Size matters too: the first frame is short before the buttons lay out.
    if (pos != lastPos || winSize != lastSize) {
      lastPos = pos;
      lastSize = winSize;
      LayoutChanged?.Invoke(pos, winSize);
    }

    foreach (var tool in Tools) {
      var selected = Tool == tool;
      // Highlight the active tool; full-width rows are easy touch targets.
      if (selected) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.26f, 0.59f, 0.98f, 1f));
      if (ImGui.Button(tool, new Vector2(ImGui.GetContentRegionAvail().X, 64))) {
        Tool = tool;
        onTool(tool, null);
      }
      ButtonRect?.Invoke(tool, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
      if (selected) ImGui.PopStyleColor();
    }

    // The scenery tool needs a symbol; the park's own scenery is a known-good set.
    if (Tool == "Scenery" && symbols is { Count: > 0 }) {
      ImGui.BeginChild("symbols", new Vector2(0, 240));
      var row = 0;
      foreach (var symbol in symbols) {
        // Full-width buttons are reliable touch targets; a plain Selectable was not.
        if (ImGui.Button(symbol, new Vector2(ImGui.GetContentRegionAvail().X, 48))) {
          SelectedSymbol = symbol;
          onTool("Scenery", symbol);
        }
        // Only the first rows are logged; they are enough to aim a tap.
        if (row < 10) ButtonRect?.Invoke($"sym{row}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        row++;
      }
      ImGui.EndChild();
    }

    ImGui.End();
    if (open != Open) Open = open;
  }
}
