namespace AkuWM.Tests;

/// <summary>
/// Waits for a condition with a deadline, for tests whose subject runs on a
/// thread of its own.
/// </summary>
/// <remarks>
/// A fixed delay followed by an assert measured the scheduler, not the code:
/// on a loaded CI runner (two cores, the rest of the suite in parallel) a
/// thread that was started may not run for hundreds of milliseconds, and an
/// idle loop beat once in 200 ms (CI 2026-09-30). The deadline is generous
/// because it costs nothing when the code is right: the wait ends the moment
/// the condition holds.
/// </remarks>
internal static class Eventually
{
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);

    public static async Task<bool> Holds(Func<bool> condition, TimeSpan? deadline = null)
    {
        long until = System.Diagnostics.Stopwatch.GetTimestamp()
            + (long)((deadline ?? Deadline).TotalSeconds * System.Diagnostics.Stopwatch.Frequency);
        while (!condition())
        {
            if (System.Diagnostics.Stopwatch.GetTimestamp() >= until)
            {
                return condition();
            }

            await Task.Delay(10);
        }

        return true;
    }
}
