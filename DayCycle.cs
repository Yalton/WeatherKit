#nullable enable
using System;
using Godot;

namespace WeatherKit;

/// <summary>
/// A clock: advances time of day, rolls the day over, and answers what o'clock it is.
/// </summary>
/// <remarks>
/// Pure and node-free. Time is kept in seconds within a day of arbitrary length, and every
/// consumer question is answered as a **normalised day fraction** rather than a clock time —
/// which is what lets the same sunrise thresholds work for a 24-minute day and a 24-hour one.
/// </remarks>
public sealed class DayCycle
{
    /// <summary>Length of one in-game day, in in-game seconds.</summary>
    public float DayDuration { get; set; } = 86400f;

    /// <summary>How many in-game seconds pass per real second.</summary>
    public float TimeScale { get; set; } = 100f;

    /// <summary>Current time within the day, in in-game seconds.</summary>
    public float TimeOfDay { get; private set; }

    /// <summary>Current day number.</summary>
    public int Day { get; private set; } = 1;

    /// <summary>Time of day as a 0-to-1 fraction. This is what every other system should read.</summary>
    public float DayFraction => DayDuration <= 0f ? 0f : TimeOfDay / DayDuration;

    public DayCycle(float dayDuration = 86400f, float timeScale = 100f,
                    float startTime = 0f, int startDay = 1)
    {
        KitLive.Announce();
        DayDuration = dayDuration;
        TimeScale = timeScale;
        Day = Math.Max(1, startDay);
        TimeOfDay = DayDuration <= 0f ? 0f : Mathf.PosMod(startTime, DayDuration);
    }

    /// <summary>
    /// Advances the clock. Returns true on the tick the day rolled over.
    /// </summary>
    public bool Advance(double delta)
    {
        if (DayDuration <= 0f) return false;

        var previous = TimeOfDay;
        TimeOfDay = Mathf.PosMod(TimeOfDay + (float)delta * TimeScale, DayDuration);

        // Wrapping is how a day ends: the new time is behind the old one.
        if (TimeOfDay >= previous) return false;
        Day++;
        return true;
    }

    /// <summary>Hour in 24-hour form.</summary>
    public int Hour => (int)(DayFraction * 24f) % 24;

    /// <summary>Minute past the hour.</summary>
    public int Minute
    {
        get
        {
            var totalHours = DayFraction * 24f;
            return (int)((totalHours - MathF.Floor(totalHours)) * 60f);
        }
    }

    /// <summary>`HH:MM`.</summary>
    public string FormattedTime => $"{Hour:D2}:{Minute:D2}";

    /// <summary>
    /// Jumps to the next day, landing at <paramref name="startFraction"/> through it.
    /// </summary>
    /// <returns>The in-game seconds skipped, so a caller can age anything that was waiting.</returns>
    /// <remarks>
    /// Defaults to a quarter through the day — roughly 6am — because a sleep that drops the
    /// player at midnight is not the rest they asked for.
    /// </remarks>
    public float SkipToNextDay(float startFraction = 0.25f)
    {
        var remaining = DayDuration - TimeOfDay;
        var landing = Mathf.Clamp(startFraction, 0f, 0.999f) * DayDuration;

        Day++;
        TimeOfDay = landing;
        return remaining + landing;
    }

    /// <summary>Sets the day directly. Days below 1 are ignored.</summary>
    public void SetDay(int day)
    {
        if (day >= 1) Day = day;
    }
}

/// <summary>
/// Sun colour, light energy and day/night ambience mix, from a normalised day fraction.
/// </summary>
/// <remarks>
/// The thresholds are day <em>fractions</em>, not clock times. That is the detail that makes
/// this reusable: sunrise at 0.2 means "a fifth of the way through the day" whatever the day's
/// length, so the same settings survive changing `DayDuration` from twenty minutes to an hour.
/// </remarks>
public sealed class SunModel
{
    /// <summary>Creates one. The first kit object in a process prints the liveness marker.</summary>
    public SunModel() => KitLive.Announce();

    public float SunriseStart { get; set; } = 0.2f;
    public float SunrisePeak { get; set; } = 0.25f;
    public float SunsetStart { get; set; } = 0.75f;
    public float SunsetEnd { get; set; } = 0.8f;

    public Color SunriseSunsetColor { get; set; } = new(1f, 0.6f, 0.3f);
    public Color MiddayColor { get; set; } = new(1f, 1f, 1f);
    public Color NightColor { get; set; } = new(0.05f, 0.05f, 0.1f);

    /// <summary>Day fraction at which the ambience crossfade begins.</summary>
    public float AmbienceDayThreshold { get; set; } = 0.3f;

    /// <summary>Day fraction at which it completes.</summary>
    public float AmbienceNightThreshold { get; set; } = 0.7f;

    /// <summary>Sun colour at this point in the day.</summary>
    public Color SunColor(float dayFraction)
    {
        if (dayFraction < SunriseStart || dayFraction > SunsetEnd) return NightColor;

        if (dayFraction < SunrisePeak)
            return SunriseSunsetColor.Lerp(MiddayColor, InverseLerp(SunriseStart, SunrisePeak, dayFraction));

        if (dayFraction < SunsetStart) return MiddayColor;

        return MiddayColor.Lerp(SunriseSunsetColor, InverseLerp(SunsetStart, SunsetEnd, dayFraction));
    }

    /// <summary>True while the sun is up.</summary>
    public bool IsDaytime(float dayFraction) =>
        dayFraction >= SunriseStart && dayFraction <= SunsetEnd;

    /// <summary>
    /// Sun rotation about the X axis, so the light sweeps the sky once per day.
    /// </summary>
    public static float SunPitch(float dayFraction) => dayFraction * Mathf.Tau + Mathf.Pi * 0.5f;

    /// <summary>Volume for the daytime ambience bed, 0 to 1.</summary>
    public float DayAmbienceVolume(float dayFraction) =>
        1f - NightAmbienceVolume(dayFraction);

    /// <summary>Volume for the nighttime bed, 0 to 1. The two always sum to 1.</summary>
    public float NightAmbienceVolume(float dayFraction)
    {
        var span = AmbienceNightThreshold - AmbienceDayThreshold;
        if (Mathf.IsZeroApprox(span)) return dayFraction >= AmbienceNightThreshold ? 1f : 0f;
        return Mathf.Clamp((dayFraction - AmbienceDayThreshold) / span, 0f, 1f);
    }

    private static float InverseLerp(float from, float to, float value) =>
        Mathf.IsEqualApprox(from, to) ? 0f : Mathf.Clamp((value - from) / (to - from), 0f, 1f);
}
