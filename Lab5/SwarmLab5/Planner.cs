namespace SwarmLab5;

public static class Planner
{
    public const double Width = 1000, Height = 600, RobotRadius = 9, Safety = 7;
    public static double Expanded(Obstacle o) => o.Radius + RobotRadius + Safety;
    public static V Bound(V p) => new(Math.Clamp(p.X, RobotRadius, Width - RobotRadius),
        Math.Clamp(p.Y, RobotRadius, Height - RobotRadius));

    public static Plan Compute(Robot robot, IReadOnlyList<Peer> neighbours,
        IReadOnlyList<Obstacle> obstacles, V goal, Settings s, double requestedFactor)
    {
        V p = robot.Position;
        var cell = new List<V> { new(RobotRadius, RobotRadius), new(Width-RobotRadius, RobotRadius),
            new(Width-RobotRadius, Height-RobotRadius), new(RobotRadius, Height-RobotRadius) };
        var mirrors = new List<V>(); var spacers = new List<Spacer>();
        var real = neighbours.Select(n => n.Position).ToList();
        foreach (var q in real) cell = Geometry.Bisect(cell, p, q);
        if (Geometry.OutsideHull(p, real))
        {
            foreach (V q in real)
                if (V.Distance(p, q) > Geometry.Eps) mirrors.Add(p - (q - p).Unit * s.MirrorDistance);
            // Explicit completion for no/one neighbour or collinear sites; keeps a finite local cell.
            if (real.Count == 0)
                for (int k = 0; k < 4; k++) mirrors.Add(p + V.Angle(k * Math.PI / 2) * s.MirrorDistance);
            else if (Geometry.OutsideHull(p, real.Concat(mirrors).ToList()))
            {
                V u = (real[0] - p).Unit;
                if (u.Length < .5) u = new V(1, 0);
                mirrors.Add(p + u.Perp * s.MirrorDistance);
                mirrors.Add(p - u.Perp * s.MirrorDistance);
            }
        }
        foreach (V q in mirrors) cell = Geometry.Bisect(cell, p, q);
        foreach (var peer in neighbours)
        {
            V delta = peer.Position - p; double d = delta.Length;
            if (d < Geometry.Eps || d >= s.SigmaCol * s.CollisionDistance) continue;
            double size = d > s.CollisionDistance
                ? (s.SigmaCol * s.CollisionDistance - d) / (s.SigmaCol - 1)
                : d - 2;
            size = Math.Clamp(size, 0, Math.Max(0, d - 2));
            V a = p + delta.Unit * ((d - size) / 2), b = p + delta.Unit * ((d + size) / 2);
            spacers.Add(new(a, b));
            // The point-vs-collinear-segment Voronoi boundary on this side equals
            // the bisector of p and its nearest endpoint a.
            cell = Geometry.Bisect(cell, p, a);
        }
        V Inside(V direction, double max, double lambda) => p + direction.Unit *
            Math.Min(max, lambda * Geometry.RayLimit(cell, p, direction.Unit));
        V direction = (goal - p).Unit;
        V attraction = Geometry.Contains(cell, goal) ? goal : Inside(direction, s.MaxAttraction, s.LambdaA);
        var cones = new List<Cone>();
        foreach (var o in obstacles)
        {
            V delta = o.Center - p; double radius = Expanded(o);
            double half = Math.Asin(Math.Clamp(radius / Math.Max(delta.Length, 1e-8), 0, 1));
            bool blocking = Geometry.SegmentDistance(p, goal, o.Center) < radius - 1e-6;
            cones.Add(new(o.Id, o.Center, radius, Math.Atan2(delta.Y, delta.X), half, blocking));
        }
        var blocker = cones.Where(c => c.Blocking).OrderBy(c => V.Distance(p, c.Center) - c.Radius).FirstOrDefault();
        bool Clear(V endpoint) => obstacles.All(o => {
            double r = Expanded(o), before = V.Distance(p, o.Center), after = V.Distance(endpoint, o.Center);
            return before < r ? after > before + 1e-6 && V.Dot(endpoint - p, p - o.Center) >= -1e-7
                : Geometry.SegmentDistance(p, endpoint, o.Center) >= r - 1e-6;
        });
        if (blocker is not null || !Clear(attraction))
        {
            // The PDF omits the blocked-cone branch: select a feasible tangent,
            // then sample alternate directions if the local cell restricts that tangent.
            if (blocker is null) blocker = cones.OrderBy(c => V.Distance(p, c.Center) - c.Radius).FirstOrDefault();
            if (blocker is not null)
            {
                if (robot.AvoidId != blocker.ObstacleId) { robot.AvoidId = blocker.ObstacleId; robot.AvoidSide = 0; }
                double best = double.NegativeInfinity; V bestPoint = p; int bestSide = 0;
                double desired = Math.Atan2(direction.Y, direction.X);
                void Consider(double angle)
                {
                    V u = V.Angle(angle), candidate = Inside(u, s.MaxAttraction, s.LambdaA);
                    double length = V.Distance(p, candidate);
                    if (length < .25 || !Clear(candidate)) return;
                    int side = V.Cross(V.Angle(blocker.Angle), u) >= 0 ? 1 : -1;
                    double score = V.Dot(u, direction) * 2 + Math.Min(length / 55, 1) * 1.1;
                    if (robot.AvoidSide == side) score += 1.25;
                    // Prefer directions making progress; allow lateral motion in narrow cells.
                    if (score > best) { best = score; bestPoint = candidate; bestSide = side; }
                }
                Consider(blocker.Angle + blocker.HalfAngle + .12);
                Consider(blocker.Angle - blocker.HalfAngle - .12);
                for (int k = 0; k < 72; k++) Consider(desired + k * Math.Tau / 72);
                attraction = bestPoint;
                if (bestSide != 0) robot.AvoidSide = bestSide;
            }
        }
        else { robot.AvoidId = -1; robot.AvoidSide = 0; }
        var close = neighbours.Where(q => V.Distance(p, q.Position) < s.SigmaRep * s.CollisionDistance).ToArray();
        V? repulsion = null; double beta = 1;
        if (close.Length > 0)
        {
            V sum = default; double min = double.PositiveInfinity;
            foreach (var q in close)
            {
                V away = p - q.Position; double d = away.Length;
                min = Math.Min(min, d);
                if (d < Geometry.Eps) away = V.Angle(robot.Id * 2.4);
                sum += Inside(away, s.MaxRepulsion, s.LambdaR);
            }
            repulsion = sum / close.Length;
            beta = Math.Clamp((min - s.CollisionDistance) / ((s.SigmaRep - 1) * s.CollisionDistance), 0, 1);
        }
        V reference = repulsion is V r ? r * (1-beta) + attraction * beta : attraction;
        // A convex combination stays inside the convex cell, but not necessarily outside disks.
        if (!Clear(reference)) reference = repulsion is V rp && Clear(rp) && beta < .5 ? rp : Clear(attraction) ? attraction : p;
        double factor = Math.Min(requestedFactor, blocker is not null || spacers.Count > 0 ? .5 : 1);
        return new(cell, mirrors, spacers, cones, attraction, repulsion, reference, beta, factor, neighbours.Count);
    }
}
