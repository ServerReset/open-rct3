using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Android.App;
using Activity = Android.App.Activity;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using DryIoc;
using OpenCobra.GDK;
using OpenCobra.GDK.Game;
using OpenCobra.GDK.GUI;
using Hexa.NET.ImGui;
using OpenCobra.GDK.Materials;
using OpenCobra.GDK.Meshes;
using OpenCobra.GDK.Platform;
using OpenCobra.GDK.Rendering;
using OpenCobra.OVL;
using OpenCobra.OVL.Files;
using Silk.NET.Core.Contexts;
using Silk.NET.OpenGL;
using GdkTexture = OpenCobra.GDK.Materials.Texture;
using Mesh = OpenCobra.GDK.Meshes.Mesh;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace OpenRCT3.Android;

[Activity(Label = "OpenRCT3", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
  ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize,
  Theme = "@android:style/Theme.Material.NoActionBar")]
public class MainActivity : Activity, ISurfaceHolderCallback {
  private SurfaceView? view;
  private TextView? overlay;
  private AndroidGLSurface? gl;
  private AndroidGraphicsSurface? gdkSurface;
  private AndroidWindow? gdkWindow;
  private Renderer? renderer;
  private Controller? gui;
  private OpenRCT3.Simulation.World? world;
  private string? rct3Install;
  private SceneryAssetIndex? assetIndex;
  private OpenRCT3.Simulation.ParkClock? parkClock;
  private OpenRCT3.Simulation.ParkEconomy? parkEconomy;
  private OpenRCT3.Simulation.ParkGuests? parkGuests;
  private OpenRCT3.Simulation.ParkRides? parkRides;
  private OpenRCT3.Simulation.ParkRating? parkRating;
  private OpenRCT3.Simulation.ParkLitter? parkLitter;
  private OpenRCT3.Simulation.ParkStaff? parkStaff;
  private OpenRCT3.Simulation.ParkShops? parkShops;
  private OpenRCT3.Simulation.ParkMechanics? parkMechanics;
  private OpenRCT3.Simulation.ParkSecurity? parkSecurity;
  private OpenRCT3.Simulation.ParkEntertainers? parkEntertainers;
  private OpenRCT3.Simulation.RideQueue? rideQueue;
  private OpenRCT3.Simulation.ParkWeather? parkWeather;
  private OpenRCT3.Simulation.ParkMarketing? parkMarketing;
  private OpenRCT3.Simulation.ParkGoals? parkGoals;
  private OpenRCT3.Simulation.ParkAwards? parkAwards;
  private OpenRCT3.Simulation.ParkInspector? parkInspector;
  private OpenRCT3.Simulation.ParkResearch? parkResearch;
  private OpenRCT3.Simulation.ParkMessages? parkMessages;
  private OpenRCT3.Simulation.ParkAnimals? parkAnimals;
  private OpenCobra.GDK.Game.GameLoop? gameLoop;
  private OpenRCT3.Simulation.RideCars? rideCars;
  private readonly Dictionary<ulong, Model> carMarkers = [];
  private int selectedRide = -1;
  private FolderPicker? folderPicker;
  private GameHost? gameHost;
  // Hosted ImGui window rectangles (min x/y, max x/y), used to tell taps on the
  // UI from taps on the park. WantCaptureMouse is a frame behind at tap time.
  private Vector4? editorRect;
  private Vector4? hudRect;
  private readonly Dictionary<string, string> hudButtonRects = [];
  private Vector4? paletteRect;
  private Vector4? parkInfoRect;
  private Vector4? guestWindowRect;
  private Vector4? staffWindowRect;
  private Scene? scene;
  private Stopwatch? clock;
  private long lastMs;
  private int frames;
  private Handler? loop;
  private float touchX, touchY;
  private EditText? textInput;
  private bool keyboardShown;
  private bool imeClearing;

  protected override void OnCreate(Bundle? savedInstanceState) {
    base.OnCreate(savedInstanceState);
    folderPicker = new FolderPicker(this);

    overlay = new TextView(this) { TextSize = 14 };
    overlay.SetTextColor(Color.White);
    view = new SurfaceView(this);
    view.Holder!.AddCallback(this);

    var root = new FrameLayout(this);
    root.AddView(view, new FrameLayout.LayoutParams(
      FrameLayout.LayoutParams.MatchParent, FrameLayout.LayoutParams.MatchParent));
    root.AddView(overlay, new FrameLayout.LayoutParams(
      FrameLayout.LayoutParams.WrapContent, FrameLayout.LayoutParams.WrapContent));
    // A hidden field takes the soft keyboard's text and forwards it to ImGui,
    // which has no text input of its own on Android.
    textInput = new EditText(this) {
      Visibility = ViewStates.Visible,
      Alpha = 0f,
      Focusable = true,
      FocusableInTouchMode = true,
      ImeOptions = ImeAction.Done
    };
    var lastText = string.Empty;
    textInput.TextChanged += (_, e) => {
      if (imeClearing) return;
      var after = e.Text?.ToString() ?? string.Empty;
      // The field is kept empty, so anything longer than last time is new text
      // and anything shorter is a deletion.
      if (after.Length > lastText.Length) gui?.InputCharacters(after.Substring(lastText.Length));
      else for (var i = after.Length; i < lastText.Length; i++) {
        gui?.KeyDown(Hexa.NET.ImGui.ImGuiKey.Backspace);
        gui?.KeyUp(Hexa.NET.ImGui.ImGuiKey.Backspace);
      }
      lastText = after;
      imeClearing = true;
      textInput.Text = string.Empty;
      lastText = string.Empty;
      imeClearing = false;
    };
    textInput.EditorAction += (_, e) => {
      if (e.ActionId != ImeAction.Done) return;
      gui?.KeyDown(Hexa.NET.ImGui.ImGuiKey.Enter);
      gui?.KeyUp(Hexa.NET.ImGui.ImGuiKey.Enter);
      e.Handled = true;
    };
    root.AddView(textInput, new FrameLayout.LayoutParams(1, 1));
    SetContentView(root);

    var summary = DescribeOvl();
    overlay.Text = summary;
    global::Android.Util.Log.Info("OpenRCT3", summary.Replace('\n', ' '));
  }

  // Runs the OVL + texture decode pipeline on the packaged fixture.
  private string DescribeOvl() {
    try {
      var target = System.IO.Path.Combine(CacheDir!.AbsolutePath, "SkyBeam.common.ovl");
      using (var input = Assets!.Open("SkyBeam.common.ovl"))
      using (var output = File.Create(target))
        input.CopyTo(output);

      using var ovl = Ovl.Load(target);
      var textures = Textures.Extract(ovl);
      foreach (var tex in textures) tex.Dispose();

      return $"OpenCobra on Android\n{ovl.Count} resources parsed\n" +
             $"{textures.Count} textures decoded";
    } catch (Exception e) {
      return $"OVL parse failed:\n{e.Message}";
    }
  }

  public void SurfaceCreated(ISurfaceHolder holder) {
    // A re-created surface gets a fresh EGL context: stop the previous loop so it
    // cannot draw stale GL objects into the new context.
    loop?.RemoveCallbacksAndMessages(null);
    loop = null;
    try {
      gl = new AndroidGLSurface(holder.Surface!);
      var glApi = gl.GL;
      glApi.ClearColor(0.10f, 0.16f, 0.24f, 1f);
      glApi.Clear(ClearBufferMask.ColorBufferBit);
      gl.SwapBuffers();
      var info = $"GLES{gl.ClientVersion} surface {gl.Width}x{gl.Height} ({gl.AspectRatio:F2}:1)";
      overlay!.Text += "\n" + info;
      global::Android.Util.Log.Info("OpenRCT3", info);
      gdkSurface = new AndroidGraphicsSurface(gl);
      gdkWindow = new AndroidWindow(gl, Resources!.DisplayMetrics!.Density);
      gdkWindow.Start();
      global::Android.Util.Log.Info("OpenRCT3",
        $"GDK window: initialized={gdkWindow.IsInitialized} " +
        $"size={gdkWindow.Size.X}x{gdkWindow.Size.Y} api={gdkWindow.API} " +
        $"contextCurrent={gdkWindow.GLContext.IsCurrent}");
      global::Android.Util.Log.Info("OpenRCT3",
        $"GDK surface: valid={gdkSurface.IsValid} " +
        $"{gdkSurface.FrameBufferSize.Width}x{gdkSurface.FrameBufferSize.Height} " +
        $"aspect={gdkSurface.AspectRatio:F2} api={gdkSurface.Settings.API}");
      // A fresh surface restarts the host, and the hosted game is the only loop while it runs.
      gameHost?.Dispose();
      gameHost = null;
      try {
        StartOriginalGame();
        global::Android.Util.Log.Info("OpenRCT3", "hosting the original game (custom loop disabled)");
      } catch (Exception e) {
        global::Android.Util.Log.Error("OpenRCT3", "Original game failed, falling back to custom renderer: " + e);
        global::Android.Util.Log.Error("OpenRCT3", e.ToString());
        gameHost = null;
        try {
          StartGdkRenderer();
          StartFrameLoop();
        } catch (Exception inner) {
          global::Android.Util.Log.Error("OpenRCT3", "GDK renderer setup failed, using gradient: " + inner);
          renderer?.Dispose();
          renderer = null;
          scene?.Dispose();
          scene = null;
          gl.InitQuad();
          StartFrameLoop();
        }
      }
    } catch (Exception e) {
      overlay!.Text += $"\nGL failed: {e.Message}";
      global::Android.Util.Log.Error("OpenRCT3", "GL failed: " + e);
    }
  }

