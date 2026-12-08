using SwarmLab5;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var simulation = new Simulation();
var gate = new object();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/api/state", () => { lock (gate) return simulation.State(); });
app.MapPost("/api/tick", (TickRequest request) =>
{
    lock (gate)
    {
        if (request.Operator is V p && p.IsFinite) simulation.SetOperator(p);
        if (request.Run) simulation.Advance(Math.Clamp(double.IsFinite(request.Dt) ? request.Dt : 0, 0, .1));
        return simulation.State();
    }
});
app.MapPost("/api/command", (Command request) =>
{
    lock (gate)
    {
        simulation.Apply(request);
        return simulation.State();
    }
});
app.Run();

public record TickRequest(double Dt, bool Run, V? Operator);
