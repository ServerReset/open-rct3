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
public sealed class ParkHud(Func<string> headline, Func<string> detail, Action? hire = null,
  Action? fire = null, Func<string>? staff = null, Action? hireMechanic = null,
  Action? fireMechanic = null) : IWindow {
  /// <summary>Raised with the window position and size whenever the layout moves; hosts use it for diagnostics.</summary>
  public static Action<Vector2, Vector2>? LayoutChanged;
  /// <summary>Raised with each button's label and rect; hosts use it to aim taps.</summary>
  public static Action<string, Vector2, Vector2>? ButtonRect;

  private Vector2 lastPos = new(float.NaN, float.NaN);
  private Vector2 lastSize = new(float.NaN, float.NaN);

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
    if (staff != null) ImGui.Text(staff());
    if (hire != null && ImGui.Button("Hire handyman")) hire();
    if (hire != null) ButtonRect?.Invoke("Hire", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (hire != null && fire != null) ImGui.SameLine();
    if (fire != null && ImGui.Button("Fire handyman")) fire();
    if (fire != null) ButtonRect?.Invoke("Fire", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (hireMechanic != null && ImGui.Button("Hire mechanic")) hireMechanic();
    if (hireMechanic != null) ButtonRect?.Invoke("HireMechanic", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (hireMechanic != null && fireMechanic != null) ImGui.SameLine();
    if (fireMechanic != null && ImGui.Button("Fire mechanic")) fireMechanic();
    if (fireMechanic != null) ButtonRect?.Invoke("FireMechanic", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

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
