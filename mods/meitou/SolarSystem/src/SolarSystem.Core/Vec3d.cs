namespace SolarSystem;

public readonly record struct Vec3d(double X, double Y, double Z)
{
    public static readonly Vec3d Zero = new(0, 0, 0);

    public static Vec3d operator +(Vec3d a, Vec3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static Vec3d operator -(Vec3d a, Vec3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static Vec3d operator -(Vec3d a) => new(-a.X, -a.Y, -a.Z);

    public static Vec3d operator *(Vec3d a, double s) => new(a.X * s, a.Y * s, a.Z * s);

    public static Vec3d operator *(double s, Vec3d a) => a * s;

    public static Vec3d operator /(Vec3d a, double s) => new(a.X / s, a.Y / s, a.Z / s);

    public double Dot(Vec3d b) => X * b.X + Y * b.Y + Z * b.Z;

    public Vec3d Cross(Vec3d b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);

    public double LengthSquared => Dot(this);

    public double Length => Math.Sqrt(LengthSquared);

    public Vec3d Normalized() => this / Length;

    public static double Angle(Vec3d a, Vec3d b) => Math.Acos(Math.Clamp(a.Normalized().Dot(b.Normalized()), -1, 1));
}
