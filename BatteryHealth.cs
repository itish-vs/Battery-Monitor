using System.Management;
using System.Diagnostics;

namespace BatteryMonitor;

internal static class BatteryHealth
{
    // Call on a worker thread only. Cache result (including unsupported) per session.
    public static int? Read()
    {
        try
        {
            var design = ReadCapacities("BatteryStaticData", "DesignedCapacity");
            var full = ReadCapacities("BatteryFullChargedCapacity", "FullChargedCapacity");
            long totalDesign = 0, totalFull = 0;
            foreach (var pair in design)
                if (full.TryGetValue(pair.Key, out long capacity))
                {
                    totalDesign += pair.Value;
                    totalFull += capacity;
                }
            return totalDesign > 0 ? (int)Math.Clamp(Math.Round(100.0 * totalFull / totalDesign), 0, 100) : null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            return null;
        }
    }

    private static Dictionary<string, long> ReadCapacities(string table, string property)
    {
        var values = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        using var search = new ManagementObjectSearcher(@"root\WMI", $"SELECT InstanceName, {property} FROM {table}",
            new System.Management.EnumerationOptions { ReturnImmediately = true, Rewindable = false, Timeout = TimeSpan.FromSeconds(5) });
        using var results = search.Get();
        foreach (ManagementObject item in results)
            using (item)
            {
                string? name = item["InstanceName"] as string;
                long capacity = Convert.ToInt64(item[property]);
                if (!string.IsNullOrEmpty(name) && capacity > 0 && capacity < uint.MaxValue) values[name] = capacity;
            }
        return values;
    }
}

internal sealed class ChargeEstimator
{
    private int? startPercent;
    private long startMs, lastIncreaseMs;
    private int? previousPercent, estimate;
    public void Reset() { startPercent = previousPercent = estimate = null; startMs = lastIncreaseMs = 0; }

    public int? Update(BatterySnapshot snapshot)
    {
        if (!snapshot.Charging || snapshot.Percent is not int percent) { Reset(); return null; }
        long now = Environment.TickCount64;
        if (startPercent == null || percent < previousPercent.GetValueOrDefault())
        {
            startPercent = previousPercent = percent;
            startMs = lastIncreaseMs = now;
            estimate = null;
            return null;
        }
        if (percent > previousPercent.GetValueOrDefault()) lastIncreaseMs = now;
        previousPercent = percent;
        long elapsed = now - startMs;
        int gained = percent - startPercent.Value;
        if (elapsed >= 300_000 && gained > 0)
        {
            double seconds = elapsed / 1000.0 / gained * (100 - percent);
            estimate = (int)Math.Clamp(seconds, 0, 7 * 24 * 3600);
            // Rebase periodically so old charging rates do not dominate.
            if (elapsed >= 900_000) { startPercent = percent; startMs = now; }
        }
        if (now - lastIncreaseMs >= 900_000) { estimate = null; startPercent = percent; startMs = now; }
        return estimate;
    }
}
