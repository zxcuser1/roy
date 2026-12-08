using SwarmLab5;

int passed = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name); passed++;
}
var settings = new Settings();
var robot = new Robot(1,new V(200,300));
var plan = Planner.Compute(robot, [], [], new V(800,300), settings, 1);
Check(plan.Mirrors.Count == 4 && plan.Cell.Count == 4, "isolated robot: bounded Voronoi cell");
Check(Geometry.Contains(plan.Cell, plan.Reference) && plan.Reference.X > robot.Position.X, "attraction inside own cell");
Check(Math.Abs(Geometry.RayLimit(plan.Cell,robot.Position,new V(1,0))-settings.MirrorDistance/2)<1e-6,"ray intersection");
plan = Planner.Compute(robot, [new Peer(2,new V(235,300))], [],new V(800,300),settings,1);
Check(plan.Spacers.Count == 1 && plan.Repulsion is V && plan.Beta == 0, "spacer and repulsion at close distance");
Check(plan.Reference.X < robot.Position.X && Geometry.Contains(plan.Cell,plan.Reference), "repulsion inside cell");
plan = Planner.Compute(robot, [], [new Obstacle(1,new V(280,300),32)],new V(800,300),settings,1);
Check(plan.Cones.Count==1 && plan.Cones[0].Blocking && plan.SpeedFactor==.5, "blocked collision cone and reduced speed");
Check(Geometry.Contains(plan.Cell,plan.Reference) && Geometry.SegmentDistance(robot.Position,plan.Reference,new V(280,300))>=48-1e-6,"avoidance inside cell and outside obstacle");
var sim = new Simulation();
sim.Apply(new("scenario",null,null,"Open",null,null));
sim.Apply(new("count",1,null,null,null,null));
var start = sim.Robots[0].Position;
for(int k=0;k<200;k++) sim.Advance(.05);
Check(V.Distance(sim.Robots[0].Position,start)>300,"autonomous movement on open field");
sim.Apply(new("count",5,null,null,null,null));
sim.Apply(new("toggle",null,3,null,null,null));
var failed=sim.Robots[2].Position;
for(int k=0;k<300;k++) sim.Advance(.05);
Check(sim.Robots[2].Position==failed && !sim.Robots[2].Active,"failed robot stationary");
Check(sim.Robots.All(r=>r.Position.IsFinite),"finite robot positions");
Check(sim.Robots.All(a=>sim.Robots.All(b=>a.Id==b.Id || V.Distance(a.Position,b.Position)>=2*Planner.RobotRadius-1e-6)),"no physical overlap");
sim.Apply(new("mode",null,null,"VelocityGuided",null,null));
sim.Reset();
start=sim.Robots[0].Position;
for(int k=0;k<10;k++) sim.Advance(.05);
Check(sim.Robots[0].Position==start,"velocity-guided: stationary operator stops swarm");
sim.SetOperator(new V(400,535)); sim.Advance(.05);
Check((sim.Robots[0].Plan?.SpeedFactor ?? 0)>0,"moving operator provides speed command");
sim.Apply(new("mode",null,null,"Follow",null,null));
Check(sim.Robots.Where(r=>r.Active).All(r=>r.Plan is not null),"follow mode plans generated");
Console.WriteLine($"{passed} checks passed");
