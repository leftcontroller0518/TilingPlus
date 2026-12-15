using System.Numerics;
using TilingPlus.Models;

namespace TilingPlus.Core;

internal static class CurveMath
{
    private const int SamplesPerSegment = 24;

    public readonly record struct Sample(Vector3 Position, Vector3 Tangent);

    public static Sample[] SampleUniform(
        ReadOnlySpan<Vector3> points,
        CurveInterpolation mode,
        bool closed,
        int count,
        float shift)
    {
        if (count <= 0 || points.Length == 0)
            return [];

        if (points.Length == 1)
        {
            var single = new Sample[count];
            Array.Fill(single, new Sample(points[0], Vector3.UnitX));
            return single;
        }

        int segs = closed ? points.Length : points.Length - 1;
        int lutCount = Math.Max(2, segs * SamplesPerSegment + 1);
        var lutPos = new Vector3[lutCount];
        var lutLen = new float[lutCount];

        float totalLen = 0f;
        for (int i = 0; i < lutCount; i++)
        {
            lutPos[i] = Evaluate(points, mode, closed, (float)i / (lutCount - 1));
            if (i > 0)
                totalLen += Vector3.Distance(lutPos[i - 1], lutPos[i]);
            lutLen[i] = totalLen;
        }

        var result = new Sample[count];
        for (int i = 0; i < count; i++)
        {
            float baseT = closed
                ? (float)i / count
                : (count == 1 ? 0.5f : (float)i / (count - 1));

            float t = baseT + shift;
            t = closed ? t - MathF.Floor(t) : Math.Clamp(t, 0f, 1f);
            result[i] = Lookup(lutPos, lutLen, totalLen, t, closed);
        }

        return result;
    }

    private static Sample Lookup(Vector3[] lutPos, float[] lutLen, float totalLen, float t, bool closed)
    {
        if (totalLen <= 1e-5f)
            return new Sample(lutPos[0], Vector3.UnitX);

        float target = Math.Clamp(t, 0f, 1f) * totalLen;
        int lo = 0;
        int hi = lutLen.Length - 1;
        while (lo < hi - 1)
        {
            int mid = (lo + hi) >> 1;
            if (lutLen[mid] <= target) lo = mid;
            else hi = mid;
        }

        float segLen = lutLen[hi] - lutLen[lo];
        float localT = segLen > 1e-6f ? (target - lutLen[lo]) / segLen : 0f;
        Vector3 pos = Vector3.Lerp(lutPos[lo], lutPos[hi], localT);

        int prev = lo > 0 ? lo - 1 : (closed ? lutPos.Length - 2 : 0);
        int next = hi < lutPos.Length - 1 ? hi + 1 : (closed ? 1 : lutPos.Length - 1);
        Vector3 tan = lutPos[next] - lutPos[prev];
        if (tan.LengthSquared() < 1e-8f) tan = lutPos[hi] - lutPos[lo];
        tan = tan.LengthSquared() < 1e-8f ? Vector3.UnitX : Vector3.Normalize(tan);

        return new Sample(pos, tan);
    }

    private static Vector3 Evaluate(ReadOnlySpan<Vector3> pts, CurveInterpolation mode, bool closed, float u)
    {
        u = Math.Clamp(u, 0f, 1f);
        int n = pts.Length;
        if (n == 2 || mode == CurveInterpolation.Linear)
        {
            int segs = closed ? n : n - 1;
            float scaled = u * segs;
            int idx = Math.Min((int)MathF.Floor(scaled), segs - 1);
            return Vector3.Lerp(pts[idx % n], pts[(idx + 1) % n], scaled - idx);
        }

        return mode == CurveInterpolation.QuadraticBezier
            ? EvaluateQuadratic(pts, closed, u)
            : EvaluateCatmullRom(pts, closed, u);
    }

    private static Vector3 EvaluateQuadratic(ReadOnlySpan<Vector3> pts, bool closed, float u)
    {
        int n = pts.Length;
        if (!closed && n == 3)
        {
            float omt = 1f - u;
            return omt * omt * pts[0] + 2f * omt * u * pts[1] + u * u * pts[2];
        }

        int segs = closed ? n : n - 2;
        if (segs <= 0) return Vector3.Lerp(pts[0], pts[^1], u);

        float scaled = u * segs;
        int idx = Math.Min((int)MathF.Floor(scaled), segs - 1);
        float t = scaled - idx;

        Vector3 p0, p1, p2;
        if (closed)
        {
            p1 = pts[(idx + 1) % n];
            p0 = (pts[idx % n] + p1) * 0.5f;
            p2 = (p1 + pts[(idx + 2) % n]) * 0.5f;
        }
        else
        {
            p1 = pts[idx + 1];
            p0 = idx == 0 ? pts[0] : (pts[idx] + p1) * 0.5f;
            p2 = idx == segs - 1 ? pts[n - 1] : (p1 + pts[idx + 2]) * 0.5f;
        }

        float inv = 1f - t;
        return inv * inv * p0 + 2f * inv * t * p1 + t * t * p2;
    }

    private static Vector3 EvaluateCatmullRom(ReadOnlySpan<Vector3> pts, bool closed, float u)
    {
        int n = pts.Length;
        int segs = closed ? n : n - 1;
        float scaled = u * segs;
        int idx = Math.Min((int)MathF.Floor(scaled), segs - 1);
        float t = scaled - idx;

        static Vector3 At(ReadOnlySpan<Vector3> src, int i, bool loop)
            => loop ? src[((i % src.Length) + src.Length) % src.Length] : src[Math.Clamp(i, 0, src.Length - 1)];

        Vector3 p0 = At(pts, idx - 1, closed);
        Vector3 p1 = At(pts, idx, closed);
        Vector3 p2 = At(pts, idx + 1, closed);
        Vector3 p3 = At(pts, idx + 2, closed);

        float t2 = t * t;
        float t3 = t2 * t;

        return 0.5f * (
            2f * p1
            + (-p0 + p2) * t
            + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2
            + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }
}