  // Hosts the original OpenRCT3.Game: register the platform services the game
  // resolves, then run its loop on its own thread.
  private void StartOriginalGame() {
    if (gl == null || gdkWindow == null || gdkSurface == null)
      throw new InvalidOperationException("No graphics surface");

    // GDK is thread-affine to this thread; the game loop runs elsewhere.
    SynchronizationContext.SetSynchronizationContext(
      new AndroidSynchronizationContext(new Handler(Looper.MainLooper!)));

    IGame.IoC.RegisterInstance(gl.GL, IfAlreadyRegistered.Replace);
    IGame.IoC.RegisterInstance<OpenCobra.GDK.Platform.IWindow>(gdkWindow, IfAlreadyRegistered.Replace);
    IGame.IoC.RegisterInstance<IGraphicsSurface>(gdkSurface, IfAlreadyRegistered.Replace);
    var glContext = new AndroidGLContext(gl);
    IGame.IoC.RegisterInstance<IGLContext>(glContext, IfAlreadyRegistered.Replace);
    var input = gdkWindow.CreateInput(gdkWindow);
    IGame.IoC.RegisterInstance(input, IfAlreadyRegistered.Replace);
    gui = new Controller(input);
    IGame.IoC.RegisterInstance(gui, IfAlreadyRegistered.Replace);
    // A quick tap is latched across the frame boundary; advance it each frame the GUI renders.
    Controller.FrameStarting = () => gdkWindow?.Mouse.Tick();

    // The game needs an RCT3 install path; the staged archive tree is one.
    var install = System.IO.Path.Combine(FilesDir!.AbsolutePath, "rct3");
    var external = System.IO.Path.Combine(GetExternalFilesDir(null)?.AbsolutePath ?? install, "rct3");
    if (!Directory.Exists(System.IO.Path.Combine(install, "terrain")) &&
        Directory.Exists(System.IO.Path.Combine(external, "terrain")))
      install = external;
    rct3Install = install;
    // Prefer a staged scenario/save file over the procedural default.
    var parkFile = Directory.Exists(install) ? ChooseParkFile(install) : null;
    OpenRCT3.Platforms.AppConfig.Initialize(new() { InstallPath = install, ParkFile = parkFile });

    // The game resolves its renderer from IoC; the EGL-backed one swaps frames
    // at the end of each render through the GL context. The GUI controller draws
    // the scene's windows (Scenario Editor) during the render.
    renderer = new Renderer(gl.GL, glContext, gui) { FramebufferSize = new(gl.Width, gl.Height) };
    renderer.Initialize();
    IGame.IoC.RegisterInstance<IRenderer>(renderer, IfAlreadyRegistered.Replace);

    // The EGL context is OpenGL ES: the built-in materials must compile ES shaders.
    OpenCobra.GDK.Materials.Material.UseGlslEs = true;

    // Route the shared diagnostics to logcat: NLog has no target on Android.
    var uiFrames = 0;
    OpenCobra.GDK.GUI.Controller.Rendered = (lists, vertices) => {
      if (uiFrames++ % 120 == 0)
        global::Android.Util.Log.Info("OpenRCT3", $"imgui {lists} lists, {vertices} vertices");
      // Show the soft keyboard while an ImGui text field has focus.
      var wantText = ImGui.GetIO().WantTextInput;
      if (wantText == keyboardShown) return;
      keyboardShown = wantText;
      var imm = GetSystemService("input_method") as InputMethodManager;
      if (wantText) {
        textInput?.RequestFocus();
        if (imm != null && textInput != null)
          textInput.Post(() => imm.ShowSoftInput(textInput, ShowFlags.Implicit));
      } else {
        if (imm != null && textInput != null)
          imm.HideSoftInputFromWindow(textInput.WindowToken, HideSoftInputFlags.None);
        textInput?.ClearFocus();
      }
      global::Android.Util.Log.Info("OpenRCT3",
        wantText ? "soft keyboard shown" : "soft keyboard hidden");
    };
    OpenCobra.GDK.GUI.Controller.MouseMoved = pos => {
      global::Android.Util.Log.Info("OpenRCT3",
        $"im mouse move {pos} io now {ImGui.GetIO().MousePos}");
    };
    OpenRCT3.Scenario.Editor.LayoutChanged = (pos, size) => {
      editorRect = new Vector4(pos.X, pos.Y, pos.X + size.X, pos.Y + size.Y);
      global::Android.Util.Log.Info("OpenRCT3", $"Scenario Editor at {pos.X},{pos.Y} size {size.X},{size.Y}");
    };
    var editorRects = new Dictionary<string, string>();
    OpenRCT3.Scenario.Editor.ButtonRect = (label, min, max) => {
      var rect = $"{min.X},{min.Y},{max.X},{max.Y}";
      if (editorRects.TryGetValue(label, out var old) && old == rect) return;
      editorRects[label] = rect;
      global::Android.Util.Log.Info("OpenRCT3",
        $"Editor button {label} center {(min.X + max.X) / 2},{(min.Y + max.Y) / 2}");
    };
    OpenRCT3.Scenario.Editor.BeforeSave = CopyLiveStateToPark;

    gameHost = new GameHost();
    // Frame closer than the desktop default (1.8x the diagonal): on a tablet the
    // park should fill the screen, and 1.3x keeps every corner inside the frustum.
    if (gameHost.Game.World.Park is { } framed) {
      var bounds = framed.BuildableBounds;
      var center = new Vector3(
        (bounds.Min.X + bounds.Max.X) / 2f, (bounds.Min.Y + bounds.Max.Y) / 2f, 0f);
      var diagonal = Vector2.Distance(bounds.Min, bounds.Max);
      gameHost.Game.Scene.Camera.Frame(center, diagonal * 1.3f);
      global::Android.Util.Log.Info("OpenRCT3",
        $"camera framed on park at {center} distance {diagonal * 1.3f:F0}");
    }
    // The custom HUD's tools are not drawn while hosting; the palette exposes them.
    TouchPalette.LayoutChanged = (pos, size) => {
      paletteRect = new Vector4(pos.X, pos.Y, pos.X + size.X, pos.Y + size.Y);
      global::Android.Util.Log.Info("OpenRCT3", $"Tools palette at {pos.X},{pos.Y} size {size.X},{size.Y}");
    };
    var paletteRects = new Dictionary<string, string>();
    TouchPalette.ButtonRect = (label, min, max) => {
      var rect = $"{min.X},{min.Y},{max.X},{max.Y}";
      if (paletteRects.TryGetValue(label, out var old) && old == rect) return;
      paletteRects[label] = rect;
      global::Android.Util.Log.Info("OpenRCT3",
        $"palette button {label} center {(min.X + max.X) / 2},{(min.Y + max.Y) / 2}");
    };
    var scenerySymbols = gameHost.Game.World.Park?.Scenery
      .Select(item => item.Symbol)
      .Where(symbol => symbol.Length > 0)
      .Distinct().OrderBy(symbol => symbol).Take(80).ToList() ?? [];
    gameHost.Game.Scene.Windows.Add(new TouchPalette((tool, symbol) => {
      pathTool = tool == "Path";
      rideTool = tool == "Ride";
      bulldozeTool = tool == "Bulldoze";
      sceneryTool = tool == "Scenery";
      patrolTool = tool == "Patrol";
      if (symbol != null) {
        sceneryToolSymbol = symbol;
        global::Android.Util.Log.Info("OpenRCT3", $"scenery symbol: {symbol}");
      }
    }, scenerySymbols));
    ParkHud.LayoutChanged = (pos, size) => {
      hudRect = new Vector4(pos.X, pos.Y, pos.X + size.X, pos.Y + size.Y);
      global::Android.Util.Log.Info("OpenRCT3", $"Park HUD at {pos.X},{pos.Y} size {size.X},{size.Y}");
    };
    ParkHud.ButtonRect = (label, min, max) => {
      var rect = $"{min.X},{min.Y},{max.X},{max.Y}";
      if (hudButtonRects.TryGetValue(label, out var old) && old == rect) return;
      hudButtonRects[label] = rect;
      global::Android.Util.Log.Info("OpenRCT3",
        $"HUD button {label} center {(min.X + max.X) / 2},{(min.Y + max.Y) / 2}");
    };
    var parkWindowRects = new Dictionary<string, string>();
    ParkWindows.ButtonRect = (label, min, max) => {
      var rect = $"{min.X},{min.Y},{max.X},{max.Y}";
      if (parkWindowRects.TryGetValue(label, out var old) && old == rect) return;
      parkWindowRects[label] = rect;
      global::Android.Util.Log.Info("OpenRCT3",
        $"Park Info button {label} center {(min.X + max.X) / 2},{(min.Y + max.Y) / 2}");
    };
    ParkWindows.TabSelected = label =>
      global::Android.Util.Log.Info("OpenRCT3", $"Park Info tab {label}");
    gameHost.Game.Scene.Windows.Add(new ParkHud(
      () => $"{gameHost?.Game.World.Park?.ScenarioName ?? "Park"}   {parkClock?.Now:MMM d HH:mm}   " +
        $"${(parkEconomy?.CashDollars ?? 0):N0}   Rating {(parkRating?.Rating ?? 0):F0}",
      () => $"Guests {parkGuests?.Count ?? 0}   Riders {parkRides?.Riders ?? 0}   " +
        $"Broken {BrokenRideCount()}   Unhappy {parkGuests?.UnhappyDepartures ?? 0}   " +
        $"Broke {parkGuests?.BrokeDepartures ?? 0}",
      () => { parkStaff?.Hire(); },
      () => { parkStaff?.Fire(); },
      () => { parkMechanics?.Hire(); },
      () => { parkMechanics?.Fire(); },
      () => $"Handymen {parkStaff?.Handymen ?? 0}   Vendors {parkStaff?.Vendors ?? 0}   Litter {parkLitter?.Total ?? 0}   " +
        $"Mechanics {parkMechanics?.Mechanics ?? 0}   Repairs {parkMechanics?.Repaired ?? 0}   " +
        $"Inspections {parkMechanics?.Inspections ?? 0}   " +
        $"Ads {parkMarketing?.Active ?? 0} x{(parkMarketing?.ArrivalFactor ?? 1):F2}   " +
        $"Guards {parkSecurity?.Guards ?? 0} Vandals {parkGuests?.Vandalisms ?? 0}   " +
        $"Entertainers {parkEntertainers?.Entertainers ?? 0} Cheered {parkGuests?.EntertainedMinutes ?? 0:F0}   " +
        $"Awards {parkAwards?.Held.Count ?? 0}   " +
        $"Goals {parkGoals?.Completed.Count ?? 0}/{gameHost?.Game.World.Park?.Objectives.Count ?? 0}",
      () => { parkSecurity?.Hire(); },
      () => { parkSecurity?.Fire(); },
      () => { parkEntertainers?.Hire(); },
      () => { parkEntertainers?.Fire(); },
      () => {
        // Staff the first stall without a vendor.
        var target = gameHost?.Game.World.Park;
        if (target == null || parkStaff == null) return;
        var stall = -1;
        for (var i = 0; i < target.Rides.Count; i++)
          if (target.Rides[i].Kind == "stall" && !parkStaff.HasVendor(i)) { stall = i; break; }
        var hired = stall >= 0 && parkStaff.HireVendor(stall);
        global::Android.Util.Log.Info("OpenRCT3",
          $"hire vendor: {(hired ? $"ok stall {stall}" : "refused")} vendors {parkStaff.Vendors}");
      },
      () => {
        var target = gameHost?.Game.World.Park;
        if (target == null || parkStaff == null) return;
        var stall = target.VendorStalls.LastOrDefault(-1);
        var fired = stall >= 0 && parkStaff.FireVendor(stall);
        global::Android.Util.Log.Info("OpenRCT3",
          $"fire vendor: {(fired ? $"ok stall {stall}" : "refused")} vendors {parkStaff.Vendors}");
      },
      [
        new ParkHud.AdButton("Ad radio",
          () => { parkMarketing?.Launch(OpenRCT3.Simulation.ParkMarketing.Channel.ParkRadio); }),
        new ParkHud.AdButton("Ad boards",
          () => { parkMarketing?.Launch(OpenRCT3.Simulation.ParkMarketing.Channel.Billboard); }),
        new ParkHud.AdButton("Ad TV",
          () => { parkMarketing?.Launch(OpenRCT3.Simulation.ParkMarketing.Channel.TvSpot); }),
        new ParkHud.AdButton("Ad paper",
          () => { parkMarketing?.Launch(OpenRCT3.Simulation.ParkMarketing.Channel.Newspaper); })
      ],
      () => { parkMarketing?.CancelAll(); },
      SavePark, LoadSave,
      () => parkClock?.Speed ?? 1,
      speed => {
        if (parkClock == null) return;
        parkClock.Speed = speed;
        global::Android.Util.Log.Info("OpenRCT3",
          $"time speed {speed}x at {parkClock.Now:MMM d HH:mm}");
      }));
    // The hosted Game's own loop drives the simulation: register the systems on
    // its world before it starts.
    StartSimulation(gameHost.Game.World);
    AttachRideCarMarkers(gameHost.Game.Scene);
    // Real scenery shapes when the asset index resolves them, markers otherwise.
    if (LoadSceneryModel(gameHost.Game.Scene, gameHost.Game.World) == 0)
      AttachSceneryMarkers(gameHost.Game.Scene);
    AttachRideMarkers(gameHost.Game.Scene);
    AttachGuestMarkers(gameHost.Game.Scene);
    AttachStaffMarkers(gameHost.Game.Scene);
    AttachAnimalMarkers(gameHost.Game.Scene);
    AttachParkGeometry(gameHost.Game.Scene, gameHost.Game.World);

    // Game-facing information windows over the live simulation.
    ParkWindows.LayoutChanged = (pos, size) =>
      parkInfoRect = new Vector4(pos.X, pos.Y, pos.X + size.X, pos.Y + size.Y);
    gameHost.Game.Scene.Windows.Add(new ParkWindows(
      () => [
        $"Park: {gameHost?.Game.World.Park?.ScenarioName ?? "Park"}",
        $"Time: {parkClock?.Now:MMM d HH:mm}   Weather: {parkWeather?.Weather}",
        $"Rating: {parkRating?.Rating ?? 0:F0}   Value: {gameHost?.Game.World.Park?.Value ?? 0:N0}",
        $"Guests: {parkGuests?.Count ?? 0}   Cash: ${(parkEconomy?.CashDollars ?? 0):N0}",
        $"Awards: {string.Join(", ", parkAwards?.Held ?? [])}",
        $"Inspector: {parkInspector?.Report}",
        $"Messages: {gameHost?.Game.World.Park?.Messages.Count ?? 0} in file, {parkMessages?.Posted ?? 0} new" +
          (parkMessages?.Recent.Count > 0 ? $"   last: {parkMessages.Recent[^1].Text}" : ""),
        .. GoalLines()
      ],
      () => [
        $"Cash: ${(parkEconomy?.CashDollars ?? 0):N0}   " +
          $"Loan: ${((parkEconomy?.Loan ?? 0) / (double)OpenRCT3.Simulation.ParkEconomy.UnitsPerDollar):N0}",
        $"Entrance fee: ${((gameHost?.Game.World.Park?.EntranceFee ?? 0) / (double)OpenRCT3.Simulation.ParkEconomy.UnitsPerDollar):N0}",
        $"Entrance income: {parkGuests?.EntranceIncome ?? 0:N0}   Ride income: {parkRides?.Income ?? 0:N0}",
        $"Guest spending: {parkGuests?.GuestSpending ?? 0:N0}",
        $"Wages: staff {parkStaff?.Wages ?? 0:N0} mechanics {parkMechanics?.Wages ?? 0:N0} " +
          $"guards {parkSecurity?.Wages ?? 0:N0} entertainers {parkEntertainers?.Wages ?? 0:N0}",
        $"Marketing: {parkMarketing?.Spent ?? 0:N0}   Fines: {parkInspector?.Fines ?? 0:N0}"
      ],
      () => {
        var target = gameHost?.Game.World.Park;
        if (target == null || target.Rides.Count == 0)
          return [new ParkWindows.RideRow("No rides.", -1)];
        var rows = new List<ParkWindows.RideRow> {
          new($"{target.Rides.Count} rides", -1)
        };
        for (var i = 0; i < target.Rides.Count; i++) {
          var ride = target.Rides[i];
          var stats = parkRides?.StatsFor(i) ?? (Riders: 0L, Income: 0L);
          rows.Add(new ParkWindows.RideRow(
            $"{ride.Name} ({ride.Kind}) ${target.PriceFor(i) / (double)OpenRCT3.Simulation.ParkEconomy.UnitsPerDollar:F2}  " +
            $"riders {stats.Riders}  income {stats.Income}  wait {rideQueue?.WaitMinutes(i) ?? 0:F0}m  " +
            $"{(rideQueue?.RidersPerHour(i) ?? 0):F0}/h  " +
            $"exc {ride.Excitement:F1} int {ride.Intensity:F1} naus {ride.Nausea:F1}  " +
            $"cost {ride.RunningCost}  down {(parkRides?.DownTimePercent(i) ?? 0):F0}%  " +
            $"{(parkRides?.IsBroken(i) ?? false ? "BROKEN " : "")}{(ride.UnderCover ? "indoor" : "")}", i,
            [
              $"  type {ride.Type}  cars {ride.CarsPerTrain}x{ride.Trains}  popularity {ride.Popularity}  " +
                $"value {ride.AssessmentValue:F0}",
              $"  state {RideStateLabel(ride.ArchiveState)}  station {ride.StationEntrance} -> {ride.StationExit}  " +
                $"queue {rideQueue?.WaitingFor(i) ?? 0}/{rideQueue?.QueueCapacity(i) ?? 0}"
            ]));
        }
        return [.. rows];
      },
      () => [
        $"Guests: {parkGuests?.Count ?? 0}   Arrivals: {parkGuests?.Arrivals ?? 0}   " +
          $"Departures: {parkGuests?.Departures ?? 0}",
        $"Unhappy left: {parkGuests?.UnhappyDepartures ?? 0}   Broke left: {parkGuests?.BrokeDepartures ?? 0}",
        $"Average stay: {parkGuests?.AverageStay ?? 0:F0} min   Average spent: {parkGuests?.AverageSpent ?? 0:N0}",
        $"In queue lines: {parkGuests?.InQueueLines ?? 0}   Waiting: {rideQueue?.Waiting ?? 0}",
        $"Umbrellas: {parkGuests?.UmbrellasSold ?? 0} sold, {parkGuests?.UmbrellaHolders ?? 0} carried",
        $"Vandalism: {parkGuests?.Vandalisms ?? 0} of {parkGuests?.VandalAttempts ?? 0} attempts",
        $"Entertained: {parkGuests?.EntertainedMinutes ?? 0:F0} guest-minutes",
        ThoughtsLine(),
        GuestDetailLine(),
        $"Leaving: {parkGuests?.Leaving ?? 0}   Entrances: {gameHost?.Game.World.Park?.Entrances.Count ?? 0}"
      ],
      () => [
        $"Handymen: {parkStaff?.Handymen ?? 0}   Mechanics: {parkMechanics?.Mechanics ?? 0}   " +
          $"Vendors: {parkStaff?.Vendors ?? 0}",
        $"Guards: {parkSecurity?.Guards ?? 0}   Entertainers: {parkEntertainers?.Entertainers ?? 0}",
        $"Patrol areas: {(parkStaff?.Patrols ?? 0) + (parkSecurity?.Patrols ?? 0) + (parkEntertainers?.Patrols ?? 0)}",
        $"Repairs: {parkMechanics?.Repaired ?? 0}   Inspections: {parkMechanics?.Inspections ?? 0}",
        $"Guests turned away: {rideQueue?.TurnedAway ?? 0}   Weather closures: {rideQueue?.ClosedForWeather ?? 0}",
        $"Stock left: {parkShops?.TotalStock ?? 0}   Restocked: {parkShops?.Restocked ?? 0}"
      ],
      () => {
        var target = gameHost?.Game.World.Park;
        if (target == null || target.ResearchCategories.Count == 0)
          return [new ResearchRow("No research loaded.", -1)];
        var rows = new List<ResearchRow> {
          new($"Monthly budget: ${target.ResearchMonthlyBudget:N0}   " +
            $"Priorities: {string.Join(",", target.ResearchPriorities)}", -1),
          new($"Spent: {parkResearch?.Spent ?? 0:N0}   Levels gained: {parkResearch?.LevelsGained ?? 0}   " +
            $"Items invented: {parkResearch?.Invented ?? 0}", -1)
        };
        var indexed = target.ResearchCategories.Select((category, index) => (category, index))
          .OrderByDescending(pair => pair.category.Level);
        foreach (var (category, index) in indexed)
          rows.Add(new ResearchRow(
            $"{category.Name}  Lv {category.Level}  ${category.Budget:N0}/${category.DevelopCost:N0}  " +
              $"prio {parkResearch?.PriorityOf(index) ?? 0}" +
              (category.Available ? "" : "  unavailable") + (category.Invented ? "  invented" : ""),
            index));
        return rows;
      },
      (index, delta) => {
        var target = gameHost?.Game.World.Park;
        if (target == null || index < 0 || index >= target.Rides.Count) return;
        target.AdjustPrice(index, delta);
        global::Android.Util.Log.Info("OpenRCT3",
          $"ride {target.Rides[index].Name} price {target.PriceFor(index)}");
      },
      () => {
        var taken = parkEconomy?.TakeLoan(100000) ?? false;
        global::Android.Util.Log.Info("OpenRCT3",
          $"borrow $1k: {(taken ? "ok" : "refused")} loan {parkEconomy?.Loan ?? 0}");
      },
      () => {
        var paid = parkEconomy?.RepayLoan(100000) ?? false;
        global::Android.Util.Log.Info("OpenRCT3",
          $"repay $1k: {(paid ? "ok" : "refused")} loan {parkEconomy?.Loan ?? 0}");
      },
      delta => {
        var target = gameHost?.Game.World.Park;
        if (target == null) return;
        target.SetEntranceFee(Math.Max(0, target.EntranceFee + delta));
        global::Android.Util.Log.Info("OpenRCT3", $"entrance fee {target.EntranceFee}");
      },
      () => {
        var target = gameHost?.Game.World.Park;
        if (target == null) return [new ShopRow("No park loaded.", -1, false)];
        var stalls = Enumerable.Range(0, target.Rides.Count)
          .Where(i => target.Rides[i].Kind == "stall").ToList();
        var rows = new List<ShopRow> {
          new($"Stalls: {stalls.Count}   Stock: {parkShops?.TotalStock ?? 0}   " +
            $"Sold: {parkShops?.Sold ?? 0}   Restocked: {parkShops?.Restocked ?? 0}", -1, false)
        };
        foreach (var i in stalls) {
          var ride = target.Rides[i];
          rows.Add(new ShopRow($"{ride.Name}  " +
            $"${target.PriceFor(i) / (double)OpenRCT3.Simulation.ParkEconomy.UnitsPerDollar:F2}  " +
            $"stock {parkShops?.StockOf(i) ?? 0}  " +
            $"vendor {(parkStaff?.HasVendor(i) ?? false ? "yes" : "none")}",
            i, parkStaff?.HasVendor(i) ?? false));
        }
        return rows;
      },
      () => [
        $"Campaigns: {parkMarketing?.Active ?? 0}   Arrival boost: x{(parkMarketing?.ArrivalFactor ?? 1):F2}",
        $"Spent: {parkMarketing?.Spent ?? 0:N0}   Launched: {parkMarketing?.Launches ?? 0}   " +
          $"Finished: {parkMarketing?.Finished ?? 0}",
        $"Radio: {parkMarketing?.Remaining(OpenRCT3.Simulation.ParkMarketing.Channel.ParkRadio) ?? 0:F0} min   " +
          $"Boards: {parkMarketing?.Remaining(OpenRCT3.Simulation.ParkMarketing.Channel.Billboard) ?? 0:F0} min",
        $"TV: {parkMarketing?.Remaining(OpenRCT3.Simulation.ParkMarketing.Channel.TvSpot) ?? 0:F0} min   " +
          $"Paper: {parkMarketing?.Remaining(OpenRCT3.Simulation.ParkMarketing.Channel.Newspaper) ?? 0:F0} min"
      ],
      () => {
        var lines = new List<string> {
          $"Held: {parkAwards?.Held.Count ?? 0}   Gained: {parkAwards?.Gained ?? 0}   " +
            $"Lost: {parkAwards?.Lost ?? 0}"
        };
        if (parkAwards is { Held.Count: > 0 }) lines.AddRange(parkAwards.Held.Select(award => $"* {award}"));
        else lines.Add("No awards held.");
        lines.Add("");
        lines.Add("Conditions:");
        lines.Add($"  Thrilling Park: average excitement >= {OpenRCT3.Simulation.ParkAwards.ThrillExcitement:F0}");
        lines.Add($"  Cleanest Park: litter <= guests x {OpenRCT3.Simulation.ParkAwards.LitterPerGuest:F0}");
        lines.Add($"  Popular Park: {OpenRCT3.Simulation.ParkAwards.PopularGuests} guests or more");
        lines.Add($"  Park of the Month: rating >= {OpenRCT3.Simulation.ParkAwards.MonthlyRating:F0}");
        return [.. lines];
      },
      () => {
        var saved = gameHost?.Game.World.Park?.Messages ?? [];
        var live = parkMessages?.Recent ?? [];
        var lines = new List<string> {
          $"In file: {saved.Count}   Posted: {parkMessages?.Posted ?? 0}"
        };
        foreach (var message in saved.TakeLast(12)) lines.Add($"file {message.Time:F0}  {message.Text}");
        foreach (var message in live.TakeLast(12)) lines.Add($"live {message.Time:F0}  {message.Text}");
        return [.. lines];
      },
      channel => {
        var launched = parkMarketing?.Launch(
          (OpenRCT3.Simulation.ParkMarketing.Channel)channel) ?? false;
        global::Android.Util.Log.Info("OpenRCT3",
          $"launch ad {channel}: {(launched ? "ok" : "refused")} active {parkMarketing?.Active ?? 0}");
      },
      () => {
        var stopped = parkMarketing?.CancelAll() ?? 0;
        global::Android.Util.Log.Info("OpenRCT3", $"stop ads: {stopped} stopped");
      },
      i => rideQueue?.IsClosed(i) ?? false,
      i => {
        if (rideQueue == null) return;
        var closed = !rideQueue.IsClosed(i);
        rideQueue.SetClosed(i, closed);
        global::Android.Util.Log.Info("OpenRCT3", $"ride {i} {(closed ? "closed" : "opened")}");
      },
      i => parkRides?.IsBroken(i) ?? false,
      i => {
        var serviced = parkMechanics?.ServiceNow(i) ?? false;
        global::Android.Util.Log.Info("OpenRCT3",
          $"service ride {i}: {(serviced ? "ok" : "no mechanic")} " +
          $"repaired {parkMechanics?.Repaired ?? 0} inspected {parkMechanics?.Inspections ?? 0}");
      },
      () => {
        var state = gameHost?.Game.World.Park?.Weather;
        return [
          $"Weather: {parkWeather?.Weather}   Temperature: {parkWeather?.Temperature ?? 0}   " +
            $"Arrival factor: x{(parkWeather?.ArrivalFactor ?? 1):F2}",
          $"Rides shut by storms: {(parkWeather?.ClosesRides ?? false ? "yes" : "no")}   " +
            $"Changes: {parkWeather?.Changes ?? 0}",
          $"Archive: type {state?.Type ?? 0} forecast {state?.ForecastType ?? 0}   " +
            $"wind {state?.WindSpeed ?? 0:F1}   climate {state?.Climate ?? 0}",
          $"Forecast temperature: {state?.ForecastTemperature ?? 0}"
        ];
      },
      channel => parkMarketing?.Remaining((OpenRCT3.Simulation.ParkMarketing.Channel)channel) ?? 0,
      channel => {
        var cancelled = parkMarketing?.Cancel(
          (OpenRCT3.Simulation.ParkMarketing.Channel)channel) ?? false;
        global::Android.Util.Log.Info("OpenRCT3",
          $"cancel ad {channel}: {(cancelled ? "ok" : "idle")} active {parkMarketing?.Active ?? 0}");
      },
      (index, delta) => {
        var target = gameHost?.Game.World.Park;
        if (target == null || index < 0 || index >= target.ResearchCategories.Count) return;
        // Categories past the saved priority list default to priority 1.
        while (target.ResearchPriorities.Count <= index) target.ResearchPriorities.Add(1);
        target.ResearchPriorities[index] =
          Math.Clamp(target.ResearchPriorities[index] + delta, 0, 10);
        global::Android.Util.Log.Info("OpenRCT3",
          $"research priority {index}: {target.ResearchPriorities[index]}");
      },
      () => (gameHost?.Game.World.Park?.OpeningTimeMinutes ?? 0,
        gameHost?.Game.World.Park?.ClosingTimeMinutes ?? 0),
      delta => {
        var target = gameHost?.Game.World.Park;
        if (target == null) return;
        target.SetOpeningHours(
          Math.Clamp(target.OpeningTimeMinutes + delta, 0, target.ClosingTimeMinutes),
          target.ClosingTimeMinutes);
        global::Android.Util.Log.Info("OpenRCT3", $"opening {target.OpeningTimeMinutes} min");
      },
      delta => {
        var target = gameHost?.Game.World.Park;
        if (target == null) return;
        target.SetOpeningHours(target.OpeningTimeMinutes,
          Math.Clamp(target.ClosingTimeMinutes + delta, target.OpeningTimeMinutes, 1440));
        global::Android.Util.Log.Info("OpenRCT3", $"closing {target.ClosingTimeMinutes} min");
      },
      (i, hire) => {
        if (parkStaff == null) return;
        var done = hire ? parkStaff.HireVendor(i) : parkStaff.FireVendor(i);
        global::Android.Util.Log.Info("OpenRCT3",
          $"vendor {i}: {(done ? (hire ? "hired" : "fired") : "refused")} vendors {parkStaff.Vendors}");
      },
      () => parkGuests?.Closed ?? false,
      () => {
        if (parkGuests == null) return;
        parkGuests.Closed = !parkGuests.Closed;
        global::Android.Util.Log.Info("OpenRCT3", parkGuests.Closed ? "park closed" : "park opened");
      },
      () => gameHost?.Game.World.Park?.ResearchMonthlyBudget ?? 0,
      delta => {
        var target = gameHost?.Game.World.Park;
        if (target == null) return;
        target.ResearchMonthlyBudget = Math.Max(0, target.ResearchMonthlyBudget + delta);
        global::Android.Util.Log.Info("OpenRCT3",
          $"research budget {target.ResearchMonthlyBudget}");
      },
      () => parkGuests?.Guests.OrderBy(guest => guest.Satisfaction).Take(30)
        .Select(guest => new GuestRow(guest.Id,
          $"{guest.Id}  mood {guest.Satisfaction:F0}  {guest.Thought}" +
            (guest.QueueRide >= 0 ? $"  queue {guest.QueueRide}" : "") +
            (guest.Leaving ? "  leaving" : ""))).ToList() ?? [],
      id => {
        selectedGuestId = id;
        global::Android.Util.Log.Info("OpenRCT3", $"guest selected {id}");
      },
      () => selectedGuestId,
      closed => {
        if (rideQueue == null || gameHost?.Game.World.Park is not { } target) return;
        for (var i = 0; i < target.Rides.Count; i++) rideQueue.SetClosed(i, closed);
        global::Android.Util.Log.Info("OpenRCT3",
          $"all rides {(closed ? "closed" : "opened")} ({target.Rides.Count})");
      },
      () => {
        var cleared = parkMessages?.Clear() ?? 0;
        global::Android.Util.Log.Info("OpenRCT3", $"messages cleared ({cleared})");
      }));
    // Per-guest inspector: a map tap or its Prev/Next buttons pick the guest.
    GuestWindow.LayoutChanged = (pos, size) => {
      guestWindowRect = new Vector4(pos.X, pos.Y, pos.X + size.X, pos.Y + size.Y);
      global::Android.Util.Log.Info("OpenRCT3", $"Guest window at {pos.X},{pos.Y} size {size.X},{size.Y}");
    };
    var guestRects = new Dictionary<string, string>();
    GuestWindow.ButtonRect = (label, min, max) => {
      var rect = $"{min.X},{min.Y},{max.X},{max.Y}";
      if (guestRects.TryGetValue(label, out var old) && old == rect) return;
      guestRects[label] = rect;
      global::Android.Util.Log.Info("OpenRCT3",
        $"Guest button {label} center {(min.X + max.X) / 2},{(min.Y + max.Y) / 2}");
    };
    gameHost.Game.Scene.Windows.Add(new GuestWindow(
      () => parkGuests?.Guests ?? [],
      () => selectedGuestId,
      id => {
        selectedGuestId = id;
        global::Android.Util.Log.Info("OpenRCT3", $"guest selected {id}");
      },
      i => i >= 0 && i < (gameHost?.Game.World.Park?.Rides.Count ?? 0)
        ? RideLabel(gameHost!.Game.World.Park!.Rides[i].Name) : "-",
      (x, y) => {
        var camera = gameHost?.Game.Scene.Camera;
        if (camera == null) return;
        camera.Frame(new Vector3(
          (x + 0.5f) * OpenRCT3.Simulation.Park.TileSize,
          (y + 0.5f) * OpenRCT3.Simulation.Park.TileSize, 0), 60f);
        global::Android.Util.Log.Info("OpenRCT3", $"camera focused on guest at {x},{y}");
      }));
    // Per-staff inspector over the handymen and vendors on the payroll.
    StaffWindow.LayoutChanged = (pos, size) => {
      staffWindowRect = new Vector4(pos.X, pos.Y, pos.X + size.X, pos.Y + size.Y);
      global::Android.Util.Log.Info("OpenRCT3", $"Staff window at {pos.X},{pos.Y} size {size.X},{size.Y}");
    };
    var staffRects = new Dictionary<string, string>();
    StaffWindow.ButtonRect = (label, min, max) => {
      var rect = $"{min.X},{min.Y},{max.X},{max.Y}";
      if (staffRects.TryGetValue(label, out var old) && old == rect) return;
      staffRects[label] = rect;
      global::Android.Util.Log.Info("OpenRCT3",
        $"Staff button {label} center {(min.X + max.X) / 2},{(min.Y + max.Y) / 2}");
    };
    gameHost.Game.Scene.Windows.Add(new StaffWindow(
      () => {
        // One roster across every staff system, in a stable order.
        var all = new List<OpenRCT3.Simulation.StaffMember>();
        if (parkStaff != null) all.AddRange(parkStaff.Staff);
        if (parkSecurity != null) all.AddRange(parkSecurity.Staff);
        if (parkEntertainers != null) all.AddRange(parkEntertainers.Staff);
        if (parkMechanics != null) all.AddRange(parkMechanics.Staff);
        return all;
      },
      () => [
        $"Handymen {parkStaff?.Handymen ?? 0}   Vendors {parkStaff?.Vendors ?? 0}   " +
          $"Patrols {parkStaff?.Patrols ?? 0}",
        $"Wages paid {parkStaff?.Wages ?? 0:N0}   Litter cleaned {parkStaff?.Cleaned ?? 0}",
        $"Mechanics {parkMechanics?.Mechanics ?? 0}   Guards {parkSecurity?.Guards ?? 0}   " +
          $"Entertainers {parkEntertainers?.Entertainers ?? 0}",
        $"Mechanic wages {parkMechanics?.Wages ?? 0:N0}   Guard wages {parkSecurity?.Wages ?? 0:N0}   " +
          $"Entertainer wages {parkEntertainers?.Wages ?? 0:N0}"
      ],
      (service, index, x, y) => {
        var set = service switch {
          "Security" => parkSecurity?.SetPatrol(index, x, y) ?? false,
          "Entertainers" => parkEntertainers?.SetPatrol(index, x, y) ?? false,
          _ => parkStaff?.SetPatrol(index, x, y) ?? false
        };
        global::Android.Util.Log.Info("OpenRCT3",
          $"patrol {service}#{index}: {(set ? $"set {x},{y}" : "refused")}");
      },
      (service, index) => {
        var fired = service switch {
          "Security" => parkSecurity?.FireAt(index) ?? false,
          "Entertainers" => parkEntertainers?.FireAt(index) ?? false,
          "Mechanics" => parkMechanics?.FireAt(index) ?? false,
          _ => parkStaff?.FireAt(index) ?? false
        };
        global::Android.Util.Log.Info("OpenRCT3",
          $"fire {service}#{index}: {(fired ? "ok" : "refused")}");
      },
      service => {
        var hired = service switch {
          "Security" => parkSecurity?.Hire() ?? false,
          "Entertainers" => parkEntertainers?.Hire() ?? false,
          "Mechanics" => parkMechanics?.Hire() ?? false,
          _ => parkStaff?.Hire() ?? false
        };
        global::Android.Util.Log.Info("OpenRCT3", $"hire {service}: {(hired ? "ok" : "refused")}");
      },
      (x, y) => {
        var camera = gameHost?.Game.Scene.Camera;
        if (camera == null) return;
        camera.Frame(new Vector3(
          (x + 0.5f) * OpenRCT3.Simulation.Park.TileSize,
          (y + 0.5f) * OpenRCT3.Simulation.Park.TileSize, 0), 60f);
        global::Android.Util.Log.Info("OpenRCT3", $"camera focused on staff at {x},{y}");
      }));
    // Top-down park map: a tap moves the camera there.
    MapWindow.LayoutChanged = (pos, size) =>
      global::Android.Util.Log.Info("OpenRCT3", $"Map window at {pos.X},{pos.Y} size {size.X},{size.Y}");
    gameHost.Game.Scene.Windows.Add(new MapWindow(
      () => gameHost?.Game.World.Park,
      (x, y) => {
        var camera = gameHost?.Game.Scene.Camera;
        if (camera == null) return;
        camera.Frame(new Vector3(
          (x + 0.5f) * OpenRCT3.Simulation.Park.TileSize,
          (y + 0.5f) * OpenRCT3.Simulation.Park.TileSize, 0), 60f);
        global::Android.Util.Log.Info("OpenRCT3", $"camera focused on map tile {x},{y}");
      }));
    global::Android.Util.Log.Info("OpenRCT3",
      $"hosted world: park={gameHost.Game.World.Park != null} " +
      $"terrain={gameHost.Game.World.Terrain?.Width}x{gameHost.Game.World.Terrain?.Height} " +
      $"tracks={gameHost.Game.World.Park?.TrackPieces.Count} cars={rideCars?.Cars.Count}");
    gameHost.Start();
    global::Android.Util.Log.Info("OpenRCT3", "original Game started");

    // Periodic simulation summary: proves the original loop advances the systems.
    var summary = new Handler(Looper.MainLooper!);
    void LogSummary() {
      if (gameHost == null) return;
      global::Android.Util.Log.Info("OpenRCT3",
        $"sim: clock={parkClock?.Now:HH:mm} weather={parkWeather?.Weather} guests={parkGuests?.Count ?? 0} " +
        $"unhappy={parkGuests?.UnhappyDepartures ?? 0} riders={parkRides?.Riders ?? 0} " +
        $"boardings={rideQueue?.Boardings ?? 0} turned={rideQueue?.TurnedAway ?? 0} queued={rideQueue?.Waiting ?? 0} inLine={parkGuests?.InQueueLines ?? 0} closed={rideQueue?.ClosedForWeather ?? 0} " +
        $"broken={BrokenRideCount()} cash={parkEconomy?.Cash ?? 0} " +
        $"handymen={parkStaff?.Handymen ?? 0} mechanics={parkMechanics?.Mechanics ?? 0} repairs={parkMechanics?.Repaired ?? 0} inspections={parkMechanics?.Inspections ?? 0} litter={parkLitter?.Total ?? 0} " +
        $"ads={parkMarketing?.Active ?? 0} boost={(parkMarketing?.ArrivalFactor ?? 1):F2} " +
        $"umbrellas={parkGuests?.UmbrellasSold ?? 0} stock={parkShops?.TotalStock ?? 0} restocks={parkShops?.Restocked ?? 0} " +
        $"guards={parkSecurity?.Guards ?? 0} vandal={parkGuests?.Vandalisms ?? 0}/{parkGuests?.VandalAttempts ?? 0} " +
        $"entertainers={parkEntertainers?.Entertainers ?? 0} cheered={parkGuests?.EntertainedMinutes ?? 0:F0} " +
        $"goals={parkGoals?.Completed.Count ?? 0}/{gameHost?.Game.World.Park?.Objectives.Count ?? 0} " +
        $"awards={parkAwards?.Held.Count ?? 0}:{string.Join('/', parkAwards?.Held ?? [])} " +
        $"inspector={parkInspector?.Passed ?? 0}/{parkInspector?.Failed ?? 0} fines={parkInspector?.Fines ?? 0} " +
        $"queues={gameHost?.Game.World.Park?.QueueLines.Count ?? 0} value={gameHost?.Game.World.Park?.Value ?? 0} " +
        $"entrances={gameHost?.Game.World.Park?.Entrances.Count ?? 0} leaving={parkGuests?.Leaving ?? 0} onRide={parkGuests?.OnRides ?? 0} " +
        $"patrols={(parkStaff?.Patrols ?? 0) + (parkSecurity?.Patrols ?? 0) + (parkEntertainers?.Patrols ?? 0)}");
      summary.PostDelayed(LogSummary, 30000);
    }
    summary.PostDelayed(LogSummary, 30000);
  }

