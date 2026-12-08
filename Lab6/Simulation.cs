namespace SwarmLab6;

public sealed record Settings(int Swarms = 4, int Drones = 5, double Payload = 65, int Fires = 4,
    int Seed = 42, string Strategy = "adaptive", double Communication = 420, int MaxTime = 900)
{
    public bool Valid() => Swarms is >= 1 and <= 12 && Drones is >= 2 and <= 16 && Payload is >= 5 and <= 500
        && Fires is >= 1 and <= 10 && Strategy is "adaptive" or "levy" or "brownian" && Communication is >= 20 and <= 1000 && MaxTime is >= 60 and <= 3600;
}
public readonly record struct Vec(double X, double Y)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public double Length => Math.Sqrt(X * X + Y * Y);
    [System.Text.Json.Serialization.JsonIgnore]
    public Vec Unit => Length > 1e-9 ? this / Length : new(0, 0);
    public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec operator *(Vec a, double s) => new(a.X * s, a.Y * s);
    public static Vec operator /(Vec a, double s) => new(a.X / s, a.Y / s);
    public static Vec Polar(double angle, double r) => new(Math.Cos(angle) * r, Math.Sin(angle) * r);
    public double Distance(Vec b) => (this - b).Length;
}
public sealed class Fire(int id, Vec center, double a, double b, double flame)
{
    public int Id { get; } = id;
    public Vec Center { get; } = center;
    public double A { get; private set; } = a;
    public double B { get; private set; } = b;
    public double Flame { get; } = flame;
    public double Intensity => 259.833 * Math.Pow(Flame, 2.174);
    public double Spread => Intensity / (18600 * 4);
    // The handout does not specify Rw(I); this is a configurable pedagogical approximation.
    public double WaterPerArea => 1.2 * (0.32 + Intensity / 1800.0);
    public double Area => Math.PI * A * B;
    public bool Out => A <= 0;
    public int? DetectedAt { get; set; }
    public int? ExtinguishedAt { get; set; }
    public int? Owner { get; set; }
    public double Forecast(int seconds) => Math.PI * (A + Spread * seconds) * (B + Spread * seconds);
    public double DistanceToFire(Vec p)
    {
        var d = p - Center;
        if (d.Length < 1e-9) return 0;
        double angle = Math.Atan2(d.Y, d.X);
        double radius = 1 / Math.Sqrt(Math.Pow(Math.Cos(angle) / A, 2) + Math.Pow(Math.Sin(angle) / B, 2));
        return Math.Max(0, d.Length - radius);
    }
    public void Grow() { if (!Out) { A += Spread; B += Spread; } }
    public void Suppress(double water, int time)
    {
        if (Out || water <= 0) return;
        double remaining = Math.Max(0, Area - water / WaterPerArea);
        if (remaining < 1e-7) { A = B = 0; ExtinguishedAt = time; return; }
        double scale = Math.Sqrt(remaining / Area); A *= scale; B *= scale;
    }
}
public sealed class Drone(int id, Vec position, double water)
{
    public int Id { get; } = id;
    public Vec Position { get; set; } = position;
    public double Water { get; set; } = water;
    public double Temperature { get; set; }
    public Vec Gradient { get; set; }
    public double DeltaTemperature { get; set; }
    public Vec Velocity { get; set; }
}
public sealed class Swarm(int id, List<Drone> drones)
{
    public int Id { get; } = id;
    public List<Drone> Drones { get; } = drones;
    public Vec Center => Drones.Aggregate(new Vec(), (sum, d) => sum + d.Position) / Drones.Count;
    public double Water => Drones.Sum(d => d.Water);
    public int? Target { get; set; }
    public string Mode { get; set; } = "search";
    public Vec Waypoint { get; set; }
    public bool HasWaypoint { get; set; }
    public double Heading { get; set; }
    public double StepLength { get; set; }
    public double Mu { get; set; } = 1;
    public int? Leader { get; set; }
    public double GradientPeak { get; set; } = 1e-9;
}
public sealed class Simulation
{
    public const double Width = 800, Height = 500, Speed = 7, Radius = 23, Flow = 2.5, Sigma = 32, Threshold = .72;
    public Settings Config { get; }
    public List<Fire> Fires { get; } = [];
    public List<Swarm> Swarms { get; } = [];
    public List<string> Events { get; } = [];
    public int Time { get; private set; }
    public int Auctions { get; private set; }
    public int Helpers { get; private set; }
    public double UsedWater { get; private set; }
    public double InitialWater => Config.Swarms * Config.Drones * Config.Payload;
    public bool Finished => Fires.All(f => f.Out) || Swarms.All(s => s.Water < 1e-8) || Time >= Config.MaxTime;
    private readonly Random random;
    public Simulation(Settings config)
    {
        if (!config.Valid()) throw new ArgumentException("Invalid settings");
        Config = config; random = new Random(config.Seed ^ 0x34753);
        var layout = new Random(config.Seed);
        for (int i = 0; i < config.Fires; i++)
        {
            Vec p = new(0, 0);
            for (int attempt = 0; attempt < 300; attempt++)
            {
                p = new(95 + layout.NextDouble() * 610, 85 + layout.NextDouble() * 330);
                if (Fires.All(f => f.Center.Distance(p) > 85)) break;
            }
            Fires.Add(new Fire(i + 1, p, 10 + layout.NextDouble() * 6, 6 + layout.NextDouble() * 4, .9 + layout.NextDouble() * .65));
        }
        for (int i = 0; i < config.Swarms; i++)
        {
            // Fixed spawn sequence across experiments; more swarms add more starting points.
            var p = new Vec(400, 250) + Vec.Polar(i * 2.39996323, 160);
            var ds = Enumerable.Range(0, config.Drones).Select(j => new Drone(j + 1, p + Offset(j, config.Drones), config.Payload)).ToList();
            Swarms.Add(new Swarm(i + 1, ds));
        }
        foreach (var s in Swarms) foreach (var d in s.Drones) d.Temperature = Temperature(d.Position, false);
        Log($"Старт: {config.Swarms} роев, {config.Fires} очагов, {InitialWater:F0} кг воды.");
    }
    private static Vec Offset(int i, int count) => Vec.Polar(i * Math.Tau / count, Radius);
    private static Vec Clamp(Vec p, double margin = 0) => new(Math.Clamp(p.X, margin, Width - margin), Math.Clamp(p.Y, margin, Height - margin));
    private void Log(string text) { Events.Insert(0, $"{Time,4} с | {text}"); if (Events.Count > 120) Events.RemoveAt(Events.Count - 1); }
    private double Temperature(Vec p, bool unknownOnly)
    {
        double t = 20;
        foreach (var f in Fires.Where(f => !f.Out && (!unknownOnly || f.DetectedAt is null)))
        {
            double d = f.DistanceToFire(p);
            t += 90 * Math.Exp(-d * d / (2 * 95 * 95));
        }
        return t;
    }
    private void Sense(Swarm s)
    {
        foreach (var d in s.Drones)
        {
            var p = d.Position;
            double t = Temperature(p, false);
            d.DeltaTemperature = t - d.Temperature; d.Temperature = t;
            // Estimate residual temperature gradient from local samples, excluding already mapped sources.
            d.Gradient = new Vec((Temperature(p + new Vec(2, 0), true) - Temperature(p - new Vec(2, 0), true)) / 4,
                (Temperature(p + new Vec(0, 2), true) - Temperature(p - new Vec(0, 2), true)) / 4);
        }
    }
    private void Detect(Swarm s)
    {
        foreach (var f in Fires.Where(f => !f.Out && f.DetectedAt is null))
        {
            if (!s.Drones.Any(d => Math.Exp(-Math.Pow(f.DistanceToFire(d.Position), 2) / (2 * Sigma * Sigma)) > Threshold)) continue;
            f.DetectedAt = Time; f.Owner = s.Id; Log($"Рой {s.Id} обнаружил очаг {f.Id} ({f.Area:F0} м²).");
        }
    }
    private double Gaussian() => Math.Sqrt(-2 * Math.Log(Math.Max(1e-12, random.NextDouble()))) * Math.Cos(Math.Tau * random.NextDouble());
    private double Levy() => Math.Clamp(12 / Math.Pow(Math.Max(1e-9, random.NextDouble()), 1 / 1.5), 12, 150);
    private void Search(Swarm s)
    {
        var leader = s.Drones.MaxBy(d => d.Gradient.Length)!;
        s.Leader = leader.Id;
        s.GradientPeak = Math.Max(s.GradientPeak, leader.Gradient.Length);
        s.Mu = 1 / (1 + 1.2 * leader.Gradient.Length / s.GradientPeak);
        bool adaptive = Config.Strategy == "adaptive";
        bool detailed = adaptive && s.Drones.Max(d => Temperature(d.Position, true)) >= 35;
        bool phaseChanged = s.Mode != (detailed ? "detail" : "search");
        s.Mode = detailed ? "detail" : "search";
        // Refresh on arrival, when switching phase, or when thermal information changes direction strongly.
        if (!s.HasWaypoint || phaseChanged || s.Center.Distance(s.Waypoint) < 7 || (detailed && leader.Gradient.Length > .02 &&
            (s.Waypoint - s.Center).Unit.Distance(leader.Gradient.Unit) > .85))
        {
            double angle = random.NextDouble() * Math.Tau;
            double length = Config.Strategy == "brownian" || detailed ? Math.Clamp(Math.Abs(Gaussian()) * 22, 8, 50) : Levy();
            if (adaptive)
            {
                double heat = Math.Max(0, Temperature(leader.Position, true) - 20);
                if (leader.Gradient.Length > .025)
                {
                    double halfAngle = (Math.PI / 2) / (1 + Math.Exp(-10 * heat / 90));
                    angle = Math.Atan2(leader.Gradient.Y, leader.Gradient.X) + (random.NextDouble() * 2 - 1) * halfAngle;
                }
                length = Math.Max(8, length * s.Mu);
            }
            s.Waypoint = Clamp(s.Center + Vec.Polar(angle, length), Radius + 2);
            if (s.Center.Distance(s.Waypoint) < 3) s.Waypoint = Clamp(s.Center + Vec.Polar(angle + Math.PI, 35), Radius + 2);
            s.HasWaypoint = true; s.Heading = angle; s.StepLength = length;
        }
        Move(s, s.Waypoint);
    }
    private void Move(Swarm s, Vec target)
    {
        Vec center = s.Center;
        Vec delta = target - center;
        Vec next = Clamp(center + delta.Unit * Math.Min(Speed, delta.Length), Radius + 2);
        // Snapshot-based formation tracking; the ring has spacing >= 8.9 m for <=16 agents.
        for (int i = 0; i < s.Drones.Count; i++)
        {
            var d = s.Drones[i];
            Vec error = next + Offset(i, s.Drones.Count) - d.Position;
            Vec velocity = error.Unit * Math.Min(Speed, error.Length);
            d.Velocity = d.Velocity * .15 + velocity * .85;
            if (d.Velocity.Length > error.Length) d.Velocity = error;
            d.Position = Clamp(d.Position + d.Velocity);
        }
    }
    private int Eta(Swarm s, Fire f) => (int)Math.Ceiling(s.Center.Distance(f.Center) / (Speed * .85));
    private double Completion(Swarm s, Fire f) => Eta(s, f) + Math.Min(s.Water, f.Area * f.WaterPerArea) / (Flow * s.Drones.Count(d => d.Water > 1e-8));
    private void Assign(Swarm s, Fire f) { s.Target = f.Id; s.Mode = "travel"; s.HasWaypoint = false; }
    private void Allocate()
    {
        foreach (var f in Fires.Where(f => !f.Out && f.DetectedAt is not null).OrderBy(f => f.DetectedAt).ThenBy(f => f.Id))
        {
            var team = Swarms.Where(s => s.Target == f.Id && s.Water > 1e-8).ToList();
            var free = Swarms.Where(s => s.Target is null && s.Water > 1e-8).ToList();
            if (team.Count == 0)
            {
                var origin = Swarms.First(s => s.Id == f.Owner);
                var owner = free.Where(s => s.Id == origin.Id || s.Center.Distance(origin.Center) <= Config.Communication).OrderBy(s => s.Id == origin.Id ? 0 : 1).ThenBy(s => Completion(s, f)).FirstOrDefault();
                if (owner is null) continue;
                Assign(owner, f); team.Add(owner); free.Remove(owner); f.Owner = owner.Id;
                Log($"Рой {owner.Id} назначен на очаг {f.Id}.");
            }
            var lead = team.FirstOrDefault(s => s.Id == f.Owner) ?? team[0];
            double available = team.Sum(s => s.Water);
            int eta = team.Max(s => Eta(s, f));
            double required = f.Forecast(eta) * f.WaterPerArea;
            if (available >= required) continue;
            // Local emergency auction. Busy swarms are not preempted; retry each tick.
            var candidates = free.Where(s => s.Center.Distance(lead.Center) <= Config.Communication)
                .OrderBy(s => Completion(s, f)).ThenBy(s => s.Id).ToList();
            if (candidates.Count == 0) continue;
            Auctions++; Log($"Торги очага {f.Id}: нужно {required:F0} кг, в команде {available:F0} кг.");
            foreach (var candidate in candidates)
            {
                Assign(candidate, f); team.Add(candidate); Helpers++;
                available += candidate.Water; eta = Math.Max(eta, Eta(candidate, f)); required = f.Forecast(eta) * f.WaterPerArea;
                Log($"Рой {candidate.Id} принят: ETA {Eta(candidate, f)} с, запас {candidate.Water:F0} кг.");
                if (available >= required) break;
            }
        }
    }
    public void Step()
    {
        if (Finished) return;
        Time++;
        foreach (var f in Fires) f.Grow();
        foreach (var s in Swarms)
        {
            if (s.Water <= 1e-8) { s.Target = null; s.Mode = "empty"; continue; }
            if (s.Target is int id && Fires.First(f => f.Id == id).Out) { s.Target = null; s.HasWaypoint = false; }
            Sense(s); Detect(s);
        }
        Allocate();
        foreach (var s in Swarms.Where(s => s.Water > 1e-8))
        {
            if (s.Target is not int id) { Search(s); continue; }
            var f = Fires.First(f => f.Id == id);
            if (f.Out) { s.Target = null; s.HasWaypoint = false; Search(s); continue; }
            if (s.Center.Distance(f.Center) > 5) { s.Mode = "travel"; Move(s, f.Center); }
            else s.Mode = "fight";
        }
        foreach (var f in Fires.Where(f => !f.Out))
        {
            var team = Swarms.Where(s => s.Target == f.Id && s.Mode == "fight").ToList();
            var drones = team.SelectMany(s => s.Drones).Where(d => d.Water > 1e-8).ToList();
            double max = drones.Sum(d => Math.Min(Flow, d.Water));
            double required = f.Area * f.WaterPerArea;
            double fraction = max > 0 ? Math.Min(1, required / max) : 0;
            double spent = 0;
            foreach (var d in drones) { double amount = Math.Min(Flow, d.Water) * fraction; d.Water -= amount; spent += amount; }
            UsedWater += spent; f.Suppress(spent, Time);
            if (f.Out) Log($"Очаг {f.Id} потушен. Участвовали рои: {string.Join(", ", team.Select(s => s.Id))}.");
        }
        foreach (var s in Swarms)
        {
            if (s.Water <= 1e-8) { s.Target = null; s.Mode = "empty"; }
            else if (s.Target is int id && Fires.First(f => f.Id == id).Out) { s.Target = null; s.Mode = "search"; s.HasWaypoint = false; }
        }
        if (Finished) Log(Fires.All(f => f.Out) ? "Все очаги ликвидированы." : "Моделирование завершено: исчерпаны ресурсы или время.");
    }
    public object Snapshot() => new { time = Time, finished = Finished, config = Config, width = Width, height = Height,
        initialWater = InitialWater, usedWater = UsedWater, auctions = Auctions, helpers = Helpers,
        fires = Fires.Select(f => new { f.Id, f.Center, f.A, f.B, f.Area, f.Out, f.DetectedAt, f.ExtinguishedAt, f.WaterPerArea, f.Spread }).ToArray(),
        swarms = Swarms.Select(s => new { s.Id, s.Center, s.Water, s.Mode, s.Target, s.Waypoint, s.HasWaypoint, s.Mu, s.StepLength, s.Leader,
            drones = s.Drones.Select(d => new { d.Id, d.Position, d.Water, d.Temperature, d.DeltaTemperature, gradient = d.Gradient.Length }).ToArray() }).ToArray(), events = Events.ToArray() };
}
