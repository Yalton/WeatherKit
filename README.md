# WeatherKit (Godot C# addon)

Weather rotation and a day/night cycle for Godot 4 / C#: weighted weather
selection that resists repeating itself, blended sky parameters, and a sun and
ambience model driven by normalised day fractions rather than clock times.

Dependency-free — only `using Godot` and `System`.

**Read the scope note before installing.** This ships the schema and the cycle;
it does not ship rain. See below.

## Files

| File | Role |
|------|------|
| `WeatherResources.cs` | The seven `Resource` types, plus `WeatherParams`. |
| `DayCycle.cs` | `DayCycle` (the clock) and `SunModel` (sun colour, ambience mix). |
| `WeatherSelector.cs` | `WeatherSelector` (rotation) and `WeatherBlend` (interpolation). |
| `WeatherDirector.cs` | The `Node` that runs it and emits signals. |
| `KitLive.cs` | Prints the `[WeatherKit] live` marker once per process. |

No `Log.cs`: the only output is the one-time liveness marker.

## Install

```bash
git submodule add git@repo.billbert.co:artifactory/WeatherKit.git addons/WeatherKit
```

Submodule only: do not copy or edit the kit's files. If you already committed the
folder inline, `git rm -r --cached addons/WeatherKit` first; `git submodule add`
refuses a path that is already in the index.

## Wiring

No autoload. Add a `WeatherDirector` node to your level (or create it in code),
point it at the sun and environment, and give it your weather resources:

```csharp
using Godot;
using WeatherKit;

public partial class World : Node3D
{
    [Export] public WeatherResource Clear { get; set; } = null!;
    [Export] public WeatherResource Rain { get; set; } = null!;

    public override void _Ready()
    {
        var director = new WeatherDirector
        {
            DayDuration = 1200f,
            Sun = GetNode<DirectionalLight3D>("Sun"),
            Environment = GetNode<WorldEnvironment>("WorldEnvironment"),
        };
        director.Weathers.Add(Clear);
        director.Weathers.Add(Rain);
        director.DayChanged += day => GD.Print($"day {day}");
        AddChild(director);   // its _Ready prints "[WeatherKit] live" once
    }
}
```

Running the game prints `[WeatherKit] live` once, when the first director
becomes ready or the first `DayCycle`, `SunModel` or `WeatherSelector` is
created.

## Scope — what you do and do not get

You get: the resource schema, the clock, the sun and ambience model, the weighted
rotation with its repeat penalty, and the blend between two weathers.

You do **not** get a sky. The source drove one specific sky shader by name —
`smallCloudCover`, `sky_top_color`, `ground_curve` and a dozen more — and a module
cannot ship someone else's shader. So the director **emits** `WeatherParams` and
you apply them:

```csharp
director.WeatherChanged += () =>
{
    var p = director.Current!;
    _skyMaterial.SetShaderParameter("my_cloud_cover", p.LargeCloudCover);
    _skyMaterial.SetShaderParameter("my_sky_top",     p.SkyTopColor);
    _environment.Environment.VolumetricFogDensity = p.FogDensity;
    _rain.AmountRatio = p.ParticleAmountRatio;
};
```

That is also how the source's own `weather_changed` signal was meant to be used —
it just applied the parameters itself as well.

You also do not get particles or ambience audio. Those are authored content: the
resources carry `PackedScene` and audio references, and you supply them.

## API

```csharp
using WeatherKit;

// Usually configured in the inspector; here in code for clarity.
var director = new WeatherDirector
{
    DayDuration = 1200f,      // a 20-minute day
    TimeScale = 1f,
    StartTime = 300f,         // start at dawn
    Sun = $DirectionalLight3D,
    Environment = $WorldEnvironment,
};
director.Weathers.Add(clearResource);
director.Weathers.Add(rainResource);

director.DayChanged += day => Calendar.Advance(day);
director.TimeOfDayChanged += f => Hud.SetClock(director.Cycle.FormattedTime);
director.WeatherTypeChanged += i => GD.Print($"now {director.Weathers[i].WeatherName}");

// Sleeping.
director.SkipToNextDay();
```

