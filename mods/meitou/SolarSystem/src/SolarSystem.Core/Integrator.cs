namespace SolarSystem;

/// <summary>
/// Yoshida's fourth-order symplectic integrator at a fixed step: energy errors stay bounded instead of growing, so orbits do not spiral in
/// or out over years of play.
/// </summary>
public sealed class Integrator(double relativityScale)
{
    // 1 / (2 - 2^(1/3)) and -2^(1/3) / (2 - 2^(1/3)), written out so no platform's cube root changes a step's last bit (saves move between systems).
    const double W1 = 1.3512071919596575;
    const double W0 = -1.7024143839193153;
    static readonly double[] Drifts = [W1 / 2, (W0 + W1) / 2, (W0 + W1) / 2, W1 / 2];
    static readonly double[] Kicks = [W1, W0, W1];

    Vec3d[] _acc = [];

    public double RelativityScale => relativityScale;

    /// <summary>
    /// Steps until the next step would pass <paramref name="time"/>; a time already passed does nothing.
    /// </summary>
    public void AdvanceTo(SystemState state, double time)
    {
        long target = (long)Math.Floor(time / state.StepSeconds);
        while (state.StepCount < target)
            Step(state);
    }

    public void Step(SystemState state)
    {
        var bodies = state.Bodies;
        double dt = state.StepSeconds;
        if (_acc.Length != bodies.Length) _acc = new Vec3d[bodies.Length];

        for (int s = 0; s < Kicks.Length; s++)
        {
            Drift(bodies, Drifts[s] * dt);
            Gravity.Accelerations(bodies, relativityScale, _acc);
            Kick(bodies, Kicks[s] * dt);
        }

        Drift(bodies, Drifts[^1] * dt);
        AgeClocks(bodies, dt);
        state.StepCount++;
    }

    static void Drift(Body[] bodies, double dt)
    {
        foreach (var b in bodies)
            b.Position += b.Velocity * dt;
    }

    void Kick(Body[] bodies, double dt)
    {
        for (int i = 0; i < bodies.Length; i++)
            bodies[i].Velocity += _acc[i] * dt;
    }

    void AgeClocks(Body[] bodies, double dt)
    {
        if (relativityScale == 0) return;

        const double c2 = Constants.C * Constants.C;
        for (int i = 0; i < bodies.Length; i++)
        {
            double rate = Gravity.Potential(bodies, i) / c2 + bodies[i].Velocity.LengthSquared / (2 * c2);
            bodies[i].ClockLag += rate * relativityScale * dt;
        }
    }
}
