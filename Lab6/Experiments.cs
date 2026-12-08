using System.Globalization;
namespace SwarmLab6;

public sealed record ExperimentRow(string Scenario, string Strategy, int Swarms, int Drones, double Payload, int Repeats,
    double Detected, double Extinguished, double MeanDetectionTime, double MeanExtinguishTime, double RemainingArea, double UsedWater, double SuccessPercent, double Helpers);
public static class Experiments
{
    public static ExperimentRow[] Run(int seed, int repeats)
    {
        var baseline = new Settings();
        var cases = new (string Name, Settings Config)[] {
            ("Адаптивный (база)", baseline), ("Полёт Леви", baseline with { Strategy = "levy" }),
            ("Броуновский", baseline with { Strategy = "brownian" }),
            ("2 роя", baseline with { Swarms = 2 }), ("6 роев", baseline with { Swarms = 6 }),
            ("3 БПЛА в рое", baseline with { Drones = 3 }), ("8 БПЛА в рое", baseline with { Drones = 8 }),
            ("35 кг на БПЛА", baseline with { Payload = 35 }), ("100 кг на БПЛА", baseline with { Payload = 100 })
        };
        return cases.Select(c => {
            var runs = Enumerable.Range(0, repeats).Select(i => {
                var sim = new Simulation(c.Config with { Seed = unchecked(seed + i) });
                while (!sim.Finished) sim.Step(); return sim;
            }).ToArray();
            // Penalize missing detections/extinguishments at the fixed observation horizon.
            return new ExperimentRow(c.Name, c.Config.Strategy, c.Config.Swarms, c.Config.Drones, c.Config.Payload, repeats,
                runs.Average(s => s.Fires.Count(f => f.DetectedAt.HasValue)), runs.Average(s => s.Fires.Count(f => f.Out)),
                runs.Average(s => s.Fires.Average(f => f.DetectedAt ?? c.Config.MaxTime)),
                runs.Average(s => s.Fires.Average(f => f.ExtinguishedAt ?? c.Config.MaxTime)),
                runs.Average(s => s.Fires.Sum(f => f.Area)), runs.Average(s => s.UsedWater),
                100 * runs.Count(s => s.Fires.All(f => f.Out)) / (double)repeats, runs.Average(s => s.Helpers));
        }).ToArray();
    }
    public static string Csv(ExperimentRow[] rows) => "scenario;strategy;swarms;drones;payload;repeats;detected;extinguished;detection_time_penalized;extinguish_time_penalized;remaining_area;used_water;success_percent;helpers\n" +
        string.Join("\n", rows.Select(r => FormattableString.Invariant($"{r.Scenario};{r.Strategy};{r.Swarms};{r.Drones};{r.Payload};{r.Repeats};{r.Detected:F2};{r.Extinguished:F2};{r.MeanDetectionTime:F2};{r.MeanExtinguishTime:F2};{r.RemainingArea:F2};{r.UsedWater:F2};{r.SuccessPercent:F2};{r.Helpers:F2}")));
}
public static class Checks
{
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
    public static void Run()
    {
        var f = new Fire(1, new Vec(10, 10), 10, 8, 1);
        var a = f.Area; f.Grow(); Assert(f.Area > a, "Fire must grow");
        f.Suppress(f.Area * f.WaterPerArea / 2, 1); Assert(f.Area > 0 && !f.Out, "Partial suppression");
        f.Suppress(f.Area * f.WaterPerArea, 2); Assert(f.Out && f.ExtinguishedAt == 2, "Complete suppression");
        var sim = new Simulation(new Settings(Swarms: 4, Drones: 5, Payload: 65, Fires: 1));
        var same = new Simulation(sim.Config);
        Assert(sim.Fires[0].Center == same.Fires[0].Center, "Reproducible map");
        // Force a known local task to exercise auction and water use deterministically.
        var fire = sim.Fires[0]; fire.DetectedAt = 0; fire.Owner = 1;
        fire.Grow();
        while (!sim.Finished) {
            sim.Step();
            Assert(Math.Abs(sim.InitialWater - sim.UsedWater - sim.Swarms.Sum(s => s.Water)) < 1e-5, "Water conservation");
            Assert(sim.Swarms.SelectMany(s => s.Drones).All(d => d.Water >= -1e-8 && d.Position.X >= 0 && d.Position.X <= Simulation.Width && d.Position.Y >= 0 && d.Position.Y <= Simulation.Height), "Bounds and nonnegative water");
        }
        Assert(sim.UsedWater > 0, "Suppression must use water");
        var auction = new Simulation(new Settings(Swarms: 4, Drones: 3, Payload: 10, Fires: 1, Communication: 1000));
        auction.Fires[0].DetectedAt = 0; auction.Fires[0].Owner = 1; auction.Step();
        Assert(auction.Auctions > 0 && auction.Helpers > 0, "Emergency auction must recruit help");
        Console.WriteLine("SELF-TEST PASS");
    }
}
