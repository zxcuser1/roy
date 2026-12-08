namespace SwarmLab5;

public record Obstacle(int Id, V Center, double Radius);
public record Peer(int Id, V Position, bool IsOperator = false);
public record Cone(int ObstacleId, V Center, double Radius, double Angle, double HalfAngle, bool Blocking);
public record Spacer(V A, V B);
public record Plan(List<V> Cell, List<V> Mirrors, List<Spacer> Spacers, List<Cone> Cones,
    V Attraction, V? Repulsion, V Reference, double Beta, double SpeedFactor, int Neighbours);
public record Command(string Action, int? Count, int? Id, string? Value, double? Number, V? Point);
public class Settings
{
    public double Communication { get; set; } = 280;
    public double MirrorDistance { get; set; } = 140;
    public double CollisionDistance { get; set; } = 38;
    public double SensorRange { get; set; } = 210;
    public double Speed { get; set; } = 78;
    public double LambdaA { get; set; } = .82;
    public double LambdaR { get; set; } = .8;
    public double SigmaCol { get; set; } = 1.65;
    public double SigmaRep { get; set; } = 1.28;
    public double MaxAttraction { get; set; } = 95;
    public double MaxRepulsion { get; set; } = 65;
    public double FollowDistance { get; set; } = 115;
    public double FollowBase { get; set; } = 185;
    public double ArrivalDistance { get; set; } = 35;
    public double ChainDistance { get; set; } = 82;
}
public class Robot(int id, V position)
{
    public int Id { get; } = id;
    public V Position { get; set; } = position;
    public bool Active { get; set; } = true;
    public int Waypoint { get; set; }
    public List<V> Trail { get; } = [position];
    public Dictionary<int, Observation> Memory { get; } = [];
    public int AvoidId { get; set; } = -1;
    public int AvoidSide { get; set; }
    public Plan? Plan { get; set; }
    public V Velocity { get; set; }
}
public class Observation(Obstacle obstacle, double time)
{
    public Obstacle Obstacle { get; set; } = obstacle;
    public int Count { get; set; } = 1;
    public double LastSeen { get; set; } = time;
}