  // Builds a GDK scene holding one textured quad whose albedo comes from a decoded
  // OVL texture, then renders it through the GDK renderer on this EGL surface.
  private void StartGdkRenderer() {
    var glApi = gl!.GL;
    IGame.IoC.RegisterInstance(glApi, IfAlreadyRegistered.Replace);
    IGame.IoC.RegisterInstance<OpenCobra.GDK.Platform.IWindow>(gdkWindow!, IfAlreadyRegistered.Replace);

    // Dispose any renderer left over from a previous surface in this process.
    gameHost?.Dispose();
    gameHost = null;
    renderer?.Dispose();
    renderer = null;
    scene?.Dispose();
    scene = null;

    var cache = CacheDir!.AbsolutePath;
    // Ovl.Load derives the archive base name from the first dot-separated segment, so the
    // paired common/unique files must share a single-dot base name to be found together.
    var common = System.IO.Path.Combine(cache, "WaterWorld.common.ovl");
    CopyAsset("WaterWorld.style.common.ovl", common);
    CopyAsset("WaterWorld.style.unique.ovl", System.IO.Path.Combine(cache, "WaterWorld.unique.ovl"));

    using var ovl = Ovl.Load(common);
    var textures = Textures.Extract(ovl);
    if (textures.Count == 0) throw new InvalidOperationException("No textures decoded from OVL");
    var source = textures[0];
    var material = new AndroidTextured {
      AlbedoTexture = new GdkTexture(
        source.Name,
        Convert.ToInt32(source.Width),
        Convert.ToInt32(source.Height),
        source.MipLevels[0].Clone())
    };

    // Quad in the XY plane, white so the albedo texture shows unmodified.
    List<Vertex> vertices = [
      new() { Position = new(-5, -5, 0), Normal = Vector3.UnitZ, TexCoord = new(0, 0), Color = Vector4.One },
      new() { Position = new(5, -5, 0), Normal = Vector3.UnitZ, TexCoord = new(1, 0), Color = Vector4.One },
      new() { Position = new(5, 5, 0), Normal = Vector3.UnitZ, TexCoord = new(1, 1), Color = Vector4.One },
      new() { Position = new(-5, 5, 0), Normal = Vector3.UnitZ, TexCoord = new(0, 1), Color = Vector4.One }
    ];
    List<uint> indices = [0, 1, 2, 0, 2, 3];
    var mesh = new Mesh(vertices, indices) { Name = "Quad" };
    var model = new Model(mesh) { Material = material };

    scene = new Scene(gdkSurface!);
    scene.Models.Add(model);
    // Aim left of the origin: the tablet's center is often covered by a system
    // overlay window, and the quad at the origin would hide underneath it.
    scene.Camera.Frame(new Vector3(20, 0, 0), 57f);

    renderer = new Renderer(glApi) { FramebufferSize = new(gl.Width, gl.Height) };
    renderer.Initialize();

    // The GUI controller needs the registered window and an input context. A GUI
    // failure (e.g. an unloadable ImGui native library) must not stop 3D rendering.
    try {
      gui = new Controller(gdkWindow!.CreateInput(gdkWindow));
      IGame.IoC.RegisterInstance(gui, IfAlreadyRegistered.Replace);
    } catch (Exception e) {
      global::Android.Util.Log.Error("OpenRCT3", "ImGui controller unavailable: " + e.Message);
      gui = null;
    }

    LoadWorldIfAvailable();

    clock = Stopwatch.StartNew();
    lastMs = 0;
    global::Android.Util.Log.Info("OpenRCT3",
      $"GDK renderer ready: {textures.Count} textures, using {source.Name} {source.Width}x{source.Height}, ES{gl.ClientVersion}");
  }

