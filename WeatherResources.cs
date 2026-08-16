#nullable enable
using Godot;
using Godot.Collections;

namespace WeatherKit;

/// <summary>Precipitation particles for a weather, and how heavy they fall.</summary>
[GlobalClass]
public partial class PrecipitationResource : Resource
{
    [Export] public PackedScene? Particles { get; set; }

    /// <summary>Feeds a `GpuParticles3D.AmountRatio`. Blended between weathers.</summary>
    [Export(PropertyHint.Range, "0,1")] public float AmountRatio { get; set; } = 1f;
}

/// <summary>A looping ambience bed.</summary>
[GlobalClass]
public partial class AmbientAudioResource : Resource
{
    [Export] public PackedScene? AmbientAudio { get; set; }
    [Export(PropertyHint.Range, "0,1")] public float Volume { get; set; } = 1f;
}

/// <summary>A one-shot effect spawned near the camera at random intervals — lightning, a
/// gust, a distant rumble.</summary>
[GlobalClass]
public partial class WeatherEffectResource : Resource
{
    [Export] public PackedScene? Scene { get; set; }
    [Export] public float MinFrequencySeconds { get; set; } = 5f;
    [Export] public float MaxFrequencySeconds { get; set; } = 15f;
    [Export] public float MinCameraDistance { get; set; } = 10f;
    [Export] public float MaxCameraDistance { get; set; } = 50f;

    /// <summary>Seconds before an effect instance is freed if it never reports completion.</summary>
    [Export] public float FallbackLifetimeSeconds { get; set; } = 10f;
}

/// <summary>A named sky palette, for seasonal variation.</summary>
[GlobalClass]
public partial class SkyColourResource : Resource
{
    [Export] public Color SkyColour { get; set; } = new(0.3f, 0.5f, 0.7f);
    [Export] public Color HorizonColour { get; set; } = new(0.65f, 0.75f, 0.85f);
    [Export] public Color GroundColour { get; set; } = new(0.35f, 0.65f, 0.85f);
    [Export] public float CloudBrightness { get; set; } = 1f;
}

/// <summary>One weather: how long it lasts, how likely it is, and how the sky looks.</summary>
[GlobalClass]
public partial class WeatherResource : Resource
{
    [ExportGroup("General")]
    [Export] public int Id { get; set; }
    [Export] public string WeatherName { get; set; } = string.Empty;
    [Export] public float MinDurationSeconds { get; set; } = 40f;
    [Export] public float MaxDurationSeconds { get; set; } = 100f;

    /// <summary>Base selection weight, before the repeat penalty.</summary>
    [Export(PropertyHint.Range, "0,1")] public float Weight { get; set; } = 1f;

    [ExportGroup("Clouds")]
    [Export] public float CloudSpeed { get; set; } = 0.001f;
    [Export(PropertyHint.Range, "0,1")] public float SmallCloudCover { get; set; } = 0.5f;
    [Export(PropertyHint.Range, "0,1")] public float LargeCloudCover { get; set; } = 0.5f;
    [Export] public Color CloudInnerColour { get; set; } = new(1f, 1f, 1f);
    [Export] public Color CloudOuterColour { get; set; } = new(0.5f, 0.5f, 0.5f);

    [ExportGroup("Sky")]
    [Export] public Color SkyTopColor { get; set; } = new(0.385f, 0.454f, 0.55f);
    [Export] public Color SkyHorizonColor { get; set; } = new(0.646f, 0.656f, 0.67f);
    [Export] public float SkyCurve { get; set; } = 0.15f;
    [Export] public float SkyEnergy { get; set; } = 1f;
    [Export] public Color SkyColorModulate { get; set; } = new(1f, 1f, 1f);

    [ExportGroup("Ground")]
    [Export] public Color GroundBottomColor { get; set; } = new(0.2f, 0.169f, 0.133f);
    [Export] public Color GroundHorizonColor { get; set; } = new(0.646f, 0.656f, 0.67f);
    [Export] public float GroundCurve { get; set; } = 0.02f;
    [Export] public float GroundEnergy { get; set; } = 1f;

    [ExportGroup("Effects")]
    [Export] public PrecipitationResource? Precipitation { get; set; }
    [Export] public Array<WeatherEffectResource> SpecialEffects { get; set; } = new();
    [Export] public AmbientAudioResource? AmbienceDay { get; set; }
    [Export] public AmbientAudioResource? AmbienceNight { get; set; }
    [Export] public float FogDensity { get; set; }
}

/// <summary>A weather and how likely it is within a season.</summary>
[GlobalClass]
public partial class WeatherOccurrenceResource : Resource
{
    [Export] public WeatherResource? Weather { get; set; }
    [Export(PropertyHint.Range, "0,1")] public float ProbabilityRatio { get; set; } = 1f;
}

/// <summary>A season: which weathers occur, for how many days, under which palette.</summary>
[GlobalClass]
public partial class SeasonResource : Resource
{
    [Export] public string SeasonId { get; set; } = string.Empty;
    [Export] public string SeasonName { get; set; } = string.Empty;
    [Export] public Array<WeatherOccurrenceResource> Weathers { get; set; } = new();
    [Export] public float DurationInDays { get; set; } = 10f;
    [Export] public SkyColourResource? SkyColourDaytime { get; set; }
    [Export] public SkyColourResource? SkyColourNight { get; set; }
    [Export] public Curve? DayNightCycleCurve { get; set; }
}

/// <summary>
/// A blended snapshot of two weathers — what the sky should look like right now.
/// </summary>
/// <remarks>
/// This is what the director emits. Applying it is the consumer's job: the shader parameter
/// names in the source were specific to one sky shader that a module cannot ship. See the
/// README.
/// </remarks>
public sealed class WeatherParams
{
    public float CloudSpeed;
    public float SmallCloudCover;
    public float LargeCloudCover;
    public Color CloudInnerColour;
    public Color CloudOuterColour;
    public float FogDensity;
    public float ParticleAmountRatio;

    public Color SkyTopColor;
    public Color SkyHorizonColor;
    public float SkyCurve;
    public float SkyEnergy;
    public Color SkyColorModulate;

    public Color GroundBottomColor;
    public Color GroundHorizonColor;
    public float GroundCurve;
    public float GroundEnergy;
}
