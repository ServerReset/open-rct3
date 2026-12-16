// Map Window
//
// Top-down plan of the loaded park: path tiles, ride footprints and the gates,
// drawn from the simulation data. Tapping the map moves the camera there.

using Hexa.NET.ImGui;
using OpenCobra.GDK.GUI;
using OpenRCT3.Simulation;
using System;
using System.Numerics;

namespace OpenRCT3.Android;

/// <summary>Top-down park map with tap-to-look.</summary>
public sealed class MapWindow(Func<Park?> park, Action<int, int>? focus = null) : IWindow {
  /// <summary>Raised with the window position and size whenever the layout moves; hosts use it for diagnostics.</summary>
  public static Action<Vector2, Vector2>? LayoutChanged;

  private const float Extent = 380;
  private Vector2 lastPos = new(float.NaN, float.NaN);
  private Vector2 lastSize = new(float.NaN, float.NaN);

  public bool Open { get; private set; } = true;

  public void Render() {
    if (!Open) return;
    var open = Open;
    ImGui.SetNextWindowPos(new Vector2(620, 820), ImGuiCond.Once);
    // Fixed width, auto height: y=0 every frame keeps the panel fitted to its content.
    ImGui.SetNextWindowSize(new Vector2(430, 0), ImGuiCond.Always);
    ImGui.Begin("Map", ref open, ImGuiWindowFlags.NoCollapse);

    var target = park();
    if (target == null) {
      ImGui.Text("No park loaded.");
    } else {
      // Fit every path and ride tile in the square.
      var minX = int.MaxValue;
      var minY = int.MaxValue;
      var maxX = int.MinValue;
      var maxY = int.MinValue;
      void Include(int column, int row) {
        minX = Math.Min(minX, column);
        minY = Math.Min(minY, row);
        maxX = Math.Max(maxX, column);
        maxY = Math.Max(maxY, row);
      }
      foreach (var (column, row) in target.Paths.Keys) Include(column, row);
      foreach (var ride in target.Rides)
        if (ride.Column >= 0) Include(ride.Column, ride.Row);
      if (minX > maxX) {
        minX = 0; minY = 0; maxX = 1; maxY = 1;
      }
      var span = Math.Max(maxX - minX + 1, maxY - minY + 1);
      var scale = Extent / span;

      var origin = ImGui.GetCursorScreenPos();
      var size = new Vector2(Extent, Extent);
      ImGui.InvisibleButton("##map", size);
      if (ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) {
        var mouse = ImGui.GetIO().MousePos - origin;
        focus?.Invoke(minX + (int)(mouse.X / scale), minY + (int)(mouse.Y / scale));
      }
      var draw = ImGui.GetWindowDrawList();
      draw.AddRectFilled(origin, origin + size, 0xFF101010);
      foreach (var (column, row) in target.Paths.Keys)
        draw.AddRectFilled(
          new Vector2(origin.X + (column - minX) * scale, origin.Y + (row - minY) * scale),
          new Vector2(origin.X + (column - minX + 1) * scale, origin.Y + (row - minY + 1) * scale),
          0xFF606060);
      foreach (var ride in target.Rides) {
        if (ride.Column < 0) continue;
        var color = ride.Kind == "stall" ? 0xFF00FFFFu
          : ride.Kind == "coaster" ? 0xFF0000FFu : 0xFF00FF00u;
        var min = new Vector2(origin.X + (ride.Column - minX) * scale,
          origin.Y + (ride.Row - minY) * scale);
        draw.AddRectFilled(min, min + new Vector2(Math.Max(2, scale), Math.Max(2, scale)), color);
      }
      ImGui.Text($"paths {target.Paths.Count} rides {target.Rides.Count} scale {scale:F1} px/tile");
      ImGui.Text("Tap the map to look there.");
    }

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
