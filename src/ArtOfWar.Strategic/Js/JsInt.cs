namespace ArtOfWar.Strategic.Js;

/// <summary>
/// ECMAScript's ToUint32 and ToInt32 on a Number: what <c>x &gt;&gt;&gt; 0</c> and <c>x | 0</c> do in the Node strategic server.
/// </summary>
public static class JsInt
{
    const double TwoTo32 = 4294967296.0;

    public static uint ToUint32(double v)
    {
        if (!double.IsFinite(v)) return 0;

        // fmod is exact on doubles and keeps the dividend's sign, as ECMAScript's modulo of the truncated value needs.
        double m = Math.Truncate(v) % TwoTo32;
        if (m < 0) m += TwoTo32;
        return (uint)m;
    }

    public static int ToInt32(double v) => unchecked((int)ToUint32(v));
}
