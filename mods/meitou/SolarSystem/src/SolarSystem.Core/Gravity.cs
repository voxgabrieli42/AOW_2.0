namespace SolarSystem;

public static class Gravity
{
    /// <summary>
    /// Newtonian pairwise gravity plus, scaled by <paramref name="relativityScale"/>, the first post-Newtonian (Schwarzschild test-particle)
    /// term of each pair, which is what makes orbits precess.
    /// </summary>
    public static void Accelerations(Body[] bodies, double relativityScale, Vec3d[] acc)
    {
        Array.Fill(acc, Vec3d.Zero);
        for (int i = 0; i < bodies.Length; i++)
        {
            for (int j = i + 1; j < bodies.Length; j++)
                AddPair(bodies[i], bodies[j], relativityScale, ref acc[i], ref acc[j]);
        }
    }

    /// <summary>
    /// Sum of GM/r of every other body at body <paramref name="i"/>.
    /// </summary>
    public static double Potential(Body[] bodies, int i)
    {
        double phi = 0;
        for (int j = 0; j < bodies.Length; j++)
        {
            if (j != i) phi += bodies[j].Mu / (bodies[j].Position - bodies[i].Position).Length;
        }

        return phi;
    }

    public static double Energy(Body[] bodies)
    {
        double e = 0;
        for (int i = 0; i < bodies.Length; i++)
        {
            e += 0.5 * bodies[i].Mass * bodies[i].Velocity.LengthSquared;
            for (int j = i + 1; j < bodies.Length; j++)
                e -= bodies[i].Mu * bodies[j].Mass / (bodies[j].Position - bodies[i].Position).Length;
        }

        return e;
    }

    public static Vec3d Momentum(Body[] bodies) => bodies.Aggregate(Vec3d.Zero, (p, b) => p + b.Velocity * b.Mass);

    static void AddPair(Body a, Body b, double relativityScale, ref Vec3d accA, ref Vec3d accB)
    {
        var d = b.Position - a.Position;
        double r2 = d.LengthSquared;
        double inv3 = 1 / (r2 * Math.Sqrt(r2));
        accA += d * (b.Mu * inv3);
        accB -= d * (a.Mu * inv3);

        if (relativityScale == 0) return;
        accA += PostNewtonian(-d, a.Velocity - b.Velocity, b.Mu) * relativityScale;
        accB += PostNewtonian(d, b.Velocity - a.Velocity, a.Mu) * relativityScale;
    }

    static Vec3d PostNewtonian(Vec3d r, Vec3d v, double mu)
    {
        double rl = r.Length;
        double k = mu / (Constants.C * Constants.C * rl * rl * rl);
        return (r * (4 * mu / rl - v.LengthSquared) + v * (4 * r.Dot(v))) * k;
    }
}