  // Loads the game world from RCT3 data staged on the device (internal files
  // dir preferred, app-specific external storage as fallback).
  private void LoadWorldIfAvailable() {
    var internalRoot = System.IO.Path.Combine(FilesDir!.AbsolutePath, "rct3");
    var externalRoot = System.IO.Path.Combine(
      GetExternalFilesDir(null)?.AbsolutePath ?? internalRoot, "rct3");
    var install = Directory.Exists(System.IO.Path.Combine(internalRoot, "terrain"))
      ? internalRoot
      : externalRoot;
    if (!Directory.Exists(System.IO.Path.Combine(install, "terrain"))) {
      global::Android.Util.Log.Info("OpenRCT3", $"no RCT3 data staged at {install}");
      return;
    }

    rct3Install = install;
    OpenRCT3.Platforms.AppConfig.Initialize(new() { InstallPath = install });
    global::Android.Util.Log.Info("OpenRCT3", $"loading world from {install}");
    // Loaded synchronously: concurrent assembly loading on a worker thread races
    // the runtime's embedded-assembly loader and segfaults (see libmonodroid tombstone).
    try {
      var loaded = new OpenRCT3.Simulation.World();
      // Prefer a staged scenario/save file over the procedural default.
      var parkFile = ChooseParkFile(install);
      if (parkFile != null) {
        global::Android.Util.Log.Info("OpenRCT3", $"loading park file {parkFile}");
        loaded.LoadPark(parkFile);
      } else {
        loaded.Load();
      }
      AttachWorld(loaded);
    } catch (Exception e) {
      global::Android.Util.Log.Error("OpenRCT3", "world load failed: " + e);
    }
  }

  // Creates the simulation systems for a loaded world and registers them on it,
  // so whichever loop drives that world also advances the simulation.
  private void StartSimulation(OpenRCT3.Simulation.World target) {
    if (target.Terrain == null) return;
    // RCT3 saves minutes since midnight; the month/year mapping is not decoded yet.
    var start = new DateTime(2004, 3, 1).AddMinutes(target.Park?.StartTimeMinutes ?? 0);
    parkClock = new OpenRCT3.Simulation.ParkClock(start);
    // A staged clock_speed.txt fast-forwards the test head; normal speed is 1.
    if (rct3Install is { } install) {
      var speedFile = System.IO.Path.Combine(install, "clock_speed.txt");
      if (File.Exists(speedFile) && double.TryParse(File.ReadAllText(speedFile).Trim(), out var clockSpeed))
        parkClock.Speed = clockSpeed;
    }
    target.AddSystem(parkClock);
    parkClock.Start();
    if (target.Park != null) {
      parkEconomy = new OpenRCT3.Simulation.ParkEconomy(target.Park, parkClock);
      target.AddSystem(parkEconomy);
      parkEconomy.Start();
      parkGuests = new OpenRCT3.Simulation.ParkGuests(target.Park, parkClock, parkEconomy);
      target.AddSystem(parkGuests);
      parkGuests.Start();
      // Guests drop litter, handymen clean it, and the rating cares about the total.
      parkLitter = new OpenRCT3.Simulation.ParkLitter();
      parkGuests.Littered += tile => parkLitter.Drop(tile.X, tile.Y);
      parkRides = new OpenRCT3.Simulation.ParkRides(target.Park, parkClock, parkGuests, parkEconomy);
      target.AddSystem(parkRides);
      parkRides.Start();
      // Guests cannot board a ride that is broken down.
      parkGuests.IsRideBroken = rideIndex => parkRides.IsBroken(rideIndex);
      parkStaff = new OpenRCT3.Simulation.ParkStaff(target.Park, parkClock, parkEconomy, parkLitter);
      // The park file's own staff start on the payroll.
      foreach (var tile in target.Park.Handymen) parkStaff.Adopt(tile.X, tile.Y);
      target.AddSystem(parkStaff);
      parkStaff.Start();
      parkShops = new OpenRCT3.Simulation.ParkShops(target.Park, parkClock, parkStaff);
      target.AddSystem(parkShops);
      parkShops.Start();
      // Handymen head for stalls that are short of stock as well as litter.
      parkStaff.RestockTiles = () => parkShops.LowStalls;
      parkSecurity = new OpenRCT3.Simulation.ParkSecurity(target.Park, parkClock, parkEconomy);
      foreach (var tile in target.Park.Guards) parkSecurity.Adopt(tile.X, tile.Y);
      target.AddSystem(parkSecurity);
      parkSecurity.Start();
      // Guards nearby stop unhappy guests from vandalizing, and vandalism dirties the paths.
      parkGuests.IsGuarded = tile => parkSecurity.IsGuarded(tile.X, tile.Y);
      parkGuests.Vandalized += tile => parkLitter.Drop(tile.X, tile.Y);
      parkMessages = new OpenRCT3.Simulation.ParkMessages(parkClock);
      parkGuests.Vandalized += tile => parkMessages?.Post($"Vandalism at {tile.X},{tile.Y}");
      parkGuests.QueueAbandoned += rideIndex => parkMessages?.Post($"Queue abandoned at ride {rideIndex}");
      if (parkRides is { } rideEvents) {
        rideEvents.RideBrokeDown += rideIndex =>
          parkMessages?.Post($"Ride {RideName(rideIndex)} broke down");
        rideEvents.RideRepaired += rideIndex =>
          parkMessages?.Post($"Ride {RideName(rideIndex)} repaired");
      }
      parkEntertainers = new OpenRCT3.Simulation.ParkEntertainers(target.Park, parkClock, parkEconomy);
      target.AddSystem(parkEntertainers);
      parkEntertainers.Start();
      // Entertainers nearby cheer guests up.
      parkGuests.Entertainment = tile => parkEntertainers.BonusAt(tile.X, tile.Y);
      parkMechanics = new OpenRCT3.Simulation.ParkMechanics(target.Park, parkClock, parkEconomy, parkRides);
      foreach (var tile in target.Park.Mechanics) parkMechanics.Adopt(tile.X, tile.Y);
      target.AddSystem(parkMechanics);
      parkMechanics.Start();
      rideQueue = new OpenRCT3.Simulation.RideQueue(target.Park, parkClock);
      target.AddSystem(rideQueue);
      rideQueue.Start();
      var weatherPark = target.Park;
      parkWeather = new OpenRCT3.Simulation.ParkWeather(parkClock, weatherPark.Weather);
      target.AddSystem(parkWeather);
      parkWeather.Start();
      parkMarketing = new OpenRCT3.Simulation.ParkMarketing(parkClock, parkEconomy);
      target.AddSystem(parkMarketing);
      parkMarketing.Start();
      // Weather and advertising both scale how many guests come in.
      parkGuests.ArrivalFactor = () =>
        (parkWeather?.ArrivalFactor ?? 1) * (parkMarketing?.ArrivalFactor ?? 1);
      // Storms shut the rides.
      rideQueue.RidesClosed = () => parkWeather?.ClosesRides ?? false;
      // A ride closed by the player clears its queue, like a broken one.
      parkGuests.IsRideClosed = i => rideQueue?.IsClosed(i) ?? false;
      // Rain soaks guests, who buy umbrellas when the park has a shop.
      parkGuests.IsRaining = () =>
        parkWeather?.Weather is OpenRCT3.Simulation.ParkWeather.Kind.Rain
          or OpenRCT3.Simulation.ParkWeather.Kind.Storm;
      parkGuests.Access = (rideIndex, waiting) => rideQueue.Access(rideIndex, waiting);
      // Guests pick shorter lines when one is long.
      parkGuests.QueueMinutes = rideIndex => rideQueue.WaitMinutes(rideIndex);
      parkGuests.RideBoarded += rideIndex => rideQueue.OnBoarded(rideIndex);
      parkGuests.QueueAbandoned += rideIndex => rideQueue.OnAbandoned(rideIndex);
      // Stalls with nothing left in stock serve nobody, and a sale takes an item.
      // A stall also needs its vendor to sell anything.
      rideQueue.StallOpen = rideIndex =>
        parkShops.CanServe(rideIndex) && (parkStaff?.HasVendor(rideIndex) ?? true);
      parkGuests.RideBoarded += rideIndex => parkShops.OnSold(rideIndex);
      parkRating = new OpenRCT3.Simulation.ParkRating(target.Park, parkGuests, parkClock, parkRides, parkLitter);
      target.AddSystem(parkRating);
      parkRating.Start();
      // Scenario objectives are checked against the live park as it runs.
      parkGoals = new OpenRCT3.Simulation.ParkGoals(target.Park, parkClock, parkGuests, parkRides,
        parkRating, parkEconomy);
      parkGoals.CompletedObjective += objective => global::Android.Util.Log.Info(
        "OpenRCT3", $"objective completed: difficulty {objective.Difficulty} prize {objective.Prize}");
      target.AddSystem(parkGoals);
      parkGoals.Start();
      parkAwards = new OpenRCT3.Simulation.ParkAwards(target.Park, parkClock, parkGuests,
        parkRating, parkLitter);
      target.AddSystem(parkAwards);
      parkAwards.Start();
      parkInspector = new OpenRCT3.Simulation.ParkInspector(target.Park, parkClock, parkEconomy,
        parkStaff, parkRides, parkLitter);
      target.AddSystem(parkInspector);
      parkInspector.Start();
      parkResearch = new OpenRCT3.Simulation.ParkResearch(target.Park, parkClock, parkEconomy);
      target.AddSystem(parkResearch);
      parkResearch.Start();
      parkAnimals = new OpenRCT3.Simulation.ParkAnimals(target.Park, parkClock,
        target.Terrain?.Width ?? 0, target.Terrain?.Height ?? 0);
      target.AddSystem(parkAnimals);
      parkAnimals.Start();
      rideCars = new OpenRCT3.Simulation.RideCars(target.Park);
      // Broken rides keep their trains standing.
      rideCars.IsRideBroken = rideIndex => parkRides.IsBroken(rideIndex);
      target.AddSystem(rideCars);
      rideCars.Start();
    }
  }

  // One upright marker per ride car; the RideCars system moves it every tick.
  private void AttachRideCarMarkers(Scene target) {
    carMarkers.Clear();
    if (rideCars == null) return;
    var mesh = BuildBoxMesh(new Vector4(1f, 0.6f, 0.1f, 1f), new Vector3(0.8f, 0.5f, 0.35f));
    var material = new AndroidFlat();
    foreach (var car in rideCars.Cars) {
      var marker = new Model(mesh) {
        Material = material,
        Transform = new Transform { Matrix = CarMatrix(car) }
      };
      target.Models.Add(marker);
      carMarkers[car.RideId] = marker;
    }
    rideCars.CarMoved += car => {
      if (carMarkers.TryGetValue(car.RideId, out var marker))
        marker.Transform.Matrix = CarMatrix(car);
    };
  }

  // Upright markers at the park's scenery positions, so the hosted park reads as populated.
  private void AttachSceneryMarkers(Scene target) {
    if (gameHost?.Game.World.Park is not { } park) return;
    var mesh = BuildMarkerMesh(new Vector4(0.9f, 0.9f, 0.9f, 1f));
    var material = new AndroidFlat();
    foreach (var scenery in park.Scenery.Take(MaxMarkers))
      target.Models.Add(new Model(mesh) {
        Material = material,
        Transform = new Transform {
          Matrix = Matrix4x4.CreateTranslation(
            scenery.Column * OpenRCT3.Simulation.Park.TileSize,
            scenery.Row * OpenRCT3.Simulation.Park.TileSize,
            scenery.Height)
        }
      });
  }

