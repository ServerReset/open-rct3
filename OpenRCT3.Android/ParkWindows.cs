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
  Func<IReadOnlyList<ParkWindows.RideRow>> rides, Func<string[]> guests, Func<string[]> staff,
  Func<IReadOnlyList<ResearchRow>>? research = null, Action<int, int>? adjustPrice = null,
  Action? borrow = null, Action? repay = null, Action<int>? adjustFee = null,
  Func<IReadOnlyList<ShopRow>>? shops = null, Func<string[]>? marketing = null,
  Func<string[]>? awards = null, Func<string[]>? messages = null,
  Action<int>? launchAd = null, Action? stopAds = null,
  Func<int, bool>? rideClosed = null, Action<int>? toggleRide = null,
  Func<int, bool>? rideBroken = null, Action<int>? serviceRide = null,
  Func<string[]>? weather = null, Func<int, double>? adMinutes = null,
  Action<int>? cancelAd = null, Action<int, int>? adjustPriority = null,
  Func<(int Opening, int Closing)>? parkHours = null,
  Action<int>? adjustOpening = null, Action<int>? adjustClosing = null,
  Action<int, bool>? setVendor = null,
  Func<bool>? parkClosed = null, Action? togglePark = null,
  Func<int>? researchBudget = null, Action<int>? adjustResearchBudget = null,
  Func<IReadOnlyList<GuestRow>>? guestList = null, Action<long>? selectGuest = null,
  Func<long>? selectedGuest = null, Action<bool>? setAllRides = null,
  Action? clearMessages = null) : IWindow {
  /// <summary>One ride line with the ride it belongs to.</summary>
  /// <param name="Text">The line shown for the ride.</param>
  /// <param name="Index">Index into the park's ride list, or -1 when there are none.</param>
  /// <param name="Detail">Extra lines shown when the row is tapped open, or null when it has none.</param>
  public sealed record RideRow(string Text, int Index, IReadOnlyList<string>? Detail = null);
  /// <summary>The tab labels, in display order.</summary>
  public static readonly string[] Tabs =
    ["Park", "Finances", "Rides", "Guests", "Staff", "Research", "Shops", "Marketing", "Awards",
      "Messages", "Weather"];

  /// <summary>Raised with the window position and size whenever the layout moves; hosts use it for diagnostics.</summary>
  public static Action<Vector2, Vector2>? LayoutChanged;
  /// <summary>Raised with each button's label and rect; hosts use it to aim taps.</summary>
  public static Action<string, Vector2, Vector2>? ButtonRect;
  /// <summary>Raised with a tab's label when it is selected; hosts use it for diagnostics.</summary>
  public static Action<string>? TabSelected;

  private Vector2 lastPos = new(float.NaN, float.NaN);
  private Vector2 lastSize = new(float.NaN, float.NaN);
  private int selected;
  // The ride whose details are expanded in the rides page, or -1.
  private int selectedRide = -1;

  public bool Open { get; private set; } = true;

  /// <summary>The selected tab's index into <see cref="Tabs"/>.</summary>
  public int Selected => selected;

  public void Render() {
    if (!Open) return;
    var open = Open;
    ImGui.SetNextWindowPos(new Vector2(40, 300), ImGuiCond.Once);
    ImGui.SetNextWindowSize(new Vector2(560, 0), ImGuiCond.Once);
    ImGui.Begin("Park Info", ref open, ImGuiWindowFlags.NoCollapse);

    // Touch-sized tabs, one per page, wrapped to the window width.
    for (var i = 0; i < Tabs.Length; i++) {
      if (i > 0 && ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + 96 <
          ImGui.GetWindowPos().X + ImGui.GetWindowSize().X) ImGui.SameLine();
      var selectedTab = selected == i;
      if (selectedTab) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.26f, 0.59f, 0.98f, 1f));
      if (ImGui.Button(Tabs[i], new Vector2(96, 48))) {
        selected = i;
        TabSelected?.Invoke(Tabs[i]);
      }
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
    // The entrance fee is set where it is shown.
    if (selected == 1 && adjustFee != null) {
      if (ImGui.Button("Entrance -$", new Vector2(180, 48))) adjustFee(-100);
      ButtonRect?.Invoke("FeeDown", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
      ImGui.SameLine();
      if (ImGui.Button("Entrance +$", new Vector2(180, 48))) adjustFee(100);
      ButtonRect?.Invoke("FeeUp", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    // The rides page has per-ride price buttons; the other pages are plain lines.
    if (selected == 2) {
      ImGui.BeginChild("page", new Vector2(0, 420));
      // Bulk management: close the park's rides in one go, or open them again.
      if (setAllRides != null) {
        if (ImGui.Button("Open all", new Vector2(120, 44))) setAllRides(false);
        ButtonRect?.Invoke("OpenAllRides", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();
        if (ImGui.Button("Close all", new Vector2(120, 44))) setAllRides(true);
        ButtonRect?.Invoke("CloseAllRides", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.Separator();
      }
      foreach (var row in rides()) {
        // Buttons lead the row so their screen positions never shift with the text.
        if (adjustPrice != null) {
          if (ImGui.Button($"-$##{row.Index}")) adjustPrice(row.Index, -100);
          ButtonRect?.Invoke($"cheaper{row.Index}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
          ImGui.SameLine();
          if (ImGui.Button($"+$##{row.Index}")) adjustPrice(row.Index, 100);
          ButtonRect?.Invoke($"pricier{row.Index}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
          ImGui.SameLine();
        }
        // The row itself opens the ride's details.
        if (row.Index < 0 || row.Detail == null) {
          ImGui.Text(row.Text);
          continue;
        }
        if (ImGui.Selectable(row.Text, selectedRide == row.Index))
          selectedRide = selectedRide == row.Index ? -1 : row.Index;
        ButtonRect?.Invoke($"ride{row.Index}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (selectedRide != row.Index) continue;
        foreach (var line in row.Detail) ImGui.Text(line);
        // The ride window's open/close switch.
        if (toggleRide != null) {
          var closed = rideClosed?.Invoke(row.Index) ?? false;
          if (ImGui.Button(closed ? "Open ride" : "Close ride", new Vector2(160, 48)))
            toggleRide(row.Index);
          ButtonRect?.Invoke(closed ? $"openRide{row.Index}" : $"closeRide{row.Index}",
            ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }
        // Calls a mechanic to the ride: repairs it when broken, else inspects it.
        if (serviceRide != null) {
          if (toggleRide != null) ImGui.SameLine();
          var broken = rideBroken?.Invoke(row.Index) ?? false;
          if (ImGui.Button(broken ? "Repair now" : "Inspect now", new Vector2(160, 48)))
            serviceRide(row.Index);
          ButtonRect?.Invoke(broken ? $"repairRide{row.Index}" : $"inspectRide{row.Index}",
            ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }
      }
      ImGui.EndChild();
    } else if (selected == 5 && research != null) {
      // Research management: the monthly budget, then each category's priority.
      if (adjustResearchBudget != null) {
        ImGui.Text($"Monthly budget {researchBudget?.Invoke() ?? 0:N0}");
        ImGui.SameLine(260);
        if (ImGui.Button("-1k##rb", new Vector2(80, 40))) adjustResearchBudget(-1000);
        ButtonRect?.Invoke("BudgetDown", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();
        if (ImGui.Button("+1k##rb", new Vector2(80, 40))) adjustResearchBudget(1000);
        ButtonRect?.Invoke("BudgetUp", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.Separator();
      }
      ImGui.BeginChild("page", new Vector2(0, 420));
      foreach (var row in research()) {
        if (adjustPriority != null && row.Index >= 0) {
          if (ImGui.Button($"-##p{row.Index}", new Vector2(48, 40))) adjustPriority(row.Index, -1);
          ButtonRect?.Invoke($"prioDown{row.Index}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
          ImGui.SameLine();
          if (ImGui.Button($"+##p{row.Index}", new Vector2(48, 40))) adjustPriority(row.Index, 1);
          ButtonRect?.Invoke($"prioUp{row.Index}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
          ImGui.SameLine();
        }
        ImGui.Text(row.Text);
      }
      ImGui.EndChild();
    } else if (selected == 6 && shops != null) {
      // The shops page staffs each stall from its row.
      ImGui.BeginChild("page", new Vector2(0, 420));
      foreach (var row in shops()) {
        if (setVendor != null && row.RideIndex >= 0) {
          if (ImGui.Button(row.HasVendor ? $"Fire##v{row.RideIndex}" : $"Hire##v{row.RideIndex}",
              new Vector2(90, 40))) setVendor(row.RideIndex, !row.HasVendor);
          ButtonRect?.Invoke(row.HasVendor ? $"fireVendor{row.RideIndex}" : $"hireVendor{row.RideIndex}",
            ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
          ImGui.SameLine();
        }
        ImGui.Text(row.Text);
      }
      ImGui.EndChild();
    } else {
      // The marketing page runs and stops its campaigns from here, one channel per row.
      if (selected == 7) {
        var channels = new[] { "Radio", "Boards", "TV", "Paper" };
        for (var i = 0; i < channels.Length; i++) {
          var minutes = adMinutes?.Invoke(i) ?? 0;
          ImGui.Text(channels[i]);
          ImGui.SameLine(140);
          if (minutes > 0) {
            if (cancelAd != null && ImGui.Button($"Cancel##{i}", new Vector2(120, 48))) cancelAd(i);
            if (cancelAd != null) ButtonRect?.Invoke($"CancelAd{i}",
              ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
          } else {
            if (launchAd != null && ImGui.Button($"Launch##{i}", new Vector2(120, 48))) launchAd(i);
            if (launchAd != null) ButtonRect?.Invoke($"LaunchAd{i}",
              ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
          }
          ImGui.SameLine();
          ImGui.Text($"{minutes:F0} min");
        }
        if (stopAds != null && ImGui.Button("Stop ads", new Vector2(120, 48))) stopAds();
        if (stopAds != null) ButtonRect?.Invoke("StopAds", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.Separator();
      }
      // The weather page also owns the park's opening hours, since they close the gates.
      if (selected == 10 && parkHours != null) {
        var (opening, closing) = parkHours();
        var rows = new (string Label, int Value, string Up, string Down, Action<int>? Adjust)[] {
          ("Opening", opening, "OpenUp", "OpenDown", adjustOpening),
          ("Closing", closing, "CloseUp", "CloseDown", adjustClosing)
        };
        foreach (var (label, value, up, down, adjust) in rows) {
          ImGui.Text($"{label} {value} min");
          ImGui.SameLine(180);
          if (adjust != null && ImGui.Button($"-30##{down}", new Vector2(80, 40))) adjust(-30);
          if (adjust != null) ButtonRect?.Invoke(down, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
          ImGui.SameLine();
          if (adjust != null && ImGui.Button($"+30##{up}", new Vector2(80, 40))) adjust(30);
          if (adjust != null) ButtonRect?.Invoke(up, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }
        // The gates can also be shut by hand, whatever the hours say.
        if (togglePark != null) {
          var closed = parkClosed?.Invoke() ?? false;
          if (ImGui.Button(closed ? "Open park" : "Close park", new Vector2(160, 48))) togglePark();
          ButtonRect?.Invoke(closed ? "OpenPark" : "ClosePark",
            ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }
        ImGui.Separator();
      }
      // The messages page can clear the live console.
      if (selected == 9 && clearMessages != null) {
        if (ImGui.Button("Clear messages", new Vector2(160, 44))) clearMessages();
        ButtonRect?.Invoke("ClearMessages", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.Separator();
      }
      var lines = selected switch {
        0 => park(),
        1 => finances(),
        3 => guests(),
        4 => staff(),
        5 => research?.Invoke() is { } rows
          ? rows.Select(row => row.Text).ToArray() : [],
        6 => shops?.Invoke() is { } shopRows
          ? shopRows.Select(row => row.Text).ToArray() : [],
        7 => marketing?.Invoke() ?? [],
        8 => awards?.Invoke() ?? [],
        9 => messages?.Invoke() ?? [],
        10 => weather?.Invoke() ?? [],
        _ => []
      };
      // Long lists scroll instead of stretching the window off the screen.
      ImGui.BeginChild("page", new Vector2(0, 420));
      // The guests page leads with a short list of the unhappiest guests to pick from.
      if (selected == 3 && guestList != null) {
        var current = selectedGuest?.Invoke() ?? -1;
        foreach (var row in guestList()) {
          if (ImGui.Selectable(row.Text, current == row.Id)) selectGuest?.Invoke(row.Id);
          ButtonRect?.Invoke($"guest{row.Id}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }
        ImGui.Separator();
      }
      foreach (var line in lines) ImGui.Text(line);
      ImGui.EndChild();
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

/// <summary>One research line with the category it belongs to.</summary>
/// <param name="Text">The line shown for the category.</param>
/// <param name="Index">Index into the park's research category list, or -1 for a summary line.</param>
public sealed record ResearchRow(string Text, int Index);

/// <summary>One stall line with the ride it belongs to.</summary>
/// <param name="Text">The line shown for the stall.</param>
/// <param name="RideIndex">Index into the park's ride list, or -1 for a summary line.</param>
/// <param name="HasVendor">Whether a vendor is assigned to the stall.</param>
public sealed record ShopRow(string Text, int RideIndex, bool HasVendor);

/// <summary>One guest line in the guest list.</summary>
/// <param name="Id">The guest's id, matching the live guest snapshot.</param>
/// <param name="Text">The line shown for the guest.</param>
public sealed record GuestRow(long Id, string Text);
