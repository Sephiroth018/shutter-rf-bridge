namespace ShutterRfBridge.Weather;

/// <summary>
///     One run of the rain nowcast for one point: the run's reference time and, for each of its consecutive steps from
///     <paramref name="FirstStepTime" /> on, the millimetres per <see cref="StepLength" />, or <see langword="null" />
///     where it has no value.
/// </summary>
public record Nowcast(DateTimeOffset ReferenceTime, DateTimeOffset FirstStepTime, IReadOnlyList<double?> Millimetres)
{
    /// <summary>The nowcast's time resolution.</summary>
    public static readonly TimeSpan StepLength = TimeSpan.FromMinutes(15);

    /// <summary>The time of the step <paramref name="time" /> falls in: rounded down to <see cref="StepLength" />, in UTC.</summary>
    public static DateTimeOffset StepTimeAt(DateTimeOffset time) =>
        new(time.UtcTicks - time.UtcTicks % StepLength.Ticks, TimeSpan.Zero);

    /// <summary>
    ///     The millimetres of the <paramref name="stepCount" /> steps from <paramref name="stepTime" /> on, as far as
    ///     the run covers them.
    /// </summary>
    public IEnumerable<double?> MillimetresFrom(DateTimeOffset stepTime, int stepCount)
    {
        var firstIndex = (int)((stepTime - FirstStepTime) / StepLength);
        return Enumerable.Range(firstIndex, stepCount)
            .Where(index => index >= 0 && index < Millimetres.Count)
            .Select(index => Millimetres[index]);
    }
}
