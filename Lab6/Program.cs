using System.Text;
using SwarmLab6;

if (args.Contains("--self-test")) { Checks.Run(); return; }
if (args.Contains("--experiments")) { Console.WriteLine(Experiments.Csv(Experiments.Run(42, 5))); return; }
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var gate = new object();
var simulation = new Simulation(new Settings());
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/api/state", () => { lock (gate) return simulation.Snapshot(); });
app.MapPost("/api/reset", IResult (Settings settings) => {
    if (!settings.Valid()) return Results.BadRequest("Некорректные параметры модели");
    lock (gate) { simulation = new Simulation(settings); return Results.Ok(simulation.Snapshot()); }
});
app.MapPost("/api/step", (int? n) => {
    lock (gate) { for (int i = 0; i < Math.Clamp(n ?? 1, 1, 30) && !simulation.Finished; i++) simulation.Step(); return simulation.Snapshot(); }
});
app.MapGet("/api/experiments", (int? seed, int? repeats) => Experiments.Run(seed ?? 42, Math.Clamp(repeats ?? 5, 1, 10)));
app.MapGet("/api/experiments.csv", (int? seed, int? repeats) => Results.File(Encoding.UTF8.GetBytes("\uFEFF" + Experiments.Csv(Experiments.Run(seed ?? 42, Math.Clamp(repeats ?? 5, 1, 10)))), "text/csv; charset=utf-8", "experiments.csv"));
app.Run("http://localhost:5086");
