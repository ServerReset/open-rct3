// Scenario Editor
//
// Authors:
//   - Chance Snow <git@chancesnow.me>
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using Hexa.NET.ImGui;
using OpenCobra.GDK.GUI;
using OpenRCT3.Platforms;
using OpenRCT3.Simulation;
using System;
using System.IO;
using System.Numerics;

namespace OpenRCT3.Scenario;

public class Editor(Park? park = null) : IWindow {
  // Wide enough to fit the "Choose Objectives & Challenges" button's label.
  private const float ButtonWidth = 235;

  private Vector2 lastPos = new(float.NaN, float.NaN);
  private string? saveStatus;
  private bool financesOpen;
  private bool objectivesOpen;
  private bool setupOpen;

  /// <summary>Raised with the window position and size whenever the layout moves; hosts use it for diagnostics.</summary>
  public static Action<Vector2, Vector2>? LayoutChanged;
  /// <summary>Raised with each button's label and rect; hosts use it to aim taps.</summary>
  public static Action<string, Vector2, Vector2>? ButtonRect;

  /// <summary>Raised just before saving, so the host can copy live system state into the park.</summary>
  public static Action? BeforeSave;

  public bool Open { get; private set; } = true;

  public void Render() {
    if (!Open) return;

    var open = Open;
    ImGui.SetNextWindowSize(new Vector2(ButtonWidth + ImGui.GetStyle().WindowPadding.X * 2, 0), ImGuiCond.Once);
    ImGui.Begin("Scenario Editor", ref open, ImGuiWindowFlags.NoResize);

    // Report the on-screen rectangle once per position change so device tests can
    // target the widgets with exact coordinates.
    var pos = ImGui.GetWindowPos();
    if (pos != lastPos) {
      lastPos = pos;
      LayoutChanged?.Invoke(pos, ImGui.GetWindowSize());
    }

    // Row of icon buttons
    if (ImGui.Button("Save")) {
      // TODO: Save scenario
      BeforeSave?.Invoke();
      saveStatus = TrySave();
    }
    ButtonRect?.Invoke("Save", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    ImGui.SameLine();
    if (ImGui.Button("Quit")) {
      open = false;
      // TODO: Quit the game
    }
    ButtonRect?.Invoke("Quit", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (saveStatus != null) ImGui.Text(saveStatus);

    ImGui.Separator();

    // Column of labeled buttons
    if (ImGui.Button("Setup Park", new Vector2(ButtonWidth, 0))) {
      // TODO: Open park dialog
      setupOpen = true;
    }
    ButtonRect?.Invoke("SetupPark", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (ImGui.Button("Choose Finances", new Vector2(ButtonWidth, 0))) {
      // TODO: Open finances dialog
      financesOpen = true;
    }
    ButtonRect?.Invoke("Finances", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    if (ImGui.Button("Choose Objectives & Challenges", new Vector2(ButtonWidth, 0))) {
      // TODO: Open objectives dialog
      objectivesOpen = true;
    }
    ButtonRect?.Invoke("Objectives", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

    ImGui.End();
    if (open != Open) Open = open;

    if (setupOpen) {
      ImGui.Begin("Setup Park", ref setupOpen);
      if (park != null) {
        var name = park.ScenarioName ?? "";
        if (ImGui.InputText("Park name", ref name, 64)) park.SetName(name);
        var opening = park.OpeningTimeMinutes;
        if (ImGui.InputInt("Opening (minutes)", ref opening)) park.SetOpeningHours(opening, park.ClosingTimeMinutes);
        var closing = park.ClosingTimeMinutes;
        if (ImGui.InputInt("Closing (minutes)", ref closing)) park.SetOpeningHours(park.OpeningTimeMinutes, closing);
        var ideal = park.IdealGuests;
        if (ImGui.InputInt("Ideal guests", ref ideal)) park.SetIdealGuests(ideal);
      } else ImGui.Text("No park loaded");
      ImGui.End();
    }

    if (objectivesOpen) {
      ImGui.Begin("Objectives & Challenges", ref objectivesOpen);
      if (park == null) ImGui.Text("No park loaded");
      else if (park.Objectives.Count == 0) ImGui.Text("This park has no objectives.");
      else foreach (var objective in park.Objectives) {
        ImGui.Separator();
        ImGui.Text($"Objective - prize {objective.Prize}");
        foreach (var condition in objective.Conditions)
          ImGui.Text($"  {condition.Type}: {condition.Value} " +
            (condition.HeldMonths > 0 ? $"(held {condition.HeldMonths} months)" : ""));
      }
      ImGui.End();
    }

    if (financesOpen) {
      ImGui.Begin("Finances", ref financesOpen);
      if (park != null) {
        ImGui.Text($"Cash: {park.Cash:N0}    Loan: {park.Loan:N0}");
        var fee = (int)park.EntranceFee;
        if (ImGui.InputInt("Entrance fee", ref fee)) park.SetEntranceFee(Math.Max(0, fee));
      } else ImGui.Text("No park loaded");
      ImGui.End();
    }
  }

  // Writes the park to a timestamped DAT in the install's saves folder; returns a status line.
  private string TrySave() {
    if (park == null) return "No park to save";
    try {
      var folder = Path.Combine(AppConfig.Instance.InstallPath ?? ".", "saves");
      Directory.CreateDirectory(folder);
      var path = Path.Combine(folder, $"save-{DateTime.Now:yyyyMMdd-HHmmss}.dat");
      park.Save(path);
      return $"Saved {Path.GetFileName(path)}";
    } catch (Exception e) {
      return $"Save failed: {e.Message}";
    }
  }
}