  // Draws the hosted park's rides through the asset index, falling back to markers.
  private void AttachRideMarkers(Scene target) {
    if (gameHost?.Game.World.Park is not { } park) return;
    if (assetIndex == null && rct3Install != null)
      assetIndex = SceneryAssetIndex.Build(
        Directory.GetFiles(rct3Install, "*.ovl", SearchOption.AllDirectories));
    var mesh = BuildMarkerMesh(new Vector4(1f, 0.25f, 0.2f, 1f));
    var material = new AndroidFlat();
    var models = 0;
    foreach (var ride in park.Rides.Where(ride => ride.Column >= 0)) {
      // Shapes are Y-up; the park is Z-up.
      var placement = Matrix4x4.CreateRotationX(MathF.PI / 2) *
        Matrix4x4.CreateTranslation(
          ride.Column * OpenRCT3.Simulation.Park.TileSize,
          ride.Row * OpenRCT3.Simulation.Park.TileSize,
          ride.Height);
      Shape? shape = null;
      if (assetIndex != null) {
        try {
          if (ride.Type.Length > 0) shape = assetIndex.LoadRideShape(ride.Type);
          if (shape == null && ride.ModelSymbol.Length > 0)
            shape = assetIndex.LoadShape(ride.ModelSymbol);
        } catch (Exception e) {
          global::Android.Util.Log.Error("OpenRCT3", $"ride {ride.Type} failed: {e.Message}");
        }
      }
      if (shape != null && shape.Meshes.Count > 0) {
        foreach (var sub in shape.Meshes.Take(8))
          target.Models.Add(new Model(BuildMesh(sub)) {
            Material = MaterialFor(sub.Texture),
            Transform = new Transform { Matrix = placement }
          });
        models++;
      } else {
        target.Models.Add(new Model(mesh) {
          Material = material,
          Transform = new Transform { Matrix = Matrix4x4.CreateTranslation(
            ride.Column * OpenRCT3.Simulation.Park.TileSize,
            ride.Row * OpenRCT3.Simulation.Park.TileSize,
            ride.Height) }
        });
      }
    }
    global::Android.Util.Log.Info("OpenRCT3", $"hosted rides: {models} models, {park.Rides.Count} rides");
  }

  private readonly Dictionary<long, (Model Model, Mesh Mesh)> guestMarkers = [];
  private readonly List<Model> staffMarkers = [];
  /// <summary>Most guest markers drawn at once.</summary>
  private const int MaxGuestMarkers = 250;

  // One small person per guest, coloured by mood band, moved from the snapshots
  // the guests system publishes.
  private void AttachGuestMarkers(Scene target) {
    if (parkGuests == null) return;
    // The mood bands share three meshes; a guest swaps models when its band changes.
    var happy = BuildPeepMesh(new Vector4(0.3f, 0.8f, 0.35f, 1f));
    var neutral = BuildPeepMesh(new Vector4(0.3f, 0.6f, 1f, 1f));
    var unhappy = BuildPeepMesh(new Vector4(0.95f, 0.35f, 0.3f, 1f));
    var material = new AndroidFlat();
    var main = new Handler(Looper.MainLooper!);
    parkGuests.Updated += snapshot => main.Post(() => {
      var seen = new HashSet<long>();
      foreach (var guest in snapshot.Where(g => g.TileX >= 0).Take(MaxGuestMarkers)) {
        seen.Add(guest.Id);
        var mesh = guest.Satisfaction >= 60 ? happy : guest.Satisfaction >= 30 ? neutral : unhappy;
        var position = Matrix4x4.CreateTranslation(
          guest.TileX * OpenRCT3.Simulation.Park.TileSize,
          guest.TileY * OpenRCT3.Simulation.Park.TileSize,
          0.2f);
        // The tapped guest stands out from the crowd.
        var matrix = guest.Id == selectedGuestId
          ? Matrix4x4.CreateScale(2.5f) * position
          : position;
        if (guestMarkers.TryGetValue(guest.Id, out var entry)) {
          entry.Model.Transform.Matrix = matrix;
          if (entry.Mesh == mesh) continue;
          target.Models.Remove(entry.Model);
        }
        var marker = new Model(mesh) {
          Material = material,
          Transform = new Transform { Matrix = matrix }
        };
        target.Models.Add(marker);
        guestMarkers[guest.Id] = (marker, mesh);
      }
      foreach (var id in guestMarkers.Keys.Where(id => !seen.Contains(id)).ToList()) {
        target.Models.Remove(guestMarkers[id].Model);
        guestMarkers.Remove(id);
      }
    });
  }

  // One small marker per animal, moved with the roaming positions every second.
  private void AttachAnimalMarkers(Scene target) {
    var park = gameHost?.Game.World.Park;
    if (park == null || park.Animals.Count == 0) return;
    var duckMesh = BuildBoxMesh(new Vector4(1f, 1f, 0.85f, 1f), new Vector3(0.25f, 0.25f, 0.15f));
    var gullMesh = BuildBoxMesh(new Vector4(0.95f, 0.95f, 0.95f, 1f), new Vector3(0.4f, 0.4f, 0.1f));
    var material = new AndroidFlat();
    List<Model> markers = [];
    foreach (var animal in park.Animals) {
      var marker = new Model(animal.Kind == "seagull" ? gullMesh : duckMesh) { Material = material };
      target.Models.Add(marker);
      markers.Add(marker);
    }
    var main = new Handler(Looper.MainLooper!);
    void Sync() {
      var animals = gameHost?.Game.World.Park?.Animals;
      if (animals == null) return;
      for (var i = 0; i < Math.Min(animals.Count, markers.Count); i++) {
        var animal = animals[i];
        markers[i].Transform.Matrix = Matrix4x4.CreateTranslation(
          animal.Position.X * OpenRCT3.Simulation.Park.TileSize,
          animal.Position.Y * OpenRCT3.Simulation.Park.TileSize,
          animal.Position.Z + (animal.Kind == "seagull" ? 6f : 0.3f));
      }
      main.PostDelayed(Sync, 1000);
    }
    Sync();
  }

  // One orange marker per handyman, re-synced with the staff positions every second.
  private void AttachStaffMarkers(Scene target) {
    if (parkStaff == null) return;
    var mesh = BuildPeepMesh(new Vector4(1f, 0.6f, 0.2f, 1f));
    var material = new AndroidFlat();
    var main = new Handler(Looper.MainLooper!);
    void Sync() {
      if (parkStaff == null) return;
      var positions = parkStaff.Positions;
      while (staffMarkers.Count < positions.Count) {
        var marker = new Model(mesh) { Material = material, Transform = new Transform() };
        target.Models.Add(marker);
        staffMarkers.Add(marker);
      }
      while (staffMarkers.Count > positions.Count) {
        target.Models.Remove(staffMarkers[^1]);
        staffMarkers.RemoveAt(staffMarkers.Count - 1);
      }
      for (var i = 0; i < positions.Count; i++)
        staffMarkers[i].Transform.Matrix = Matrix4x4.CreateTranslation(
          positions[i].X * OpenRCT3.Simulation.Park.TileSize,
          positions[i].Y * OpenRCT3.Simulation.Park.TileSize,
          1.2f);
      main.PostDelayed(Sync, 1000);
    }
    Sync();
  }

  // Park positions are in tiles; the terrain mesh is built at TileSize per tile.
  private static Matrix4x4 CarMatrix(OpenRCT3.Simulation.RideCar car) =>
    Matrix4x4.CreateTranslation(
      car.Position.X * OpenRCT3.Simulation.Park.TileSize,
      car.Position.Y * OpenRCT3.Simulation.Park.TileSize,
      car.Position.Z + 2f);

  // Replaces the test quad with the loaded terrain and frames the camera on it.
  private void AttachWorld(OpenRCT3.Simulation.World loaded) {
    if (gl == null || scene == null || loaded.Terrain == null) return;
    // A local keeps the compiler's null analysis across the calls below.
    var sc = scene;
    world = loaded;
    sceneryCatalogCache = null;
    attractionCatalogCache = null;
    StartSimulation(loaded);
    AttachRideCarMarkers(sc);
    var terrain = loaded.Terrain;
    global::Android.Util.Log.Info("OpenRCT3",
      $"world loaded: terrain {terrain.Width}x{terrain.Height} park={loaded.Park != null} " +
      $"scenario={loaded.Park?.ScenarioName} paths={loaded.Park?.Paths.Count} " +
      $"water={loaded.Park?.WaterPools.Count} rides={loaded.Park?.Rides.Count} scenery={loaded.Park?.Scenery.Count} " +
      $"guests={loaded.Park?.Guests} " +
      $"cash={loaded.Park?.Cash}");

    var mesh = OpenRCT3.Simulation.TerrainMeshBuilder.Build(
      terrain, new Vector4(79 / 255f, 129 / 255f, 14 / 255f, 1f), "Terrain");
    var model = new Model(mesh) { Material = new AndroidFlat() };
    foreach (var old in sc.Models) old.Dispose();
    sc.Models.Clear();
    sc.Models.Add(model);

    sc.Camera.Frame(new Vector3(terrain.Width * 2f, terrain.Height * 2f, 0), 900f);

    // One loop drives every simulation system.
    gameLoop = new OpenCobra.GDK.Game.GameLoop(loaded);
    gameLoop.Start();

    LoadSceneryModel(sc, loaded);

    // Markers for the mapped park objects: a vertical quad at each scenery position.
    var markerMesh = BuildMarkerMesh(Vector4.One);
    var markerMaterial = new AndroidFlat();
    foreach (var scenery in loaded.Park?.Scenery.Take(MaxMarkers) ?? []) {
      scene.Models.Add(new Model(markerMesh) {
        Material = markerMaterial,
        Transform = new Transform {
          Matrix = Matrix4x4.CreateTranslation(
            scenery.Column * OpenRCT3.Simulation.Park.TileSize,
            scenery.Row * OpenRCT3.Simulation.Park.TileSize,
            scenery.Height)
        }
      });
    }

    // Rides: their real model when the ANR chain resolves, otherwise a warm-red marker.
    var rideMesh = BuildMarkerMesh(new Vector4(1f, 0.25f, 0.2f, 1f));
    var rideMaterial = new AndroidFlat();
    var placedRides = 0;
    var rideModels = 0;
    foreach (var ride in loaded.Park?.Rides.Where(r => r.Column >= 0) ?? []) {
      // Shapes are Y-up; the park is Z-up.
      var placement = Matrix4x4.CreateRotationX(MathF.PI / 2) *
        Matrix4x4.CreateTranslation(
          ride.Column * OpenRCT3.Simulation.Park.TileSize,
          ride.Row * OpenRCT3.Simulation.Park.TileSize,
          ride.Height);
      Shape? rideShape = null;
      if (assetIndex != null && ride.Kind != "stall") {
        try {
          if (ride.Type.Length > 0) rideShape = assetIndex.LoadRideShape(ride.Type);
          if (rideShape == null && ride.ModelSymbol.Length > 0)
            rideShape = assetIndex.LoadShape(ride.ModelSymbol);
        } catch (Exception e) {
          global::Android.Util.Log.Error("OpenRCT3", $"ride {ride.Type} failed: {e.Message}");
        }
      }
      if (rideShape != null && rideShape.Meshes.Count > 0) {
        foreach (var sub in rideShape.Meshes.Take(8)) {
          scene.Models.Add(new Model(BuildMesh(sub)) {
            Material = MaterialFor(sub.Texture),
            Transform = new Transform { Matrix = placement }
          });
        }
        rideModels++;
      } else {
        scene.Models.Add(new Model(rideMesh) {
          Material = rideMaterial,
          Transform = new Transform { Matrix = placement }
        });
      }
      placedRides++;
    }
    global::Android.Util.Log.Info("OpenRCT3", $"rides: {rideModels} models, {placedRides} placed");

    // Track pieces draw their real track-section model when it resolves, else an outline marker.
    var trackMesh = BuildMarkerMesh(new Vector4(1f, 0.9f, 0.2f, 1f));
    var trackMaterial = new AndroidFlat();
    var trackPieces = 0;
    var trackModels = 0;
    foreach (var piece in loaded.Park?.TrackPieces.Take(MaxTrackMarkers) ?? []) {
      var translation = Matrix4x4.CreateTranslation(
        piece.Column * OpenRCT3.Simulation.Park.TileSize,
        piece.Row * OpenRCT3.Simulation.Park.TileSize,
        piece.Height);
      Shape? pieceShape = null;
      if (assetIndex != null && piece.Symbol.Length > 0) {
        try {
          pieceShape = assetIndex.LoadTrackSectionShape(piece.Symbol);
        } catch (Exception e) {
          global::Android.Util.Log.Error("OpenRCT3", $"track {piece.Symbol} failed: {e.Message}");
        }
      }
      if (pieceShape != null && pieceShape.Meshes.Count > 0) {
        // Shapes are Y-up with quarter-turn headings; the park is Z-up.
        var heading = Matrix4x4.CreateRotationZ(((piece.Direction + 2) % 4) * MathF.PI / 2);
        var transform = heading * Matrix4x4.CreateRotationX(MathF.PI / 2) * translation;
        foreach (var sub in pieceShape.Meshes.Take(4)) {
          scene.Models.Add(new Model(BuildMesh(sub)) {
            Material = MaterialFor(sub.Texture),
            Transform = new Transform { Matrix = transform }
          });
        }
        trackModels++;
      } else {
        scene.Models.Add(new Model(trackMesh) {
          Material = trackMaterial,
          Transform = new Transform { Matrix = translation }
        });
      }
      trackPieces++;
    }
    global::Android.Util.Log.Info("OpenRCT3",
      $"track pieces: {trackPieces}, {trackModels} with models");
  }

  // Draws the mapped scenery through the asset index: each distinct symbol resolves to its
  // SID -> SVD -> SHS model, placed at the first tile it appears on.
  private int LoadSceneryModel(Scene target, OpenRCT3.Simulation.World loaded) {
    if (rct3Install == null) return 0;
    var paths = Directory.GetFiles(rct3Install, "*.ovl", SearchOption.AllDirectories);
    assetIndex?.Dispose();
    assetIndex = SceneryAssetIndex.Build(paths);
    global::Android.Util.Log.Info("OpenRCT3",
      $"asset index: {assetIndex.Count} resources from {assetIndex.ArchiveCount} OVLs" +
      (assetIndex.FailedArchives > 0 ? $", {assetIndex.FailedArchives} archives failed" : ""));

    if (loaded.Park == null) return 0;
    var placed = new Dictionary<string, OpenRCT3.Simulation.ParkScenery>();
    foreach (var item in loaded.Park.Scenery)
      if (item.Symbol.Length > 0) placed.TryAdd(item.Symbol, item);

    var symbols = placed.Keys.Take(MaxSceneryModels).ToList();
    var resolved = 0;
    var drawnModels = 0;
    var texturedSubMeshes = 0;
    var resolvedSymbols = new HashSet<string>();
    foreach (var symbol in symbols) {
      Shape? shape;
      try {
        shape = assetIndex.LoadShape(symbol);
      } catch (Exception e) {
        global::Android.Util.Log.Error("OpenRCT3", $"shape {symbol} failed: {e.Message}");
        continue;
      }
      if (shape == null || shape.Meshes.Count == 0) continue;
      var location = placed[symbol];
      // Shapes are Y-up; the park is Z-up. Quarter-turn the heading, then lift into the world.
      var placement = Matrix4x4.CreateRotationZ(location.Direction * MathF.PI / 2) *
        Matrix4x4.CreateRotationX(MathF.PI / 2) *
        Matrix4x4.CreateTranslation(
          location.Column * OpenRCT3.Simulation.Park.TileSize,
          location.Row * OpenRCT3.Simulation.Park.TileSize,
          location.Height);
      foreach (var sub in shape.Meshes) {
        if (drawnModels >= MaxSceneryModels) break;
        target.Models.Add(new Model(BuildMesh(sub)) {
          Material = MaterialFor(sub.Texture),
          Transform = new Transform { Matrix = placement }
        });
        drawnModels++;
        if (sub.Texture.Length > 0) texturedSubMeshes++;
      }
      resolvedSymbols.Add(symbol);
      resolved++;
    }
    var unresolved = symbols.Where(sym => !resolvedSymbols.Contains(sym)).Take(12);
    global::Android.Util.Log.Info("OpenRCT3", $"unresolved: {string.Join(", ", unresolved)}");
    global::Android.Util.Log.Info("OpenRCT3",
      $"scenery models: {resolved} resolved of {symbols.Count} symbols, " +
      $"{drawnModels} sub-meshes ({texturedSubMeshes} with texture symbols), " +
      $"{materials.Values.Count(m => m is AndroidTextured)} textured, " +
      $"{materials.Count(kv => kv.Key.Length > 0 && kv.Value is not AndroidTextured)} missing textures");
    return drawnModels;
  }

