#nullable enable
using Godot;
using Godot.Collections;

namespace WeatherKit;

/// <summary>
/// Runs the clock and the weather rotation, and reports what the sky should look like.
/// </summary>
/// <remarks>
/// The director <b>decides</b>; it does not render. It emits the current blend and the time of
/// day, and a consumer applies them to whatever sky it has. That split is deliberate — see the
/// README — because the shader parameter names in the source belonged to one specific sky
/// shader that a module cannot ship.
/// <para>
/// It does drive a <see cref="DirectionalLight3D"/> and a <see cref="WorldEnvironment"/>'s
/// ambient terms when you give it them, since those are engine types rather than project ones.
/// </para>
/// </remarks>
[GlobalClass]
public partial class WeatherDirector : Node
{
    /// <summary>Emitted every frame with the current blended sky parameters.</summary>
    [Signal] public delegate void WeatherChangedEventHandler();

    /// <summary>Emitted when the rotation picks a different weather.</summary>
    [Signal] public delegate void WeatherTypeChangedEventHandler(int weatherIndex);

    /// <summary>Emitted every frame with the normalised day fraction.</summary>
    [Signal] public delegate void TimeOfDayChangedEventHandler(float dayFraction);

    /// <summary>Emitted when the day rolls over.</summary>
    [Signal] public delegate void DayChangedEventHandler(int day);

    /// <summary>Emitted by <see cref="SkipToNextDay"/>.</summary>
    [Signal] public delegate void DaySkippedEventHandler(int day, float startFraction);

    [Export] public Array<WeatherResource> Weathers { get; set; } = new();

    [ExportGroup("Clock")]
    [Export] public float DayDuration { get; set; } = 86400f;
    [Export] public float TimeScale { get; set; } = 100f;
    [Export] public float StartTime { get; set; } = 40000f;
    [Export] public int StartDay { get; set; } = 1;
    [Export] public int StartWeather { get; set; }

    [ExportGroup("Day/Night thresholds (day fractions, not clock times)")]
    [Export(PropertyHint.Range, "0,1")] public float SunriseStart { get; set; } = 0.2f;
    [Export(PropertyHint.Range, "0,1")] public float SunrisePeak { get; set; } = 0.25f;
    [Export(PropertyHint.Range, "0,1")] public float SunsetStart { get; set; } = 0.75f;
    [Export(PropertyHint.Range, "0,1")] public float SunsetEnd { get; set; } = 0.8f;

    [ExportGroup("Lighting")]
    [Export] public Color SunriseSunsetColor { get; set; } = new(1f, 0.6f, 0.3f);
    [Export] public Color MiddayColor { get; set; } = new(1f, 1f, 1f);
    [Export] public Color NightColor { get; set; } = new(0.05f, 0.05f, 0.1f);

    /// <summary>Optional — driven when supplied.</summary>
    [Export] public DirectionalLight3D? Sun { get; set; }

    /// <summary>Optional — ambient light and background energy are driven when supplied.</summary>
    [Export] public WorldEnvironment? Environment { get; set; }

    /// <summary>The clock.</summary>
    public DayCycle Cycle { get; private set; } = new();

    /// <summary>Sun colour and ambience mix.</summary>
    public SunModel Sun_ { get; private set; } = new();

    /// <summary>The weather rotation.</summary>
    public WeatherSelector Selector { get; } = new();

    /// <summary>The blend emitted this frame.</summary>
    public WeatherParams? Current { get; private set; }

    public int CurrentWeatherIndex { get; private set; }
    public int NextWeatherIndex { get; private set; }

    private float _weatherLength;
    private float _weatherElapsed;
    private readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        KitLive.Announce();
        _rng.Randomize();

        Cycle = new DayCycle(DayDuration, TimeScale, StartTime, StartDay);
        Sun_ = new SunModel
        {
            SunriseStart = SunriseStart,
            SunrisePeak = SunrisePeak,
            SunsetStart = SunsetStart,
            SunsetEnd = SunsetEnd,
            SunriseSunsetColor = SunriseSunsetColor,
            MiddayColor = MiddayColor,
            NightColor = NightColor,
        };

        var pool = new System.Collections.Generic.List<WeatherResource>();
        foreach (var weather in Weathers) if (weather is not null) pool.Add(weather);
        Selector.SetPool(pool);

        if (Weathers.Count == 0) return;

        CurrentWeatherIndex = Mathf.Clamp(StartWeather, 0, Weathers.Count - 1);
        NextWeatherIndex = CurrentWeatherIndex;
        RollWeatherLength();
        EmitSignal(SignalName.WeatherTypeChanged, CurrentWeatherIndex);
    }

    public override void _Process(double delta)
    {
        if (Weathers.Count == 0) return;

        var scaled = delta * TimeScale;

        if (Cycle.Advance(delta)) EmitSignal(SignalName.DayChanged, Cycle.Day);

        _weatherElapsed += (float)scaled;
        Selector.Tick(CurrentWeatherIndex, scaled);

        if (_weatherElapsed >= _weatherLength) AdvanceWeather();

        var fraction = Cycle.DayFraction;
        ApplyLighting(fraction);

        Current = WeatherBlend.Blend(
            Weathers[CurrentWeatherIndex], Weathers[NextWeatherIndex],
            _weatherLength <= 0f ? 1f : _weatherElapsed / _weatherLength);

        EmitSignal(SignalName.WeatherChanged);
        EmitSignal(SignalName.TimeOfDayChanged, fraction);
    }

    /// <summary>Chooses the next weather and restarts the transition.</summary>
    public void AdvanceWeather()
    {
        var picked = Selector.Select(CurrentWeatherIndex, _rng.Randf());
        if (picked < 0) return;

        CurrentWeatherIndex = NextWeatherIndex;
        NextWeatherIndex = picked;
        _weatherElapsed = 0f;
        RollWeatherLength();
        Selector.ResetAges();

        EmitSignal(SignalName.WeatherTypeChanged, NextWeatherIndex);
    }

    /// <summary>Jumps to the next day, ageing the current weather by the time skipped.</summary>
    public void SkipToNextDay(float startFraction = 0.25f)
    {
        var skipped = Cycle.SkipToNextDay(startFraction);
        _weatherElapsed += skipped;
        if (_weatherElapsed >= _weatherLength) AdvanceWeather();

        EmitSignal(SignalName.DayChanged, Cycle.Day);
        EmitSignal(SignalName.DaySkipped, Cycle.Day, startFraction);
    }

    private void RollWeatherLength()
    {
        var weather = Weathers[NextWeatherIndex];
        _weatherLength = Mathf.Lerp(weather.MinDurationSeconds, weather.MaxDurationSeconds, _rng.Randf());
        if (_weatherLength <= 0f) _weatherLength = 1f;   // never divide by zero when blending
    }

    private void ApplyLighting(float fraction)
    {
        var colour = Sun_.SunColor(fraction);

        if (Sun is not null)
        {
            Sun.GlobalRotation = new Vector3(SunModel.SunPitch(fraction), 0f, 0f);
            Sun.LightEnergy = 1f - fraction;
            Sun.LightColor = colour;
        }

        if (Environment?.Environment is not { } env) return;
        env.AmbientLightColor = colour;
        env.AmbientLightSkyContribution = fraction;
        env.BackgroundEnergyMultiplier = 1f - fraction * 0.9f;
    }
}
