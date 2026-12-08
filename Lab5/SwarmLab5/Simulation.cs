namespace SwarmLab5;

public class Simulation
{
    public Settings Settings { get; } = new();
    public List<Robot> Robots { get; } = [];
    public List<Obstacle> Obstacles { get; } = [];
    public List<V> Route { get; } = [];
    public string Mode { get; private set; } = "Autonomous";
    public string Strategy { get; private set; } = "WaitForAll";
    public string Scenario { get; private set; } = "Mixed";
    public V Operator { get; private set; } = new(115, 300);
    private V operatorTarget = new(115, 300);
    private double operatorSpeed;
    private int count = 5, nextObstacleId = 1, commonWaypoint;
    private double time, minDistance = double.PositiveInfinity, minObstacle = double.PositiveInfinity;
    private int completedLaps, guardStops;
    private V followGoal = new(115, 300);
    private V[] triangle = [];
    public Simulation() => Reset();

    public void Reset()
    {
        Robots.Clear(); Obstacles.Clear(); Route.Clear(); nextObstacleId = 1; commonWaypoint = completedLaps = guardStops = 0;
        time = 0; minDistance = minObstacle = double.PositiveInfinity;
        Operator = operatorTarget = new(95, 535); operatorSpeed = 0;
        if (Scenario == "Corridor")
        {
            for (int i = 0; i < 5; i++) { AddObstacle(new(385 + 67*i, 165), 43); AddObstacle(new(385 + 67*i, 435), 43); }
            Route.AddRange([new(885,300), new(125,300)]);
        }
        else if (Scenario == "Open") Route.AddRange([new(850,300), new(850,110), new(125,110), new(125,300)]);
        else
        {
            AddObstacle(new(440, 300), 72); AddObstacle(new(690, 165), 62); AddObstacle(new(680, 460), 53);
            Route.AddRange([new(870,300), new(870,100), new(145,100), new(145,490), new(865,490)]);
        }
        for (int i = 0; i < count; i++) Robots.Add(new(i + 1, new(110 + (i / 5) * 65, 300 + ((i % 5) - 2) * 59)));
        RefreshPlans(false);
    }
    private void AddObstacle(V point, double radius)
    {
        Obstacles.Add(new(nextObstacleId++, point, radius));
    }
    public void SetOperator(V p) => operatorTarget = Planner.Bound(p);
    public void Apply(Command c)
    {
        switch (c.Action)
        {
            case "reset": Reset(); break;
            case "count": count = Math.Clamp(c.Count ?? count, 1, 15); Reset(); break;
            case "scenario": if (c.Value is "Open" or "Mixed" or "Corridor") { Scenario = c.Value; Reset(); } break;
            case "mode": if (c.Value is "Autonomous" or "VelocityGuided" or "Follow") Mode = c.Value; break;
            case "strategy":
                if (c.Value is "Selfish" or "First" or "WaitForAll")
                { commonWaypoint = Robots.FirstOrDefault(r => r.Active)?.Waypoint ?? 0; Strategy = c.Value; foreach (var r in Robots) r.Waypoint = commonWaypoint; } break;
            case "toggle":
                var robot = Robots.FirstOrDefault(r => r.Id == c.Id);
                if (robot != null) { robot.Active = !robot.Active; robot.Velocity = default; robot.Plan = null; robot.Waypoint = commonWaypoint; robot.Memory.Clear(); }
                break;
            case "addObstacle":
                if (c.Point is V p && p.IsFinite)
                {
                    p = Planner.Bound(p); double radius = 30;
                    if (Robots.All(r => V.Distance(r.Position, p) > radius + Planner.RobotRadius + Planner.Safety) && V.Distance(Operator, p) > radius + 12)
                        AddObstacle(p, radius);
                } break;
            case "removeObstacle": if (c.Point is V q && q.IsFinite) { var o = Obstacles.OrderBy(o => V.Distance(o.Center,q)).FirstOrDefault(); if (o != null && V.Distance(o.Center,q) < o.Radius + 12) Obstacles.Remove(o); } break;
            case "parameter": if (c.Number is double v && double.IsFinite(v))
                switch (c.Value)
                {
                    case "communication": Settings.Communication = Math.Clamp(v, 80, 650); break;
                    case "mirrorDistance": Settings.MirrorDistance = Math.Clamp(v, 65, 300); break;
                    case "collisionDistance": Settings.CollisionDistance = Math.Clamp(v, 25, 55); break;
                    case "sensorRange": Settings.SensorRange = Math.Clamp(v, 100, 400); break;
                    case "speed": Settings.Speed = Math.Clamp(v, 25, 145); break;
                } break;
            case "clearTrails": foreach (var r in Robots) { r.Trail.Clear(); r.Trail.Add(r.Position); } break;
        }
        RefreshPlans(false);
    }
    private void Observe(Robot r)
    {
        foreach (var o in Obstacles)
        {
            if (V.Distance(r.Position, o.Center) - o.Radius > Settings.SensorRange) continue;
            if (!r.Memory.TryGetValue(o.Id, out var obs)) r.Memory[o.Id] = new(o, time);
            else { obs.Obstacle = o; obs.Count = Math.Min(100, obs.Count + 1); obs.LastSeen = time; }
        }
        foreach (var (id, obs) in r.Memory.ToArray())
            if (time - obs.LastSeen > 1 && --obs.Count <= 0) r.Memory.Remove(id);
    }
    private void RefreshPlans(bool observe)
    {
        var active = Robots.Where(r => r.Active).ToArray();
        V centroid = active.Length == 0 ? Operator : active.Aggregate(default(V), (a,r) => a+r.Position) / active.Length;
        V axis = (centroid - Operator).Unit; if (axis.Length < .5) axis = new(-1,0);
        followGoal = Planner.Bound(Operator + axis * Settings.FollowDistance);
        triangle = [Operator, followGoal + axis.Perp * (Settings.FollowBase/2), followGoal - axis.Perp * (Settings.FollowBase/2)];
        // Ensure counterclockwise orientation for the point-in-triangle test.
        if (V.Cross(triangle[1]-triangle[0],triangle[2]-triangle[0]) < 0) (triangle[1],triangle[2]) = (triangle[2],triangle[1]);
        foreach (var r in active)
        {
            if (observe) Observe(r);
            var peers = active.Where(q => q.Id != r.Id && V.Distance(q.Position,r.Position) <= Settings.Communication)
                .Select(q => new Peer(q.Id,q.Position)).ToList();
            if (Mode != "Autonomous" && V.Distance(Operator, r.Position) <= Settings.Communication) peers.Add(new(0, Operator, true));
            // Failed robots no longer transmit; proximity sensor detects their stationary bodies.
            var known = r.Memory.Values.Where(o => o.Count >= 3).Select(o => o.Obstacle).ToList();
            known.AddRange(Robots.Where(q => !q.Active && V.Distance(q.Position,r.Position) <= Settings.SensorRange)
                .Select(q => new Obstacle(-q.Id,q.Position,Planner.RobotRadius)));
            V goal = Mode == "Follow" ? followGoal : Route[r.Waypoint];
            double factor = Mode == "VelocityGuided" ? Math.Clamp(operatorSpeed / Settings.Speed, 0, 1)
                : Mode == "Follow" && Geometry.Contains(triangle,r.Position) ? 0 : 1;
            r.Plan = Planner.Compute(r, peers, known, goal, Settings, factor);
        }
    }
    private void UpdateWaypoints()
    {
        if (Mode == "Follow") return;
        var active = Robots.Where(r => r.Active).ToArray(); if (active.Length == 0) return;
        bool Near(Robot r) => V.Distance(r.Position, Route[r.Waypoint]) <= Settings.ArrivalDistance;
        if (Strategy == "Selfish")
        {
            foreach (var r in active) if (Near(r)) { r.Waypoint = (r.Waypoint+1)%Route.Count; if (r.Waypoint==0 && r.Id==active[0].Id) completedLaps++; }
            return;
        }
        var reached = active.Where(Near).Select(r=>r.Id).ToHashSet();
        if (Strategy == "WaitForAll")
        {
            bool changed;
            do { changed = false; foreach (var r in active.Where(r=>!reached.Contains(r.Id)))
                if (active.Any(q=>reached.Contains(q.Id) && V.Distance(q.Position,r.Position)<=Math.Min(Settings.ChainDistance,Settings.Communication)))
                    changed |= reached.Add(r.Id);
            } while (changed);
        }
        if (Strategy == "First" ? reached.Count > 0 : reached.Count == active.Length)
        {
            commonWaypoint = (commonWaypoint+1)%Route.Count; if (commonWaypoint==0) completedLaps++;
            foreach (var r in Robots) r.Waypoint = commonWaypoint;
        }
    }
    public void Advance(double dt)
    {
        if (dt <= 0) return;
        time += dt;
        V opDelta = operatorTarget - Operator;
        V opStep = opDelta.Unit * Math.Min(opDelta.Length, 130 * dt);
        V nextOp = Operator + opStep;
        if (Obstacles.All(o => Geometry.SegmentDistance(Operator,nextOp,o.Center) >= o.Radius+10)
            && Robots.All(r => Geometry.SegmentDistance(Operator,nextOp,r.Position) >= 20)) Operator = nextOp;
        operatorSpeed = V.Distance(opStep, default) / dt;
        if (Operator != nextOp) operatorSpeed = 0;
        RefreshPlans(true);
        var next = Robots.Select(r=>r.Position).ToArray();
        for (int i=0;i<Robots.Count;i++)
        {
            var r=Robots[i]; if (!r.Active || r.Plan is not Plan plan) continue;
            V delta = plan.Reference-r.Position;
            V candidate=Planner.Bound(r.Position+delta.Unit*Math.Min(delta.Length,Math.Min(delta.Length*3,Settings.Speed*plan.SpeedFactor)*dt));
            // Separate simulator physics guard (not a central planner): stop physical penetration.
            if (Obstacles.Any(o=>Geometry.SegmentDistance(r.Position,candidate,o.Center)<o.Radius+Planner.RobotRadius)
                || Mode != "Autonomous" && Geometry.SegmentDistance(r.Position,candidate,Operator)<20)
            { guardStops++; continue; }
            next[i]=candidate;
        }
        for (int pass=0;pass<Robots.Count;pass++)
        {
            bool changed=false;
            for (int i=0;i<Robots.Count;i++) for (int j=i+1;j<Robots.Count;j++)
            {
                V a=Robots[i].Position-Robots[j].Position, b=next[i]-next[j];
                if (Geometry.SegmentDistance(a,b,default)>=2*Planner.RobotRadius-1e-7) continue;
                if (next[i]!=Robots[i].Position || next[j]!=Robots[j].Position)
                { next[i]=Robots[i].Position; next[j]=Robots[j].Position; changed=true; guardStops++; }
            }
            if (!changed) break;
        }
        for (int i=0;i<Robots.Count;i++)
        {
            var r=Robots[i]; r.Velocity=(next[i]-r.Position)/dt; r.Position=next[i];
            if (r.Active && V.Distance(r.Trail[^1],r.Position)>3) { r.Trail.Add(r.Position); if (r.Trail.Count>850) r.Trail.RemoveAt(0); }
            for (int j=i+1;j<Robots.Count;j++) minDistance=Math.Min(minDistance,V.Distance(r.Position,next[j]));
            foreach (var o in Obstacles) minObstacle=Math.Min(minObstacle,V.Distance(r.Position,o.Center)-o.Radius-Planner.RobotRadius);
        }
        UpdateWaypoints(); RefreshPlans(false);
    }
    public object State() => new { width=Planner.Width,height=Planner.Height,mode=Mode,strategy=Strategy,scenario=Scenario, settings=Settings,
        @operator=Operator, operatorTarget, operatorSpeed, followGoal, triangle, route=Route, commonWaypoint, obstacles=Obstacles,
        robots=Robots.Select(r=>new {r.Id,r.Position,r.Active,r.Waypoint,r.Trail,r.Velocity,r.Plan,known=r.Memory.Values.Where(o=>o.Count>=3).Select(o=>o.Obstacle.Id).ToArray()}).ToArray(),
        metrics=new {time,completedLaps,guardStops,minDistance=double.IsFinite(minDistance)?minDistance:(double?)null,minObstacle=double.IsFinite(minObstacle)?minObstacle:(double?)null} };
}
