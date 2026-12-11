#nullable enable
using System;
using System.Collections.Generic;
using Godot;

namespace WeatherKit;

/// <summary>
/// Picks the next weather, penalising whichever one has been running.
/// </summary>
/// <remarks>
/// The penalty is what stops a weighted roll producing four hours of rain: the longer a
/// weather has been active, the lower its weight for the next draw, floored so it never
/// becomes impossible. A plain weighted roll has no memory and will happily repeat.
/// <para>
/// Pure and node-free — the whole selection is testable against a scripted roll.
/// </para>
/// </remarks>
public sealed class WeatherSelector
{
    /// <summary>Creates one. The first kit object in a process prints the liveness marker.</summary>
    public WeatherSelector() => KitLive.Announce();

    private sealed class Entry
    {
        public int Index;
        public float BaseWeight;
        public float ActiveSeconds;
    }

    private readonly List<Entry> _entries = new();

    /// <summary>How much weight one second of running costs, as a fraction of the base.</summary>
    public float RepeatPenaltyPerSecond { get; set; } = 0.1f;

    /// <summary>Weight floor, so a long-running weather is unlikely rather than impossible.</summary>
    public float MinimumWeight { get; set; } = 0.1f;

    public int Count => _entries.Count;

    /// <summary>Rebuilds the pool from a set of weathers.</summary>
    public void SetPool(IReadOnlyList<WeatherResource> weathers)
    {
        _entries.Clear();
        for (var i = 0; i < weathers.Count; i++)
        {
            if (weathers[i] is null) continue;
            _entries.Add(new Entry { Index = i, BaseWeight = Math.Max(0f, weathers[i].Weight) });
        }
    }

    /// <summary>
    /// Ages the active weather and resets everything else.
    /// </summary>
    /// <remarks>
    /// Resetting the others matters: without it, a weather that ran long an hour ago would
    /// still be penalised now, and the rotation would slowly grind to a halt.
    /// </remarks>
    public void Tick(int activeIndex, double deltaSeconds)
    {
        foreach (var entry in _entries)
            entry.ActiveSeconds = entry.Index == activeIndex
                ? entry.ActiveSeconds + (float)deltaSeconds
                : 0f;
    }

    /// <summary>The effective weight of a weather right now, after any repeat penalty.</summary>
    public float EffectiveWeight(int index)
    {
        foreach (var entry in _entries)
        {
            if (entry.Index != index) continue;
            var penalty = entry.ActiveSeconds * RepeatPenaltyPerSecond;
            return Math.Max(entry.BaseWeight * (1f - penalty), MinimumWeight);
        }
        return 0f;
    }

    /// <summary>
    /// Picks a weather index, or -1 when the pool is empty.
    /// </summary>
    /// <param name="activeIndex">Which weather is running, so it can be penalised.</param>
    /// <param name="roll01">A 0-to-1 sample. Injected so a test can be exact.</param>
    public int Select(int activeIndex, float roll01)
    {
        if (_entries.Count == 0) return -1;

        var total = 0f;
        foreach (var entry in _entries)
            total += entry.Index == activeIndex ? EffectiveWeight(entry.Index) : Math.Max(entry.BaseWeight, 0f);

        if (total <= 0f) return _entries[0].Index;

        var target = Mathf.Clamp(roll01, 0f, 1f) * total;
        var accumulated = 0f;
        foreach (var entry in _entries)
        {
            accumulated += entry.Index == activeIndex
                ? EffectiveWeight(entry.Index)
                : Math.Max(entry.BaseWeight, 0f);
            if (target <= accumulated) return entry.Index;
        }
        return _entries[^1].Index;
    }

    /// <summary>Clears the age on every entry — call when a run restarts.</summary>
    public void ResetAges()
    {
        foreach (var entry in _entries) entry.ActiveSeconds = 0f;
    }
}

/// <summary>Blends two weathers into the snapshot a renderer should use.</summary>
public static class WeatherBlend
{
    // The first use of any kit type prints the liveness marker.
    static WeatherBlend() => KitLive.Announce();

    /// <summary>
    /// Interpolates every visual field. <paramref name="t"/> is clamped, so a caller that
    /// overshoots its transition gets the destination rather than an extrapolated sky.
    /// </summary>
    public static WeatherParams Blend(WeatherResource from, WeatherResource to, float t)
    {
        if (from is null) throw new ArgumentNullException(nameof(from));
        if (to is null) throw new ArgumentNullException(nameof(to));

        var k = Mathf.Clamp(t, 0f, 1f);

        return new WeatherParams
        {
            FogDensity = Mathf.Lerp(from.FogDensity, to.FogDensity, k),
            CloudSpeed = Mathf.Lerp(from.CloudSpeed, to.CloudSpeed, k),
            SmallCloudCover = Mathf.Lerp(from.SmallCloudCover, to.SmallCloudCover, k),
            LargeCloudCover = Mathf.Lerp(from.LargeCloudCover, to.LargeCloudCover, k),
            CloudInnerColour = from.CloudInnerColour.Lerp(to.CloudInnerColour, k),
            CloudOuterColour = from.CloudOuterColour.Lerp(to.CloudOuterColour, k),

            // A weather with no precipitation contributes zero, so rain fades out rather than
            // stopping the instant the weather changes.
            ParticleAmountRatio = Mathf.Lerp(
                from.Precipitation?.AmountRatio ?? 0f,
                to.Precipitation?.AmountRatio ?? 0f, k),

            SkyTopColor = from.SkyTopColor.Lerp(to.SkyTopColor, k),
            SkyHorizonColor = from.SkyHorizonColor.Lerp(to.SkyHorizonColor, k),
            SkyCurve = Mathf.Lerp(from.SkyCurve, to.SkyCurve, k),
            SkyEnergy = Mathf.Lerp(from.SkyEnergy, to.SkyEnergy, k),
            SkyColorModulate = from.SkyColorModulate.Lerp(to.SkyColorModulate, k),

            GroundBottomColor = from.GroundBottomColor.Lerp(to.GroundBottomColor, k),
            GroundHorizonColor = from.GroundHorizonColor.Lerp(to.GroundHorizonColor, k),
            GroundCurve = Mathf.Lerp(from.GroundCurve, to.GroundCurve, k),
            GroundEnergy = Mathf.Lerp(from.GroundEnergy, to.GroundEnergy, k),
        };
    }
}