  // One sub-mesh as a GDK mesh.
  private static Mesh BuildMesh(SubMesh sub) {
    List<Vertex> vertices = [];
    for (var i = 0; i < sub.Positions.Length; i++) {
      var c = sub.Colors;
      vertices.Add(new Vertex {
        Position = sub.Positions[i],
        Normal = sub.Normals[i],
        TexCoord = sub.TexCoords[i],
        Color = new Vector4(c[i * 4] / 255f, c[(i * 4) + 1] / 255f, c[(i * 4) + 2] / 255f, c[(i * 4) + 3] / 255f)
      });
    }
    return new Mesh(vertices, [.. sub.Indices]) { Name = "Shape" };
  }

  private readonly Dictionary<string, Material> materials = [];

  // The material for a sub-mesh texture symbol: textured when its ftx resolves, flat otherwise.
  private Material MaterialFor(string textureSymbol) {
    if (materials.TryGetValue(textureSymbol, out var cached)) return cached;
    Material material = new AndroidFlat();
    if (textureSymbol.Length > 0 && assetIndex != null) {
      try {
        // The exact symbol first, then shorter base names the install may ship.
        var flexi = assetIndex.LoadFlexiTexture(textureSymbol, out var used);
        if (flexi != null) {
          if (used != textureSymbol.Split(':')[0])
            global::Android.Util.Log.Info("OpenRCT3", $"texture {textureSymbol} drawn as {used}");
          var frame = flexi.Value.Frames[0];
          material = new AndroidTextured {
            AlbedoTexture = new OpenCobra.GDK.Materials.Texture(
              used, frame.Texture.Width, frame.Texture.Height, frame.Texture)
          };
        }
      } catch (Exception e) {
        global::Android.Util.Log.Error("OpenRCT3", $"texture {textureSymbol} failed: {e.Message}");
      }
    }
    materials[textureSymbol] = material;
    return material;
  }

  // Money-valued goal conditions are stored in the same hundredths-of-a-dollar units.
  private static bool IsMoneyGoal(string type) =>
    type.Contains("Value") || type.Contains("Income") || type.Contains("Profit") ||
    type.Contains("Loan") || type.Contains("Cash") || type.Contains("Prize");

  private string? GoalCurrent(string type) => type switch {
    "ParkGuestsCondition" => parkGuests?.Count.ToString(),
    "ParkRatingCondition" => parkRating?.Rating.ToString("F0"),
    "RideIncomeCondition" => parkRides != null ? $"{(parkRides.Income / 100.0):C0}" : null,
    "ParkValueCondition" => parkEconomy != null ? $"{(parkEconomy.Cash / 100.0):C0}" : null,
    _ => null
  };

  // Each objective's conditions with their progress, for the Park tab.
  private IEnumerable<string> GoalLines() {
    var park = gameHost?.Game.World.Park;
    if (park == null || park.Objectives.Count == 0) yield break;
    foreach (var objective in park.Objectives) {
      yield return $"{GoalDifficulty(objective.Difficulty)} goal   prize {objective.Prize}";
      foreach (var condition in objective.Conditions) {
        var current = parkGoals?.CurrentFor(condition);
        yield return $"   {condition.Type}: {current?.ToString() ?? "-"} / {condition.Value}" +
          (parkGoals?.IsMet(condition) ?? false ? "  met" : "");
      }
    }
  }

  private static string GoalDifficulty(int difficulty) => difficulty switch {
    0 => "Apprentice",
    1 => "Entrepreneur",
    2 => "Tycoon",
    _ => $"Difficulty {difficulty}"
  };

  // A ride's display name, or its index when the list has moved on.
  private string RideName(int rideIndex) {
    var rides = gameHost?.Game.World.Park?.Rides;
    return rides != null && rideIndex >= 0 && rideIndex < rides.Count
      ? rides[rideIndex].Name : $"#{rideIndex}";
  }

  // What the guests are thinking right now, most common first.
  // The tapped guest's state, or a hint when none is selected.
  private string GuestDetailLine() {
    if (parkGuests == null) return "Selected: -";
    var guest = selectedGuestId >= 0
      ? parkGuests.Guests.FirstOrDefault(g => g.Id == selectedGuestId) : null;
    if (guest == null) return "Selected: tap a guest";
    return $"Selected {guest.Id}: {guest.Thought}   mood {guest.Satisfaction:F0}  " +
      $"wallet {guest.Wallet}  hunger {guest.Hunger:F0} thirst {guest.Thirst:F0} " +
      $"energy {guest.Energy:F0} nausea {guest.Nausea:F0}  at {guest.TileX},{guest.TileY}  " +
      $"ride {(guest.TargetRide >= 0 ? RideName(guest.TargetRide) : "-")}";
  }

  private string ThoughtsLine() {
    if (parkGuests == null) return "Thoughts: -";
    var thoughts = parkGuests.Guests
      .Where(guest => guest.Thought.Length > 0)
      .GroupBy(guest => guest.Thought)
      .OrderByDescending(group => group.Count())
      .Take(4)
      .Select(group => $"{group.Key} x{group.Count()}")
      .ToList();
    return thoughts.Count == 0 ? "Thoughts: none" : $"Thoughts: {string.Join("   ", thoughts)}";
  }

