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
public sealed class TouchPalette(Action<string> onTool) : IWindow {
  /// <summary>The tools in display order; "Camera" is the plain look-around mode.</summary>
  public static readonly string[] Tools = ["Camera", "Path"];

  public bool Open { get; private set; } = true;

  /// <summary>The selected tool.</summary>
  public string Tool { get; private set; } = Tools[0];

  public void Render() {
    if (!Open) return;
    var open = Open;
    var size = ImGui.GetIO().DisplaySize;
    ImGui.SetNextWindowPos(new Vector2(24, size.Y - 140), ImGuiCond.Once);
    ImGui.SetNextWindowSize(new Vector2(320, 0), ImGuiCond.Once);
    ImGui.Begin("Tools", ref open, ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse);
    foreach (var tool in Tools) {
      if (ImGui.RadioButton(tool, Tool == tool)) {
        Tool = tool;
        onTool(tool);
      }
      ImGui.SameLine();
    }
    ImGui.End();
    if (open != Open) Open = open;
  }
}
