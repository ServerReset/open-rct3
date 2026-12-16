// Park HUD
//
// The hosted game's status at a glance: date, money, rating and the guest
// population, drawn as an ImGui window in the hosted scene.

using Hexa.NET.ImGui;
using OpenCobra.GDK.GUI;
using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenRCT3.Android;

/// <summary>On-screen park status for the hosted game.</summary>
public sealed class ParkHud(Func<string> headline, Func<string> detail, Action? hire = null,
  Action? fire = null, Action? hireMechanic = null, Action? fireMechanic = null,
  Func<string>? staff = null, Action? hireGuard = null, Action? fireGuard = null,
  Action? hireEntertainer = null, Action? fireEntertainer = null,
  Action? hireVendor = null, Action? fireVendor = null,
  IReadOnlyList<ParkHud.AdButton>? ads = null, Action? stopAds = null,
  Action? savePark = null, Action? loadSave = null,
  Func<double>? speed = null, Action<double>? setSpeed = null) : IWindow {
  /// <summary>One advertising button: its label and what a tap does.</summary>
  /// <param name="Label">Button text, also the name logged with its rect.</param>
  /// <param name="Launch">Starts the campaign when the button is pressed.</param>
  public sealed record AdButton(string Label, Action Launch);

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
    // Time controls: pause and the speed multipliers, the active one highlighted.
    if (setSpeed != null) {
      var current = speed?.Invoke() ?? 1;
      var choices = new (string Label, double Value)[] {
        ("Pause", 0), ("1x", 1), ("2x", 2), ("4x", 4)
      };
      for (var i = 0; i < choices.Length; i++) {
        if (i > 0) ImGui.SameLine();
        var (label, value) = choices[i];
        var active = Math.Abs(current - value) < 0.01;
        if (active) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.26f, 0.59f, 0.98f, 1f));
        if (ImGui.Button(label, new Vector2(84, 48))) setSpeed(value);
        if (active) ImGui.PopStyleColor();
        ButtonRect?.Invoke($"Time{label}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
      }
    }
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
    if (hireGuard != null && ImGui.Button("Hire guard")) hireGuard();
    if (hireGuard != null) ButtonRect?.Invoke("HireGuard", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (hireGuard != null && fireGuard != null) ImGui.SameLine();
    if (fireGuard != null && ImGui.Button("Fire guard")) fireGuard();
    if (fireGuard != null) ButtonRect?.Invoke("FireGuard", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (hireEntertainer != null && ImGui.Button("Hire entertainer")) hireEntertainer();
    if (hireEntertainer != null) ButtonRect?.Invoke("HireEntertainer", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (hireEntertainer != null && fireEntertainer != null) ImGui.SameLine();
    if (fireEntertainer != null && ImGui.Button("Fire entertainer")) fireEntertainer();
    if (fireEntertainer != null) ButtonRect?.Invoke("FireEntertainer", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (hireVendor != null && ImGui.Button("Hire vendor")) hireVendor();
    if (hireVendor != null) ButtonRect?.Invoke("HireVendor", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (hireVendor != null && fireVendor != null) ImGui.SameLine();
    if (fireVendor != null && ImGui.Button("Fire vendor")) fireVendor();
    if (fireVendor != null) ButtonRect?.Invoke("FireVendor", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    // Advertising: three channels per row, then the rest beside Stop ads.
    if (ads != null) {
      for (var i = 0; i < ads.Count; i++) {
        if (ImGui.Button(ads[i].Label)) ads[i].Launch();
        ButtonRect?.Invoke(ads[i].Label, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (i % 3 != 2 && i + 1 < ads.Count) ImGui.SameLine();
      }
    }
    if (stopAds != null) {
      if (ads is { Count: > 0 }) ImGui.SameLine();
      if (ImGui.Button("Stop ads")) stopAds();
      ButtonRect?.Invoke("StopAds", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }
    if (savePark != null && ImGui.Button("Save park")) savePark();
    if (savePark != null) ButtonRect?.Invoke("SavePark", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (savePark != null && loadSave != null) ImGui.SameLine();
    if (loadSave != null && ImGui.Button("Load save")) loadSave();
    if (loadSave != null) ButtonRect?.Invoke("LoadSave", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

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
