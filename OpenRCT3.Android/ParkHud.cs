// Park HUD
//
// The hosted game's status at a glance: date, money, rating and the guest
// population, drawn as an ImGui window in the hosted scene.

using Hexa.NET.ImGui;
using OpenCobra.GDK.GUI;
using System;
using System.Numerics;

namespace OpenRCT3.Android;

/// <summary>On-screen park status for the hosted game.</summary>
public sealed class ParkHud(Func<string> headline, Func<string> detail) : IWindow {
  /// <summary>Raised with the window position and size whenever the layout moves; hosts use it for diagnostics.</summary>
  public static Action<Vector2, Vector2>? LayoutChanged;

  private Vector2 lastPos = new(float.NaN, float.NaN);

  public bool Open { get; private set; } = true;

  public void Render() {
    if (!Open) return;
    var open = Open;
    var size = ImGui.GetIO().DisplaySize;
    ImGui.SetNextWindowPos(new Vector2(size.X - 470, 24), ImGuiCond.Once);
    ImGui.SetNextWindowSize(new Vector2(440, 0), ImGuiCond.Once);
    ImGui.Begin("Park", ref open, ImGuiWindowFlags.NoCollapse);

    ImGui.Text(headline());
    ImGui.Text(detail());

    var pos = ImGui.GetWindowPos();
    if (pos != lastPos) {
      lastPos = pos;
      LayoutChanged?.Invoke(pos, ImGui.GetWindowSize());
    }
    ImGui.End();
    if (open != Open) Open = open;
  }
}