The pieces work standalone too — `DayCycle`, `SunModel`, `WeatherSelector` and
`WeatherBlend` have no node dependencies and are all directly testable.

## Design notes

**Day/night thresholds are day *fractions*, not clock times.** Sunrise at `0.2`
means "a fifth of the way through the day". That is the single detail that makes
this reusable: change `DayDuration` from twenty minutes to an hour and every
threshold still means what it meant. Preserved from the source, which had it
right.

**The rotation penalises whatever has been running.** A plain weighted roll has no
memory and will happily give you four hours of rain. Weight decays with time
active and is floored, so a long spell becomes unlikely rather than impossible.

**Switching weather resets the *other* weathers' penalties.** Without that, a
weather that ran long an hour ago would still be penalised now, and the rotation
would slowly grind to a halt.

**Ambience volumes always sum to 1.** The crossfade never dips into silence in the
middle, which is what two independently clamped curves would do. The demo asserts
it across the whole day.

**A weather with no precipitation contributes zero rain**, so rain fades out
across a transition rather than stopping the instant the weather changes.

**Blend `t` is clamped.** A caller whose transition overshoots gets the
destination sky, not an extrapolated one.

## Porting caveats

Hand-ported from GDScript: `Crypticism/Subsystems/WeatherSystem/` —
`WeatherController.gd` (474 lines), `WeatherEffectManager.gd` (79), and seven
resource types. The catalog rated its coupling as **none found** — no singletons,
no `res://` strings, everything through `@export` — and that held.

- **The decisions were split out of the node.** `DayCycle`, `SunModel`,
  `WeatherSelector` and `WeatherBlend` are plain classes; the source had all of it
  inside one `Node` with `_process`, so none of it could be tested. 57 assertions
  now run headless.
- **Sky shader application was dropped, deliberately.** `update_sky_parameters`
  set fifteen named parameters on one project's sky material. Those names are not
  portable; `WeatherParams` carries the values instead.
- **`WeatherEffectManager` was left behind.** It spawns `PackedScene` one-shots at
  random angles around the camera on per-effect timers. The logic is trivial; what
  made it work was a dozen authored particle scenes, which a module cannot ship.
  `WeatherEffectResource` keeps the schema so you can rebuild it in about forty
  lines.
- **Audio player management was left behind.** The source instantiated ambience
  scenes as children and set `volume_db`. `SunModel.DayAmbienceVolume` /
  `NightAmbienceVolume` give you the mix; wiring it to players is four lines and
  depends on your bus layout.
- **⚠ A behaviour was fixed: `set_weather` could silently do nothing.** The source
  rolled a new weather and, if it happened to match the current one, returned
  early *without resetting the weather timer* — so it would re-roll on the very
  next frame, and keep doing so until it drew something different. Here the
  rotation always advances and re-rolls its duration.
- **Durations are in seconds, not tens of thousands.** The source's defaults
  (`minDuration = 40000`) were in the same units as its 86400-second day, which
  reads as milliseconds until you work it out. Same behaviour, saner defaults.
- **`SeasonResource` and `SkyColourResource` are carried but unused by the
  director.** The source declared them and never wired them in — seasons were
  designed and not finished. They are here because the schema is the reusable
  part and you may want to finish it; nothing in the module reads them.
- **A zero-length day and identical crossfade thresholds no longer divide by
  zero.** Neither was reachable in the source's fixed configuration.

## Provenance

From `Crypticism/Subsystems/WeatherSystem/`, the second of two GDScript hand-ports
in `CATALOG.md`, and deployed three times across one fork lineage
(`CryptidCrusaders`, `astralpath`). Promoted because no C# project in the
back-catalog has weather or a day/night cycle at all.

The catalog's own judgment note was that about half this subsystem's value is
authored content a module cannot carry. That was right, and this README says so
up front rather than letting you find out after installing.
