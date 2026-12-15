// Park Weather
//
// Copyright © 2026 OpenRCT3 Contributors. All rights reserved.

using OpenCobra.GDK.Game;

namespace OpenRCT3.Simulation;

/// <summary>
/// The park's weather as the park file stores it (the Weather object): the current and
/// forecast type, temperatures, wind and how long the current weather has lasted.
/// </summary>
public sealed class ParkWeatherState {
  /// <summary>Current weather type index.</summary>
  public int Type { get; set; }
  /// <summary>Forecast weather type index.</summary>
  public int ForecastType { get; set; }
  /// <summary>Current temperature, in the game's degrees.</summary>
  public int Temperature { get; set; }
  /// <summary>Forecast temperature.</summary>
  public int ForecastTemperature { get; set; }
  /// <summary>How long the current weather has lasted, in game units.</summary>
  public double SequenceDelay { get; set; }
  /// <summary>How long the forecast has lasted, in game units.</summary>
  public double ForecastDelay { get; set; }
  /// <summary>Wind speed.</summary>
  public float WindSpeed { get; set; }
  /// <summary>The scenario's climate index.</summary>
  public int Climate { get; set; }
}

/// <summary>
/// Cycles the park's weather and tells the guest simulation how many guests
/// still feel like coming.
/// </summary>
/// <remarks>
/// Every few in-game hours the sky rolls a new state, usually keeping the
/// current one. Rain and storms keep guests away; sunshine draws them in.
/// </remarks>
public class ParkWeather(ParkClock clock, ParkWeatherState? saved = null) : OpenCobra.GDK.Game.System(PipelinePhase.Update) {
  /// <summary>In-game hours one weather state lasts before it is rolled again.</summary>
  public const double HoursPerState = 3;

  /// <summary>The sky over the park.</summary>
  public enum Kind {
    /// <summary>Clear and bright.</summary>
    Sunny,
    /// <summary>Overcast.</summary>
    Cloudy,
    /// <summary>Steady rain.</summary>
    Rain,
    /// <summary>Heavy rain with thunder.</summary>
    Storm
  }

  private uint random = 0x2545F491;
  private double lastHour = -1;
  private TimeSpan lastGameTime;

  /// <summary>The current weather.</summary>
  public Kind Weather { get; private set; } =
    saved?.Type switch { 1 => Kind.Cloudy, 2 => Kind.Rain, 3 => Kind.Storm, _ => Kind.Sunny };
  /// <summary>The archive's weather type for the current weather, written back on save.</summary>
  public int ArchiveType => Weather switch {
    Kind.Cloudy => 1,
    Kind.Rain => 2,
    Kind.Storm => 3,
    _ => 0
  };
  /// <summary>Temperature carried from the park file.</summary>
  public int Temperature => saved?.Temperature ?? 0;
  /// <summary>How many state changes have happened, for diagnostics.</summary>
  public int Changes { get; private set; }

  /// <summary>Share of the usual guest arrivals the weather allows, 0-1.</summary>
  public double ArrivalFactor => Weather switch {
    Kind.Sunny => 1.0,
    Kind.Cloudy => 0.85,
    Kind.Rain => 0.5,
    Kind.Storm => 0.25,
    _ => 1.0
  };

  /// <summary>Whether the weather shuts the park's rides: storms do, stalls stay open.</summary>
  public bool ClosesRides => Weather == Kind.Storm;

  private uint NextRandom() {
    random ^= random << 13;
    random ^= random >> 17;
    random ^= random << 5;
    return random;
  }

  /// <summary>Rolls the next weather state; usually the current one persists.</summary>
  public void Roll() {
    // Two thirds of the time nothing changes; otherwise move one step along the cycle.
    if (NextRandom() % 3 != 0) return;
    var states = Enum.GetValues<Kind>();
    Weather = states[(Array.IndexOf(states, Weather) + 1) % states.Length];
    Changes++;
  }

  public override void Update(TimeSpan delta) {
    var minutes = (clock.GameTime - lastGameTime).TotalMinutes;
    lastGameTime = clock.GameTime;
    if (minutes <= 0) return;
    var hour = Math.Floor(clock.GameTime.TotalHours / HoursPerState);
    if (hour == lastHour) return;
    lastHour = hour;
    Roll();
  }
}