  // Ride names are localization keys like '#RideNameWagonWheel#'; show the words.
  private static string RideLabel(string name) {
    if (!name.StartsWith('#')) return name;
    var key = name.Trim('#');
    if (key.StartsWith("RideName")) key = key["RideName".Length..];
    return string.Concat(key.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + c : c.ToString()));
  }

  private const int MaxMarkers = 300;
  private const int MaxSceneryModels = 400;
  private const int MaxTrackMarkers = 300;

  // A one-metre vertical quad in the given colour.
  private static Mesh BuildMarkerMesh(Vector4 color) {
    List<Vertex> vertices = [
      new() { Position = new(-0.5f, 0, 0), Normal = Vector3.UnitY, TexCoord = new(0, 0), Color = color },
      new() { Position = new(0.5f, 0, 0), Normal = Vector3.UnitY, TexCoord = new(1, 0), Color = color },
      new() { Position = new(0.5f, 0, 1), Normal = Vector3.UnitY, TexCoord = new(1, 1), Color = color },
      new() { Position = new(-0.5f, 0, 1), Normal = Vector3.UnitY, TexCoord = new(0, 1), Color = color }
    ];
    List<uint> indices = [0, 1, 2, 0, 2, 3];
    return new Mesh(vertices, indices) { Name = "Marker" };
  }

  // Appends an axis-aligned box to a mesh under construction.
  private static void AddBox(List<Vertex> vertices, List<uint> indices,
    Vector3 center, Vector3 half, Vector4 color) {
    var first = (uint)vertices.Count;
    (int X, int Y, int Z)[] corners = [
      (-1, -1, -1), (1, -1, -1), (1, 1, -1), (-1, 1, -1),
      (-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)
    ];
    foreach (var corner in corners)
      vertices.Add(new Vertex {
        Position = center + new Vector3(corner.X * half.X, corner.Y * half.Y, corner.Z * half.Z),
        Normal = Vector3.UnitZ,
        TexCoord = Vector2.Zero,
        Color = color
      });
    uint[] faces = [
      0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7,
      0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5,
      2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7
    ];
    foreach (var face in faces) indices.Add(first + face);
  }

  // A small low-poly person: a coloured body with a lighter head, about 1.3 metres tall.
  private static Mesh BuildPeepMesh(Vector4 bodyColor) {
    List<Vertex> vertices = [];
    List<uint> indices = [];
    var skin = new Vector4(0.93f, 0.78f, 0.62f, 1f);
    // Body from the feet to the shoulders, head above it.
    AddBox(vertices, indices, new Vector3(0, 0, 0.55f), new Vector3(0.18f, 0.18f, 0.55f), bodyColor);
    AddBox(vertices, indices, new Vector3(0, 0, 1.18f), new Vector3(0.12f, 0.12f, 0.12f), skin);
    return new Mesh(vertices, indices) { Name = "Peep" };
  }

  // A solid box, for ride cars and other props.
  private static Mesh BuildBoxMesh(Vector4 color, Vector3 half) {
    List<Vertex> vertices = [];
    List<uint> indices = [];
    AddBox(vertices, indices, Vector3.Zero, half, color);
    return new Mesh(vertices, indices) { Name = "Box" };
  }

  private void CopyAsset(string asset, string target) {
    using var input = Assets!.Open(asset);
    using var output = File.Create(target);
    input.CopyTo(output);
  }

  // The EGL context is current on the UI thread, so the frame loop must also run there.
  private void StartFrameLoop() {
    if (gameHost != null) {
      global::Android.Util.Log.Warn("OpenRCT3", "custom loop not started: the original game is hosted");
      return;
    }
    loop = new Handler(Looper.MainLooper!);
    void Tick() {
      if (gl == null) return;
      try {
        if (renderer != null && scene != null) {
          var now = clock!.ElapsedMilliseconds;
          var elapsedMs = now - lastMs;
          lastMs = now;
          scene.Update(TimeSpan.FromMilliseconds(elapsedMs));
          // Drive the simulation systems with the same frame delta.
          gameLoop?.Tick(TimeSpan.FromMilliseconds(elapsedMs));
          renderer.Render(scene);
          if (gui != null) {
            // Let a latched tap survive at least one frame before ImGui reads it.
            gdkWindow?.Mouse.Tick();
            gui.Update(elapsedMs / 1000.0);
            gui.StartFrame();
            // Diagnostic: does NewFrame ever consume the queued touch position?
            var mousePos = ImGui.GetIO().MousePos;
            if (mousePos != lastMousePos) {
              lastMousePos = mousePos;
              global::Android.Util.Log.Info("OpenRCT3", $"im post-frame mouse {mousePos}");
            }
            // First game screen: a fixed status bar plus a park window.
            ImGui.SetNextWindowPos(new Vector2(0, 0));
            ImGui.SetNextWindowSize(new Vector2(gl.Width, 72));
            ImGui.Begin("##status", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove |
              ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoScrollbar);
            if (world?.Park is { } statusPark)
              ImGui.Text($"{statusPark.ScenarioName}    {parkClock?.Now:MMM d HH:mm}    " +
                $"Cash ${((parkEconomy?.CashDollars ?? statusPark.Cash) / (parkEconomy != null ? 1 : 100.0)):N0}    " +
                $"Guests {parkGuests?.Count ?? statusPark.Guests}");
            ImGui.End();

            ImGui.SetNextWindowPos(new Vector2(24, 96));
            ImGui.SetNextWindowSize(new Vector2(1008, 720));
            ImGui.Begin("Park");
            var winPos = ImGui.GetWindowPos();
            var winSize = ImGui.GetWindowSize();
            if (ImGui.BeginTabBar("##tabs")) {
              if (ImGui.BeginTabItem("Overview")) {
                if (world?.Park is { } parkInfo) {
                  ImGui.Text($"Rides {parkInfo.Rides.Count}   Scenery {parkInfo.Scenery.Count}   " +
                    $"Paths {parkInfo.Paths.Count}   Water {parkInfo.WaterPools.Count}");
                  ImGui.Text($"Rating {parkRating?.Rating ?? 0:F0}/1000   " +
                    $"Guests {parkGuests?.Count ?? parkInfo.Guests}   Months {parkEconomy?.MonthsProcessed ?? 0}");
                  ImGui.Checkbox("Path tool (tap the park to place)", ref pathTool);
                  ImGui.Checkbox("Scenery tool", ref sceneryTool);
                  if (sceneryTool) {
                    // The park's researched catalog first, then what it already has placed.
                    // Sorted once: the catalog does not change while the park runs.
                    sceneryCatalogCache ??= parkInfo.UnlockedScenery().OrderBy(sym => sym).ToList();
                    var candidates = sceneryCatalogCache;
                    if (candidates.Count == 0)
                      candidates = parkInfo.Scenery.Select(sc => sc.Symbol)
                        .Where(sym => sym.Length > 0).Distinct().OrderBy(sym => sym).ToList();
                    if (candidates.Count > 0 && !candidates.Contains(sceneryToolSymbol))
                      sceneryToolSymbol = candidates[0];
                    ImGui.BeginChild("##scenery", new Vector2(340, 200));
                    foreach (var symbol in candidates.Take(200))
                      if (ImGui.Selectable(symbol, sceneryToolSymbol == symbol))
                        sceneryToolSymbol = symbol;
                    ImGui.EndChild();
                  }
                  if (rideTool) {
                    // Attraction types the park has researched; the Ride tool builds the chosen one.
                    attractionCatalogCache ??= parkInfo.UnlockedAttractions().OrderBy(sym => sym).ToList();
                    var candidates = attractionCatalogCache;
                    if (candidates.Count > 0 && !candidates.Contains(attractionSymbol))
                      attractionSymbol = candidates[0];
                    ImGui.BeginChild("##attractions", new Vector2(340, 160));
                    foreach (var symbol in candidates.Take(200))
                      if (ImGui.Selectable(symbol, attractionSymbol == symbol))
                        attractionSymbol = symbol;
                    ImGui.EndChild();
                  }
                  ImGui.Separator();
                  ImGui.BeginChild("##rides", new Vector2(340, 0));
                  for (var i = 0; i < parkInfo.Rides.Count; i++) {
                    var ride = parkInfo.Rides[i];
                    if (ImGui.Selectable($"{RideLabel(ride.Name)}  [{ride.Kind}]", selectedRide == i))
                      selectedRide = i;
                  }
                  ImGui.EndChild();
                  ImGui.SameLine();
                  ImGui.BeginChild("##details", new Vector2(0, 0));
                  if (selectedRide >= 0 && selectedRide < parkInfo.Rides.Count) {
                    var ride = parkInfo.Rides[selectedRide];
                    ImGui.Text(RideLabel(ride.Name));
                    ImGui.Text($"Kind: {ride.Kind}");
                    ImGui.Text($"Type: {ride.Type}");
                    ImGui.Text($"Ticket {(ride.TicketPrice / 100.0):C2}   Running cost {(ride.RunningCost / 100.0):C2}/mo");
                    ImGui.Text(ride.Column >= 0 ? $"Tile {ride.Column},{ride.Row}  height {ride.Height:F1}" : "No placement");
                    ImGui.Text($"Model: {(ride.ModelSymbol.Length > 0 ? ride.ModelSymbol : "none")}");
                    if (parkRides != null) {
                      var stats = parkRides.StatsFor(selectedRide);
                      ImGui.Text($"Live: {stats.Riders} riders, ${stats.Income / 100.0:N0} ticket income");
                    }
                  } else {
                    ImGui.Text("Select a ride");
                  }
                  ImGui.EndChild();
                }
                ImGui.EndTabItem();
              }
              if (ImGui.BeginTabItem("Guests")) {
                if (parkGuests != null) {
                  ImGui.Text($"In park {parkGuests.Count}   avg stay {parkGuests.AverageStay:F0}m");
                  ImGui.Text($"Arrived {parkGuests.Arrivals}   left {parkGuests.Departures}   " +
                    $"spent ${parkGuests.GuestSpending / 100.0:N0}");
                  ImGui.Text($"Avg spent per guest {(parkGuests.AverageSpent / 100.0):C2}");
                  ImGui.Separator();
                  foreach (var guest in parkGuests.Guests.OrderByDescending(g => g.Spent).Take(20))
                    ImGui.Text($"#{guest.Id}  stay {guest.StayMinutes:F0}m  spent {(guest.Spent / 100.0):C2}");
                }
                ImGui.EndTabItem();
              }
              if (ImGui.BeginTabItem("Rides")) {
                if (world?.Park is { } ridesPark && parkRides != null) {
                  ImGui.Text($"{"Ride",-26} {"Kind",-9} {"Riders",8} {"Income",10}  State");
                  ImGui.Separator();
                  for (var i = 0; i < ridesPark.Rides.Count; i++) {
                    var ride = ridesPark.Rides[i];
                    var stats = parkRides.StatsFor(i);
                    var state = parkRides.IsBroken(i) ? $"broken {parkRides.RepairRemaining(i):F0}m" : "ok";
                    ImGui.Text($"{RideLabel(ride.Name),-26} {ride.Kind,-9} {stats.Riders,8} " +
                      $"{(stats.Income / 100.0),10:N0}  {state}");
                  }
                }
                ImGui.EndTabItem();
              }
              if (ImGui.BeginTabItem("Finances")) {
                if (world?.Park is { } finances && parkEconomy != null) {
                  ImGui.Text($"Cash      {(parkEconomy.Cash / 100.0):C0}");
                  ImGui.Text($"Loan      {(finances.Loan / 100.0):C0} of {(finances.MaxLoan / 100.0):C0}");
                  ImGui.Text($"Interest  {finances.InterestRate:F1}% / year");
                  ImGui.Text($"Entrance  {(finances.EntranceFee / 100.0):C2}");
                  ImGui.Separator();
                  ImGui.Text($"Months processed {parkEconomy.MonthsProcessed}");
                  ImGui.Text($"Last interest  {(parkEconomy.LastInterest / 100.0):C0}");
                  ImGui.Text($"Last upkeep    {(parkEconomy.LastUpkeep / 100.0):C0}");
                  if (parkGuests != null) {
                    ImGui.Text($"Guest spending  {(parkGuests.GuestSpending / 100.0):C0}");
                    ImGui.Text($"Entrance income {(parkGuests.EntranceIncome / 100.0):C0}");
                  }
                  if (parkRides != null)
                    ImGui.Text($"Ticket income   {(parkRides.Income / 100.0):C0}");
                }
                ImGui.EndTabItem();
              }
              if (ImGui.BeginTabItem("Goals")) {
                if (world?.Park is { } goalsPark && goalsPark.Objectives.Count > 0) {
                  foreach (var goal in goalsPark.Objectives) {
                    ImGui.Text($"{GoalDifficulty(goal.Difficulty)}   prize {goal.Prize}");
                    foreach (var condition in goal.Conditions) {
                      var target = IsMoneyGoal(condition.Type)
                        ? $"{(condition.Value / 100.0):C0}"
                        : condition.Value.ToString();
                      var current = GoalCurrent(condition.Type);
                      ImGui.Text($"   {condition.Type}  {target}" +
                        (current != null ? $"   now {current}" : "") +
                        (condition.HeldMonths > 0 ? $"   (held {condition.HeldMonths} months)" : ""));
                    }
                    ImGui.Separator();
                  }
                } else {
                  ImGui.Text("No objectives loaded");
                }
                ImGui.EndTabItem();
              }
              if (ImGui.BeginTabItem("Scenery")) {
                if (world?.Park is { } sceneryPark) {
                  ImGui.Text($"Placed items {sceneryPark.Scenery.Count}   " +
                    $"Symbols {sceneryPark.Scenery.Select(i => i.Symbol).Distinct().Count()}");
                  ImGui.Separator();
                  foreach (var group in sceneryPark.Scenery.GroupBy(item => item.Symbol)
                             .OrderByDescending(g => g.Count()).Take(40))
                    ImGui.Text($"{group.Key,-34} {group.Count(),5}");
                }
                ImGui.EndTabItem();
              }
              if (ImGui.BeginTabItem("Map")) {
                if (world?.Park is { } mapPark && world.Terrain is { } mapTerrain) {
                  var draw = ImGui.GetWindowDrawList();
                  var origin = ImGui.GetCursorScreenPos();
                  const float extent = 560f;
                  var tile = extent / Math.Max(mapTerrain.Width, mapTerrain.Height);
                  Vector2 At(int x, int y) => origin + new Vector2(x * tile, y * tile);
                  draw.AddRectFilled(origin, origin + new Vector2(extent, extent), 0xFF202020);
                  // ImGui colours are ABGR: water blue, paths grey, scenery green, rides red.
                  foreach (var (tilePos, _) in mapPark.WaterTiles)
                    draw.AddRectFilled(At(tilePos.X, tilePos.Y), At(tilePos.X + 1, tilePos.Y + 1), 0xFFFF0000);
                  foreach (var (tilePos, _) in mapPark.Paths)
                    draw.AddRectFilled(At(tilePos.X, tilePos.Y), At(tilePos.X + 1, tilePos.Y + 1), 0xFFAAAAAA);
                  foreach (var item in mapPark.Scenery)
                    draw.AddRectFilled(At(item.Column, item.Row), At(item.Column + 1, item.Row + 1), 0xFF00AA00);
                  foreach (var ride in mapPark.Rides.Where(r => r.Column >= 0))
                    draw.AddRectFilled(At(ride.Column, ride.Row), At(ride.Column + 3, ride.Row + 3), 0xFF0000FF);
                  foreach (var piece in mapPark.TrackPieces)
                    draw.AddRectFilled(At(piece.Column, piece.Row), At(piece.Column + 1, piece.Row + 1), 0xFF00FFFF);
                  ImGui.Dummy(new Vector2(extent, extent));
                }
                ImGui.EndTabItem();
              }
              ImGui.EndTabBar();
            }
            ImGui.End();
            gui.Render();
            if (frames == 2) {
              global::Android.Util.Log.Info("OpenRCT3",
                $"imgui window at {winPos.X},{winPos.Y} size {winSize.X}x{winSize.Y} " +
                $"display {ImGui.GetIO().DisplaySize} glError {gl.GL.GetError()}");
              var dd = ImGui.GetDrawData();
              global::Android.Util.Log.Info("OpenRCT3",
                $"imgui draw: valid={dd.Valid} lists={dd.CmdListsCount} " +
                $"vtx={dd.TotalVtxCount} idx={dd.TotalIdxCount}");
            }
          }
        } else {
          // Fallback while the GDK renderer is unavailable, e.g. on an ES 2 config without VAOs.
          gl.GL.ClearColor(0.10f, 0.16f, 0.24f, 1f);
          gl.GL.Clear(ClearBufferMask.ColorBufferBit);
          gl.RenderQuad();
        }
      } catch (Exception e) {
        global::Android.Util.Log.Error("OpenRCT3", "GDK render failed, falling back to gradient: " + e);
        renderer = null;
        scene = null;
        gl.GL.BindVertexArray(0);
        gl.InitQuad();
      }
      gl.SwapBuffers();
      frames++;
      if (frames == 2) {
        var vp = scene?.Camera.Value;
        global::Android.Util.Log.Info("OpenRCT3",
          $"camera eye={scene?.Camera.Eye} target={scene?.Camera.Target}");
        global::Android.Util.Log.Info("OpenRCT3", $"camera VP={vp}");
        global::Android.Util.Log.Info("OpenRCT3",
          $"gl version={gl.GL.GetStringS(StringName.Version)} error={gl.GL.GetError()}");
      }
      if (frames % 120 == 0)
        global::Android.Util.Log.Info("OpenRCT3",
          $"frame {frames} swapped" +
          (parkClock != null ? $", park {parkClock.Now:MMM d HH:mm}, ticks {parkClock.Ticks}" : "") +
          (parkEconomy != null ? $", cash {parkEconomy.Cash}, months {parkEconomy.MonthsProcessed}" : "") +
          (parkGuests != null ? $", guests {parkGuests.Count}, in {parkGuests.Arrivals}, out {parkGuests.Departures}, spent {parkGuests.GuestSpending}" : "") +
          (parkRating != null ? $", rating {parkRating.Rating:F0}" : ""));
      loop!.PostDelayed(Tick, 16);
    }
    loop.PostDelayed(Tick, 16);
  }

  // Unprojects a screen point and marches the ray into the terrain grid.
  private bool TryPickTile(float screenX, float screenY, out int column, out int row, out float surface) {
    column = row = -1;
    surface = 0;
    var scene = ActiveScene;
    var world = ActiveWorld;
    if (scene == null || world?.Terrain == null || gl == null) {
      global::Android.Util.Log.Info("OpenRCT3",
        $"pick: unavailable scene={scene != null} terrain={world?.Terrain != null} gl={gl != null}");
      return false;
    }
    var ndc = new Vector2((screenX / gl.Width) * 2f - 1f, 1f - (screenY / gl.Height) * 2f);
    var (origin, direction) = scene.Camera.RayThrough(ndc);
    var terrain = world.Terrain;
    global::Android.Util.Log.Info("OpenRCT3",
      $"pick: ndc {ndc} origin {origin} dir {direction} terrain {terrain.Width}x{terrain.Height}");
    var logged = false;
    // Best effort for grazing rays that never cross the surface: keep the tile
    // the ray came closest to, and use it when the gap is small.
    (int Column, int Row, float Surface, float Gap)? nearest = null;
    const float NearestGapLimit = 60f;

    for (var distance = 0f; distance < 4000f; distance += 0.5f) {
      var point = origin + direction * distance;
      var c = (int)MathF.Floor(point.X / OpenRCT3.Simulation.Park.TileSize);
      var r = (int)MathF.Floor(point.Y / OpenRCT3.Simulation.Park.TileSize);
      if (c < 0 || r < 0 || c >= terrain.Width || r >= terrain.Height) continue;
      var highest = 0;
      foreach (var slot in Enum.GetValues<OpenRCT3.Simulation.TerrainCornerSlot>())
        highest = Math.Max(highest, terrain.GetCorner(c, r, slot).Height);
      var h = highest / 100f;
      if (!logged) {
        logged = true;
        global::Android.Util.Log.Info("OpenRCT3", $"pick: first tile {c},{r} at z {point.Z:F1} surface {h:F1} d {distance:F0}");
      }
      if (point.Z > h + 0.5f) {
        var gap = point.Z - h;
        if (nearest == null || gap < nearest.Value.Gap) nearest = (c, r, h, gap);
        continue;
      }
      column = c;
      row = r;
      surface = h;
      return true;
    }
    if (nearest is { } fallback && fallback.Gap <= NearestGapLimit) {
      column = fallback.Column;
      row = fallback.Row;
      surface = fallback.Surface;
      return true;
    }
    return false;
  }

  // Copies the running simulation's state into the park so a save keeps it.
  private void CopyLiveStateToPark() {
    if (gameHost?.Game.World.Park is not { } park) return;
    if (parkEconomy != null) park.UpdateMoney(parkEconomy.Cash, parkEconomy.Loan);
    if (parkClock != null) park.UpdateTime(parkClock.Now);
    if (parkWeather != null) park.Weather.Type = parkWeather.ArchiveType;
    park.UpdateGuests(parkGuests?.Count ?? 0, parkRating?.Rating ?? 0);
    if (parkGuests != null) park.UpdateGuestStates(parkGuests.GuestStates());
    if (parkRides == null) return;
    var states = new int[park.Rides.Count];
    var downTime = new float[park.Rides.Count];
    for (var i = 0; i < states.Length; i++) {
      states[i] = parkRides.IsBroken(i) ? 2 : 0;
      downTime[i] = parkRides.DownTimePercent(i);
    }
    park.UpdateRideStates(states);
    park.UpdateRideDownTime(downTime);
    var prices = new int[park.Rides.Count];
    for (var i = 0; i < prices.Length; i++) prices[i] = park.Rides[i].TicketPrice;
    park.UpdateRidePrices(prices);
    if (rideCars == null) return;
    var distances = new float[park.Rides.Count];
    for (var i = 0; i < distances.Length; i++) distances[i] = rideCars.DistanceAt(i);
    park.UpdateRideDistances(distances);
  }

  // The park file to open: the save chosen last, else the first staged DAT.
  private static string? ChooseParkFile(string install) {
    var current = System.IO.Path.Combine(install, "current_park.txt");
    if (System.IO.File.Exists(current)) {
      var path = System.IO.File.ReadAllText(current).Trim();
      if (path.Length > 0 && System.IO.File.Exists(path)) return path;
    }
    return Directory.GetFiles(install, "*.dat", SearchOption.AllDirectories).FirstOrDefault();
  }

  // Writes the live park to a timestamped DAT under the install's saves folder.
  private void SavePark() {
    if (gameHost?.Game.World.Park is not { } park) return;
    CopyLiveStateToPark();
    try {
      var folder = System.IO.Path.Combine(rct3Install ?? ".", "saves");
      System.IO.Directory.CreateDirectory(folder);
      var path = System.IO.Path.Combine(folder, $"save-{DateTime.Now:yyyyMMdd-HHmmss}.dat");
      park.Save(path);
      global::Android.Util.Log.Info("OpenRCT3", $"saved park to {path}");
    } catch (Exception e) {
      global::Android.Util.Log.Error("OpenRCT3", "save failed: " + e);
    }
  }

  // Reopens the newest save the next time the activity starts.
  private void LoadSave() {
    if (rct3Install == null) return;
    var folder = System.IO.Path.Combine(rct3Install, "saves");
    if (!Directory.Exists(folder)) {
      global::Android.Util.Log.Info("OpenRCT3", "no saves to load");
      return;
    }
    var newest = new DirectoryInfo(folder).GetFiles("*.dat")
      .OrderByDescending(file => file.LastWriteTimeUtc).FirstOrDefault();
    if (newest == null) {
      global::Android.Util.Log.Info("OpenRCT3", "no saves to load");
      return;
    }
    System.IO.File.WriteAllText(
      System.IO.Path.Combine(rct3Install, "current_park.txt"), newest.FullName);
    global::Android.Util.Log.Info("OpenRCT3", $"loading saved park {newest.Name}");
    // Stop the game loop before the activity tears its surface down, then restart
    // around the save so no queued render call lands on a destroyed GUI.
    new Handler(Looper.MainLooper!).Post(() => {
      gameHost?.Stop();
      Recreate();
    });
  }

  // Moves the nearest wandering staff member's patrol area to the tapped path tile.
  private void AssignPatrolAt(float screenX, float screenY) {
    var world = ActiveWorld;
    if (!TryPickTile(screenX, screenY, out var column, out var row, out _) || world?.Park == null) {
      global::Android.Util.Log.Info("OpenRCT3", "patrol: no terrain hit");
      return;
    }
    if (!world.Park.Paths.ContainsKey((column, row))) {
      global::Android.Util.Log.Info("OpenRCT3", $"patrol: {column},{row} is not a path");
      return;
    }
    // The nearest staff member of any kind takes the area.
    var kind = "none";
    var index = -1;
    var bestDistance = int.MaxValue;
    void Consider(string staffKind, IReadOnlyList<(int X, int Y)> positions) {
      for (var i = 0; i < positions.Count; i++) {
        var distance = Math.Abs(positions[i].X - column) + Math.Abs(positions[i].Y - row);
        if (distance >= bestDistance) continue;
        bestDistance = distance;
        kind = staffKind;
        index = i;
      }
    }
    Consider("handyman", parkStaff?.Positions ?? []);
    Consider("guard", parkSecurity?.Positions ?? []);
    Consider("entertainer", parkEntertainers?.Positions ?? []);
    var assigned = kind switch {
      "handyman" => parkStaff?.SetPatrol(index, column, row) ?? false,
      "guard" => parkSecurity?.SetPatrol(index, column, row) ?? false,
      "entertainer" => parkEntertainers?.SetPatrol(index, column, row) ?? false,
      _ => false
    };
    global::Android.Util.Log.Info("OpenRCT3",
      $"patrol at {column},{row}: {kind}#{index} {(assigned ? "assigned" : "none")}");
  }

  // One flat quad per path and water tile, in the park's own colours, so the
  // network and ponds read on the terrain instead of being invisible.
  private void AttachParkGeometry(Scene target, OpenRCT3.Simulation.World loaded) {
    var park = loaded.Park;
    var terrain = loaded.Terrain;
    if (park == null || terrain == null) return;
    List<Vertex> vertices = [];
    List<uint> indices = [];
    const float tile = OpenRCT3.Simulation.Park.TileSize;
    const float half = tile / 2f;
    var slots = Enum.GetValues<OpenRCT3.Simulation.TerrainCornerSlot>();
    void Quad(int column, int row, float z, Vector4 color) {
      var centerX = column * tile + half;
      var centerY = row * tile + half;
      var first = (uint)vertices.Count;
      vertices.Add(new Vertex { Position = new(centerX - half, centerY - half, z), Normal = Vector3.UnitZ, Color = color });
      vertices.Add(new Vertex { Position = new(centerX + half, centerY - half, z), Normal = Vector3.UnitZ, Color = color });
      vertices.Add(new Vertex { Position = new(centerX + half, centerY + half, z), Normal = Vector3.UnitZ, Color = color });
      vertices.Add(new Vertex { Position = new(centerX - half, centerY + half, z), Normal = Vector3.UnitZ, Color = color });
      indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
    }
    foreach (var ((column, row), path) in park.Paths) {
      // The path sits on the highest terrain corner of its tile.
      var highest = 0;
      foreach (var slot in slots) highest = Math.Max(highest, terrain.GetCorner(column, row, slot).Height);
      Quad(column, row, highest / 100f + 0.06f, path.IsQueue
        ? new Vector4(0.72f, 0.6f, 0.32f, 1f)
        : new Vector4(0.6f, 0.55f, 0.48f, 1f));
    }
    // Water pools sit at their own surface height.
    foreach (var (position, pool) in park.WaterTiles)
      Quad(position.X, position.Y, pool.Height / 100f + 0.04f, new Vector4(0.15f, 0.35f, 0.62f, 1f));
    if (vertices.Count == 0) return;
    var mesh = new Mesh(vertices, indices) { Name = "Park" };
    target.Models.Add(new Model(mesh) { Material = new AndroidFlat() });
    global::Android.Util.Log.Info("OpenRCT3",
      $"park geometry: {park.Paths.Count} path tiles, {park.WaterTiles.Count} water tiles");
  }

  // How many rides are currently broken down.
  private int BrokenRideCount() {
    if (parkRides == null || gameHost?.Game.World.Park is not { } park) return 0;
    var broken = 0;
    for (var i = 0; i < park.Rides.Count; i++)
      if (parkRides.IsBroken(i)) broken++;
    return broken;
  }

  // The archive's ride State: 0 is operating, 2 is down; anything else is shown raw.
  private static string RideStateLabel(int state) => state switch {
    0 => "operating",
    2 => "down",
    _ => $"#{state}"
  };

  // Distance between the first two touch pointers.
  private static float PointerDistance(MotionEvent e) =>
    Vector2.Distance(new Vector2(e.GetX(0), e.GetY(0)), new Vector2(e.GetX(1), e.GetY(1)));

  // Whether a screen point lies over a hosted ImGui window or (in the custom
  // path) over the HUD, whose captured state is current at tap time.
  private bool OverUi(float x, float y) {
    foreach (var rect in new[] { editorRect, paletteRect, hudRect, parkInfoRect, guestWindowRect, staffWindowRect })
      if (rect is { } r && x >= r.X && y >= r.Y && x <= r.Z && y <= r.W) return true;
    return gameHost == null && gui != null && ImGui.GetIO().WantCaptureMouse;
  }

  // The hosted original game exposes the same scene and world interfaces as the
  // custom path, so tools fall back to it when the custom ones are not running.
  private OpenCobra.GDK.Scene? ActiveScene => scene ?? gameHost?.Game.Scene;
  private OpenRCT3.Simulation.World? ActiveWorld => world ?? gameHost?.Game.World;

  private void PlacePathAt(float screenX, float screenY) {
    var world = ActiveWorld;
    if (!TryPickTile(screenX, screenY, out var column, out var row, out var surface) || world?.Park == null) {
      global::Android.Util.Log.Info("OpenRCT3", "place path: no terrain hit");
      return;
    }
    var placed = parkEconomy != null
      ? world.Park.TryBuildPath(column, row, world.Terrain!, new OpenRCT3.Simulation.PathTile(), parkEconomy)
      : world.Park.TryPlacePath(column, row, world.Terrain!, new OpenRCT3.Simulation.PathTile());
    global::Android.Util.Log.Info("OpenRCT3",
      $"place path at {column},{row}: {(placed ? "ok" : "rejected")} " +
      $"(paths {world.Park.Paths.Count}, cash {parkEconomy?.Cash ?? 0})");
    if (placed) AddPathMarker(column, row, surface);
  }

  private void PlaceRideAt(float screenX, float screenY) {
    var world = ActiveWorld;
    if (!TryPickTile(screenX, screenY, out var column, out var row, out _) || world?.Park == null) {
      global::Android.Util.Log.Info("OpenRCT3", "place ride: no terrain hit");
      return;
    }
    var type = attractionSymbol.Length > 0 ? attractionSymbol : "test:anr";
    var name = attractionSymbol.Length > 0 ? attractionSymbol : "New Ride";
    var kind = world.Park.KindOf(type);
    var placed = parkEconomy != null
      ? world.Park.TryBuildRide(column, row, parkEconomy, name: name, type: type, kind: kind)
      : world.Park.TryPlaceRide(column, row, name: name, type: type, kind: kind);
    global::Android.Util.Log.Info("OpenRCT3",
      $"place ride at {column},{row}: {(placed ? "ok" : "rejected")} " +
      $"(rides {world.Park.Rides.Count}, cash {parkEconomy?.Cash ?? 0})");
  }

  // Removes the ride or path on the tapped tile.
  private void BulldozeAt(float screenX, float screenY) {
    var world = ActiveWorld;
    if (!TryPickTile(screenX, screenY, out var column, out var row, out _) || world?.Park == null) {
      global::Android.Util.Log.Info("OpenRCT3", "bulldoze: no terrain hit");
      return;
    }
    var removed = world.Park.TryRemoveRide(column, row)
      ? "ride"
      : world.Park.TryRemovePath(column, row) ? "path" : "nothing";
    global::Android.Util.Log.Info("OpenRCT3",
      $"bulldoze at {column},{row}: {removed} (rides {world.Park.Rides.Count}, paths {world.Park.Paths.Count})");
  }

  private void PlaceSceneryAt(float screenX, float screenY) {
    var world = ActiveWorld;
    var scene = ActiveScene;
    if (!TryPickTile(screenX, screenY, out var column, out var row, out var surface) ||
        world?.Park == null || assetIndex == null || sceneryToolSymbol.Length == 0 || scene == null) {
      global::Android.Util.Log.Info("OpenRCT3", "place scenery: no terrain hit or no symbol");
      return;
    }
    var shape = assetIndex.LoadShape(sceneryToolSymbol);
    if (shape == null || shape.Meshes.Count == 0) {
      global::Android.Util.Log.Info("OpenRCT3", $"place scenery: no shape for {sceneryToolSymbol}");
      return;
    }
    if (parkEconomy != null && parkEconomy.Cash < OpenRCT3.Simulation.Park.SceneryCost) {
      global::Android.Util.Log.Info("OpenRCT3", "place scenery: not enough cash");
      return;
    }
    var placement = Matrix4x4.CreateRotationX(MathF.PI / 2) *
      Matrix4x4.CreateTranslation(column * OpenRCT3.Simulation.Park.TileSize,
        row * OpenRCT3.Simulation.Park.TileSize, surface);
    foreach (var sub in shape.Meshes.Take(8)) {
      scene.Models.Add(new Model(BuildMesh(sub)) {
        Material = MaterialFor(sub.Texture),
        Transform = new Transform { Matrix = placement }
      });
    }
    world.Park.Scenery.Add(new OpenRCT3.Simulation.ParkScenery(sceneryToolSymbol, column, row, surface, 0));
    parkEconomy?.Charge(OpenRCT3.Simulation.Park.SceneryCost);
    global::Android.Util.Log.Info("OpenRCT3",
      $"place scenery {sceneryToolSymbol} at {column},{row} " +
      $"(scenery {world.Park.Scenery.Count}, cash {parkEconomy?.Cash ?? 0})");
  }

  // A tap with no tool selects the guest nearest to the camera ray, for the guest panel.
  private void SelectGuestAt(float screenX, float screenY) {
    var scene = ActiveScene;
    var guests = parkGuests?.Guests;
    if (scene == null || guests == null || gl == null) return;
    var ndc = new Vector2((screenX / gl.Width) * 2f - 1f, 1f - (screenY / gl.Height) * 2f);
    var (origin, direction) = scene.Camera.RayThrough(ndc);
    var visible = guests.Where(guest => guest.TileX >= 0).ToList();
    var points = visible.Select(guest => new Vector3(
      guest.TileX * OpenRCT3.Simulation.Park.TileSize,
      guest.TileY * OpenRCT3.Simulation.Park.TileSize, 1f)).ToList();
    var picked = OpenCobra.GDK.RayPicking.NearestPoint(origin, direction, points);
    selectedGuestId = picked >= 0 ? visible[picked].Id : -1;
    global::Android.Util.Log.Info("OpenRCT3",
      $"select guest: tap {screenX:F0},{screenY:F0} -> " +
      $"{(selectedGuestId >= 0 ? selectedGuestId.ToString() : "none")}");
  }

  private void AddPathMarker(int column, int row, float height) {
    if (scene == null) return;
    pathMarkerMesh ??= BuildMarkerMesh(new Vector4(0.9f, 0.9f, 0.95f, 1f));
    pathMarkerMaterial ??= new AndroidFlat();
    scene.Models.Add(new Model(pathMarkerMesh) {
      Material = pathMarkerMaterial,
      Transform = new Transform {
        Matrix = Matrix4x4.CreateTranslation(
          column * OpenRCT3.Simulation.Park.TileSize,
          row * OpenRCT3.Simulation.Park.TileSize,
          height)
      }
    });
  }

  // Drags orbit the camera around its target; with the path tool active a tap places a path tile.
  private const float OrbitRadiansPerPixel = 0.005f;
  private const float TapSlopPixels = 20f;
  // Finger travel that counts as one scroll-wheel notch.
  private const float ScrollPixelsPerNotch = 40f;
  private bool dragging;
  // Distance between two touch pointers while pinching, 0 when not pinching.
  private float pinchDistance;
  private readonly AndroidInputAdapter inputAdapter = new();
  private bool pathTool;
  private bool rideTool;
  private bool bulldozeTool;
  private bool sceneryTool;
  private bool patrolTool;
  private string sceneryToolSymbol = "";
  // The tapped guest, or -1.
  private long selectedGuestId = -1;
  // Last ImGui mouse position logged, for the input diagnostic.
  private Vector2 lastMousePos = new(float.NaN, float.NaN);
  // The sorted unlocked scenery list; rebuilt when a park loads.
  private List<string>? sceneryCatalogCache;
  // The chosen attraction type and its sorted unlocked list.
  private string attractionSymbol = "";
  private List<string>? attractionCatalogCache;
  private bool moved;
  private float downX, downY;
  private float lastTouchX, lastTouchY;
  private Mesh? pathMarkerMesh;
  private Material? pathMarkerMaterial;

  public override bool OnTouchEvent(MotionEvent? e) {
    if (e == null) return base.OnTouchEvent(e);
    // Keep the original input State model in step with the touch stream.
    inputAdapter.OnTouch(e);
    switch (e.ActionMasked) {
      case MotionEventActions.PointerDown:
        pinchDistance = e.PointerCount >= 2 ? PointerDistance(e) : 0;
        break;
      case MotionEventActions.Down:
        dragging = true;
        moved = false;
        pinchDistance = 0;
        downX = lastTouchX = e.GetX();
        downY = lastTouchY = e.GetY();
        gdkWindow?.Mouse.Touch(down: true, e.GetX(), e.GetY());
        break;
      case MotionEventActions.Move when dragging && e.PointerCount >= 2:
        // Two fingers pinch the camera instead of orbiting it.
        var spread = PointerDistance(e);
        if (pinchDistance > 0 && spread > 0)
          ActiveScene?.Camera.Zoom(pinchDistance / spread);
        pinchDistance = spread;
        moved = true;
        break;
      case MotionEventActions.Move when dragging:
        gdkWindow?.Mouse.Touch(down: true, e.GetX(), e.GetY());
        if (MathF.Abs(e.GetX() - downX) > TapSlopPixels || MathF.Abs(e.GetY() - downY) > TapSlopPixels)
          moved = true;
        // A drag over the UI scrolls it; anywhere else it orbits the camera.
        if (OverUi(e.GetX(), e.GetY()) && gui != null) {
          gdkWindow?.Mouse.ScrollBy(0, (e.GetY() - lastTouchY) / ScrollPixelsPerNotch);
        } else {
          ActiveScene?.Camera.Orbit(
            -(e.GetX() - lastTouchX) * OrbitRadiansPerPixel,
            (e.GetY() - lastTouchY) * OrbitRadiansPerPixel);
        }
        lastTouchX = e.GetX();
        lastTouchY = e.GetY();
        break;
      case MotionEventActions.PointerUp:
        pinchDistance = e.PointerCount >= 2 ? PointerDistance(e) : 0;
        break;
      case MotionEventActions.Up:
        dragging = false;
        gdkWindow?.Mouse.Touch(down: false, e.GetX(), e.GetY());
        global::Android.Util.Log.Info("OpenRCT3",
          $"tap up at {e.GetX():F0},{e.GetY():F0}: moved={moved} pathTool={pathTool} " +
          $"capture={gui != null && ImGui.GetIO().WantCaptureMouse} " +
          (gui != null
            ? $"mouse={ImGui.GetIO().MousePos} display={ImGui.GetIO().DisplaySize}"
            : "imgui=null"));
        // The palette is classified here rather than through ImGui input, which
        // intermittently drops taps: its top half selects the camera, the rest the
        // path tool.
        if (!moved && paletteRect is { } palette &&
            e.GetX() >= palette.X && e.GetX() <= palette.Z &&
            e.GetY() >= palette.Y && e.GetY() <= palette.W) {
          pathTool = e.GetY() >= (palette.Y + palette.W) / 2;
          global::Android.Util.Log.Info("OpenRCT3", $"palette tap: pathTool={pathTool}");
          break;
        }
        // A tap (not a drag) outside the HUD places with the active tool.
        if (!moved && !OverUi(e.GetX(), e.GetY())) {
          if (pathTool) PlacePathAt(e.GetX(), e.GetY());
          else if (rideTool) PlaceRideAt(e.GetX(), e.GetY());
          else if (bulldozeTool) BulldozeAt(e.GetX(), e.GetY());
          else if (sceneryTool) PlaceSceneryAt(e.GetX(), e.GetY());
          else if (patrolTool) AssignPatrolAt(e.GetX(), e.GetY());
          else SelectGuestAt(e.GetX(), e.GetY());
        }
        break;
    }

    if (e.ActionMasked is MotionEventActions.Down or MotionEventActions.Move or MotionEventActions.Up
        && gl is { Width: > 0, Height: > 0 }) {
      touchX = e.GetX() / gl.Width;
      touchY = e.GetY() / gl.Height;
      global::Android.Util.Log.Info("OpenRCT3",
        $"touch {e.ActionMasked} at {e.GetX():F0},{e.GetY():F0} -> {touchX:F3},{touchY:F3}");
    }
    return true;
  }

  protected override void OnActivityResult(int requestCode, Result resultCode, global::Android.Content.Intent? data) {
    base.OnActivityResult(requestCode, resultCode, data);
    folderPicker?.OnActivityResult(requestCode, resultCode, data);
  }

  // Hardware and adb keyboards type into the ImGui text fields.
  public override bool OnKeyDown(Keycode keyCode, KeyEvent? e) {
    if (gui != null && KeyCodeToImGui(keyCode) is { } key) gui.KeyDown(key);
    var unicode = e != null ? e.GetUnicodeChar(e.MetaState) : 0;
    if (gui != null && unicode > 0) gui.InputCharacters(char.ConvertFromUtf32(unicode));
    return base.OnKeyDown(keyCode, e) || gui != null;
  }

  public override bool OnKeyUp(Keycode keyCode, KeyEvent? e) {
    if (gui != null && KeyCodeToImGui(keyCode) is { } key) gui.KeyUp(key);
    return base.OnKeyUp(keyCode, e) || gui != null;
  }

  private static Hexa.NET.ImGui.ImGuiKey? KeyCodeToImGui(Keycode keyCode) => keyCode switch {
    Keycode.Del => Hexa.NET.ImGui.ImGuiKey.Backspace,
    Keycode.ForwardDel => Hexa.NET.ImGui.ImGuiKey.Delete,
    Keycode.Enter or Keycode.NumpadEnter => Hexa.NET.ImGui.ImGuiKey.Enter,
    Keycode.Tab => Hexa.NET.ImGui.ImGuiKey.Tab,
    Keycode.DpadLeft => Hexa.NET.ImGui.ImGuiKey.LeftArrow,
    Keycode.DpadRight => Hexa.NET.ImGui.ImGuiKey.RightArrow,
    Keycode.DpadUp => Hexa.NET.ImGui.ImGuiKey.UpArrow,
    Keycode.DpadDown => Hexa.NET.ImGui.ImGuiKey.DownArrow,
    Keycode.MoveHome => Hexa.NET.ImGui.ImGuiKey.Home,
    Keycode.MoveEnd => Hexa.NET.ImGui.ImGuiKey.End,
    _ => null
  };

  public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height) {
    gl?.UpdateSize();
    gdkWindow?.NotifyResize(width, height);
    if (renderer != null) renderer.FramebufferSize = new(width, height);
    global::Android.Util.Log.Info("OpenRCT3",
      $"surface resized {width}x{height} aspect={(height == 0 ? 1f : (float)width / height):F2} " +
      $"renderer={renderer != null}");
  }

  public void SurfaceDestroyed(ISurfaceHolder holder) {
    loop?.RemoveCallbacksAndMessages(null);
    loop = null;
    gameHost?.Dispose();
    gameHost = null;
    renderer?.Dispose();
    renderer = null;
    gui?.Dispose();
    gui = null;
    scene?.Dispose();
    scene = null;
    assetIndex?.Dispose();
    assetIndex = null;
    gdkWindow?.Dispose();
    gdkWindow = null;
    gdkSurface?.Dispose();
    gdkSurface = null;
    gl = null;
  }
}
