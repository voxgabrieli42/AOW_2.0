namespace ArtOfWar.Core.Js;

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

    /// <summary>
    /// <c>Math.max(...values)</c>: -Infinity for none, NaN if any is NaN, +0 above -0.
    /// </summary>
    public static double Max(params ReadOnlySpan<double> values)
    {
        double r = double.NegativeInfinity;
        foreach (double v in values)
        {
            if (double.IsNaN(v)) return NaN;
            if (v > r || (v == 0 && r == 0 && !double.IsNegative(v))) r = v;
        }
        return r;
    }

    /// <summary>
    /// <c>Math.min(...values)</c>: Infinity for none, NaN if any is NaN, -0 below +0.
    /// </summary>
    public static double Min(params ReadOnlySpan<double> values)
    {
        double r = double.PositiveInfinity;
        foreach (double v in values)
        {
            if (double.IsNaN(v)) return NaN;
            if (v < r || (v == 0 && r == 0 && double.IsNegative(v))) r = v;
        }
        return r;
    }

    /// <summary>
    /// V8's <c>Math.pow</c> and <c>**</c> (src/base/ieee754.cc, a port of fdlibm's <c>__ieee754_pow</c>). It is not correctly rounded: for
    /// about one in eight integer powers of 1.1 it differs in the last bit from glibc's pow, which .NET's <see cref="Math.Pow"/> calls on
    /// Linux. JavaScript's rules hold where C's differ: <c>(-1) ** Infinity</c> and <c>1 ** NaN</c> are NaN.
    /// </summary>
    public static double Pow(double x, double y)
    {
        const double one = 1.0, two = 2.0, two53 = 9007199254740992.0, huge = 1.0e300, tiny = 1.0e-300;
        double ovt = Words(0x3c971547, 0x652b82fe);
        double l1 = Words(0x3FE33333, 0x33333303), l2 = Words(0x3FDB6DB6, 0xDB6FABFF), l3 = Words(0x3FD55555, 0x518F264D);
        double l4 = Words(0x3FD17460, 0xA91D4101), l5 = Words(0x3FCD864A, 0x93C9DB65), l6 = Words(0x3FCA7E28, 0x4A454EEF);
        double p1 = Words(0x3FC55555, 0x5555553E), p2 = Words(unchecked((int)0xBF66C16C), 0x16BEBD93), p3 = Words(0x3F11566A, 0xAF25DE2C);
        double p4 = Words(unchecked((int)0xBEBBBD41), 0xC5D26BF1), p5 = Words(0x3E663769, 0x72BEA4D0);
        double lg2 = Words(0x3FE62E42, 0xFEFA39EF), lg2H = Words(0x3FE62E43, 0), lg2L = Words(unchecked((int)0xBE205C61), 0x0CA86C39);
        double cp = Words(0x3FEEC709, 0xDC3A03FD), cpH = Words(0x3FEEC709, 0xE0000000), cpL = Words(unchecked((int)0xBE3E2FE0), 0x145B01F5);
        double ivln2 = Words(0x3FF71547, 0x652B82FE), ivln2H = Words(0x3FF71547, 0x60000000), ivln2L = Words(0x3E54AE0B, 0xF85DDF44);
        double dpH1 = Words(0x3FE2B803, 0x40000000), dpL1 = Words(0x3E4CFDEB, 0x43CFD006);

        int hx = High(x), hy = High(y);
        uint lx = Low(x), ly = Low(y);
        int ix = hx & 0x7fffffff, iy = hy & 0x7fffffff;

        if (iy == 0 && ly == 0) return one; // x ** 0 is 1, even for NaN
        if (ix > 0x7ff00000 || (ix == 0x7ff00000 && lx != 0) || iy > 0x7ff00000 || (iy == 0x7ff00000 && ly != 0)) return x + y; // NaN

        // yisint: 0 when y is not an integer, 1 when it is an odd one, 2 when an even one (needed only for x < 0)
        int yisint = 0;
        if (hx < 0)
        {
            if (iy >= 0x43400000)
            {
                yisint = 2;
            }
            else if (iy >= 0x3ff00000)
            {
                int k = (iy >> 20) - 0x3ff;
                if (k > 20)
                {
                    uint j = ly >> (52 - k);
                    if (j << (52 - k) == ly) yisint = 2 - (int)(j & 1);
                }
                else if (ly == 0)
                {
                    int j = iy >> (20 - k);
                    if (j << (20 - k) == iy) yisint = 2 - (j & 1);
                }
            }
        }

        if (ly == 0)
        {
            if (iy == 0x7ff00000) // y is +-Infinity
            {
                if (ix == 0x3ff00000 && lx == 0) return y - y; // (+-1) ** +-Infinity is NaN in JavaScript
                if (ix >= 0x3ff00000) return hy >= 0 ? y : 0.0;
                return hy < 0 ? -y : 0.0;
            }
            if (iy == 0x3ff00000) return hy < 0 ? one / x : x;
            if (hy == 0x40000000) return x * x;
            if (hy == 0x3fe00000 && hx >= 0) return Math.Sqrt(x);
        }

        double ax = Math.Abs(x);
        if (lx == 0 && (ix == 0x7ff00000 || ix == 0 || ix == 0x3ff00000)) // x is +-0, +-Infinity or +-1
        {
            double z = ax;
            if (hy < 0) z = one / z;
            if (hx < 0)
            {
                if (ix == 0x3ff00000 && yisint == 0) z = NaN; // (-1) ** non-integer
                else if (yisint == 1) z = -z;
            }
            return z;
        }

        int n = (int)(((uint)hx >> 31) - 1);
        if ((n | yisint) == 0) return NaN; // (x < 0) ** non-integer
        double sign = one;
        if ((n | (yisint - 1)) == 0) sign = -one; // (x < 0) ** odd integer

        double t1, t2;
        if (iy > 0x41e00000) // |y| > 2 ** 31
        {
            if (iy > 0x43f00000) // |y| > 2 ** 64: must overflow or underflow
            {
                if (ix <= 0x3fefffff) return hy < 0 ? huge * huge : tiny * tiny;
                if (ix >= 0x3ff00000) return hy > 0 ? huge * huge : tiny * tiny;
            }
            if (ix < 0x3fefffff) return hy < 0 ? sign * huge * huge : sign * tiny * tiny;
            if (ix > 0x3ff00000) return hy > 0 ? sign * huge * huge : sign * tiny * tiny;
            // |1 - x| <= 2 ** -20: log(x) by x - x^2/2 + x^3/3 - x^4/4
            double t = ax - one;
            double w = (t * t) * (0.5 - t * (0.3333333333333333333333 - t * 0.25));
            double u = ivln2H * t;
            double v = t * ivln2L - w * ivln2;
            t1 = WithLow(u + v, 0);
            t2 = v - (t1 - u);
        }
        else
        {
            n = 0;
            if (ix < 0x00100000) // subnormal x
            {
                ax *= two53;
                n -= 53;
                ix = High(ax);
            }
            n += (ix >> 20) - 0x3ff;
            int j = ix & 0x000fffff;
            ix = j | 0x3ff00000;
            int k;
            if (j <= 0x3988E)
            {
                k = 0; // |x| < sqrt(3/2)
            }
            else if (j < 0xBB67A)
            {
                k = 1; // |x| < sqrt(3)
            }
            else
            {
                k = 0;
                n += 1;
                ix -= 0x00100000;
            }
            ax = WithHigh(ax, ix);

            double bp = k == 0 ? 1.0 : 1.5, dpH = k == 0 ? 0.0 : dpH1, dpL = k == 0 ? 0.0 : dpL1;
            double u = ax - bp;
            double v = one / (ax + bp);
            double ss = u * v;
            double sH = WithLow(ss, 0);
            double tH = Words(((ix >> 1) | 0x20000000) + 0x00080000 + (k << 18), 0);
            double tL = ax - (tH - bp);
            double sL = v * ((u - sH * tH) - sH * tL);
            double s2 = ss * ss;
            double r = s2 * s2 * (l1 + s2 * (l2 + s2 * (l3 + s2 * (l4 + s2 * (l5 + s2 * l6)))));
            r += sL * (sH + ss);
            s2 = sH * sH;
            tH = WithLow(3.0 + s2 + r, 0);
            tL = r - ((tH - 3.0) - s2);
            u = sH * tH;
            v = sL * tH + tL * ss;
            double pH = WithLow(u + v, 0);
            double pL = v - (pH - u);
            double zH = cpH * pH;
            double zL = cpL * pH + pL * cp + dpL;
            double tn = n;
            t1 = WithLow(((zH + zL) + dpH) + tn, 0);
            t2 = zL - (((t1 - tn) - dpH) - zH);
        }

        // y * log2(x) as (y1 + y2) * (t1 + t2)
        double y1 = WithLow(y, 0);
        double pl = (y - y1) * t1 + y * t2;
        double ph = y1 * t1;
        double zz = pl + ph;
        int jz = High(zz), iz = (int)Low(zz);
        if (jz >= 0x40900000) // z >= 1024
        {
            if (((jz - 0x40900000) | iz) != 0) return sign * huge * huge;
            if (pl + ovt > zz - ph) return sign * huge * huge;
        }
        else if ((jz & 0x7fffffff) >= 0x4090cc00) // z <= -1075
        {
            if (jz != unchecked((int)0xc090cc00) || iz != 0) return sign * tiny * tiny;
            if (pl <= zz - ph) return sign * tiny * tiny;
        }

        // 2 ** (ph + pl)
        int i2 = jz & 0x7fffffff;
        int k2 = (i2 >> 20) - 0x3ff;
        int n2 = 0;
        if (i2 > 0x3fe00000) // |z| > 0.5: n2 = [z + 0.5]
        {
            n2 = jz + (0x00100000 >> (k2 + 1));
            k2 = ((n2 & 0x7fffffff) >> 20) - 0x3ff;
            double tt = Words(n2 & ~(0x000fffff >> k2), 0);
            n2 = ((n2 & 0x000fffff) | 0x00100000) >> (20 - k2);
            if (jz < 0) n2 = -n2;
            ph -= tt;
        }
        double t3 = WithLow(pl + ph, 0);
        double u2 = t3 * lg2H;
        double v2 = (pl - (t3 - ph)) * lg2 + t3 * lg2L;
        double zr = u2 + v2;
        double w2 = v2 - (zr - u2);
        double t4 = zr * zr;
        double t5 = zr - t4 * (p1 + t4 * (p2 + t4 * (p3 + t4 * (p4 + t4 * p5))));
        double r2 = (zr * t5) / ((t5 - two) - (w2 + zr * w2));
        zr = one - (r2 - zr);
        int jr = High(zr) + (n2 << 20);
        zr = (jr >> 20) <= 0 ? ScaleB(zr, n2) : WithHigh(zr, jr);
        return sign * zr;
    }

    /// <summary>
    /// fdlibm's <c>scalbn</c>: x times 2 ** n, rounded once.
    /// </summary>
    static double ScaleB(double x, int n)
    {
        const double two54 = 1.80143985094819840000e+16, twom54 = 5.55111512312578270212e-17, huge = 1.0e+300, tiny = 1.0e-300;
        int hx = High(x);
        uint lx = Low(x);
        int k = (hx & 0x7ff00000) >> 20;
        if (k == 0)
        {
            if (lx == 0 && (hx & 0x7fffffff) == 0) return x; // +-0
            x *= two54;
            hx = High(x);
            k = ((hx & 0x7ff00000) >> 20) - 54;
            if (n < -50000) return tiny * x;
        }
        if (k == 0x7ff) return x + x; // NaN or Infinity
        k += n;
        if (k > 0x7fe) return huge * Math.CopySign(huge, x);
        if (k > 0) return WithHigh(x, (hx & unchecked((int)0x800fffff)) | (k << 20));
        if (k <= -54) return n > 50000 ? huge * Math.CopySign(huge, x) : tiny * Math.CopySign(tiny, x);
        k += 54; // subnormal result
        return WithHigh(x, (hx & unchecked((int)0x800fffff)) | (k << 20)) * twom54;
    }

    static int High(double x) => (int)(BitConverter.DoubleToInt64Bits(x) >> 32);

    static uint Low(double x) => unchecked((uint)BitConverter.DoubleToInt64Bits(x));

    static double Words(int high, uint low) => BitConverter.Int64BitsToDouble(((long)high << 32) | low);

    static double WithHigh(double x, int high) => Words(high, Low(x));

    static double WithLow(double x, uint low) => Words(High(x), low);

    static void Add(double n, ref double sum, ref double compensation)
    {
        double summand = n * n - compensation;
        double preliminary = sum + summand;
        compensation = (preliminary - sum) - summand;
        sum = preliminary;
    }
}
