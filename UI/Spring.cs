using System;

namespace DynamicIsland.UI;

/// <summary>Damped spring integrated with semi-implicit Euler in fixed sub-steps.</summary>
internal sealed class Spring
{
    private const double Step = 1.0 / 240.0;

    public double Value;
    public double Velocity;
    public double Target;
    public double Stiffness = 320;
    public double Damping = 26;

    public Spring(double initial) { Value = Target = initial; }

    public bool IsSettled => Math.Abs(Target - Value) < 0.05 && Math.Abs(Velocity) < 0.05;

    public void Update(double dt)
    {
        dt = Math.Min(dt, 0.05); // after a stall, don't explode
        while (dt > 0)
        {
            double h = Math.Min(Step, dt);
            double force = -Stiffness * (Value - Target) - Damping * Velocity;
            Velocity += force * h;
            Value += Velocity * h;
            dt -= h;
        }
        if (IsSettled) { Value = Target; Velocity = 0; }
    }
}
