namespace ArtOfWar.Strategic.Js;

/// <summary>
/// Math functions whose results must match V8 to the last bit, because the strategic simulation compares and sorts by them.
/// </summary>
public static class JsMath
{
    /// <summary>
    /// The NaN V8 produces (bits 0x7FF8000000000000). .NET's <see cref="double.NaN"/> has the sign bit set, which only matters where bits are
    /// compared or hashed, but there it must match.
    /// </summary>
    public static readonly double NaN = BitConverter.Int64BitsToDouble(0x7FF8000000000000);

    /// <summary>
    /// V8's <c>Math.hypot</c> (src/builtins/math.tq): every value normalised by the largest, squares added with Kahan compensation, then
    /// <c>sqrt(sum) * max</c>. A plain <c>sqrt(x*x + y*y)</c> differs in the last bit often enough to change which site is nearest.
    /// </summary>
    public static double Hypot(double x, double y)
    {
        bool nan = double.IsNaN(x) || double.IsNaN(y);
        double ax = double.IsNaN(x) ? 0 : Math.Abs(x);
        double ay = double.IsNaN(y) ? 0 : Math.Abs(y);
        double max = Math.Max(ax, ay);
        if (max == double.PositiveInfinity) return double.PositiveInfinity;
        if (nan) return NaN;
        if (max == 0) return 0;

        double sum = 0, compensation = 0;
        Add(ax / max, ref sum, ref compensation);
        Add(ay / max, ref sum, ref compensation);
        return Math.Sqrt(sum) * max;
    }

    /// <summary>
    /// <see cref="Hypot(double, double)"/> for any number of values, in argument order (the summation order changes the last bit).
    /// </summary>
    public static double Hypot(params ReadOnlySpan<double> values)
    {
        if (values.Length == 0) return 0;

        bool nan = false;
        double max = 0;
        foreach (double v in values)
        {
            if (double.IsNaN(v)) nan = true;
            else max = Math.Max(max, Math.Abs(v));
        }
        if (max == double.PositiveInfinity) return double.PositiveInfinity;
        if (nan) return NaN;
        if (max == 0) return 0;

        double sum = 0, compensation = 0;
        foreach (double v in values)
            Add(Math.Abs(v) / max, ref sum, ref compensation);
        return Math.Sqrt(sum) * max;
    }

    /// <summary>
    /// V8's <c>Math.round</c> (CodeStubAssembler::Float64Round): <c>ceil(x)</c>, minus one when that is more than half above x. Ties go up
    /// (-2.5 gives -2, unlike .NET's rounding), 0.49999999999999994 gives 0, and -0.4 gives -0.
    /// </summary>
    public static double Round(double x)
    {
        if (double.IsNaN(x)) return NaN;

        double up = Math.Ceiling(x);
        return up - 0.5 <= x ? up : up - 1;
    }

    static void Add(double n, ref double sum, ref double compensation)
    {
        double summand = n * n - compensation;
        double preliminary = sum + summand;
        compensation = (preliminary - sum) - summand;
        sum = preliminary;
    }
}
