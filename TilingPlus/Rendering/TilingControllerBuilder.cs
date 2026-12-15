using System.Numerics;
using TilingPlus.Core;
using TilingPlus.Effects;
using TilingPlus.Models;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;

namespace TilingPlus.Rendering;

internal static class TilingControllerBuilder
{
    public static List<VideoEffectController> Build(TilingPlusEffect item, in TilingFrameParams p, ReadOnlySpan<Vector3> controlPoints)
    {
        var list = new List<VideoEffectController>(4);

        if (p.Style == LayoutStyle.Curve && item.ShowCurveGuide && controlPoints.Length >= 2)
            AddCurveControllers(list, item, in p, controlPoints);

        if (p.UseField && p.FieldShape != FieldShape.None && item.ShowFieldGuide)
            AddFieldControllers(list, item, in p);

        return list;
    }

    private static void AddCurveControllers(
        List<VideoEffectController> list,
        TilingPlusEffect item,
        in TilingFrameParams p,
        ReadOnlySpan<Vector3> controlPoints)
    {
        int guideSamples = Math.Clamp(controlPoints.Length * 12, 24, 96);
        var samples = CurveMath.SampleUniform(controlPoints, p.CurveInterpolation, p.CloseCurve, guideSamples, 0f);

        var guidePts = new ControllerPoint[samples.Length];
        for (int i = 0; i < samples.Length; i++)
            guidePts[i] = new ControllerPoint(samples[i].Position, static _ => { }) { Shape = VideoControllerPointShape.None };

        list.Add(new VideoEffectController(item, guidePts)
        {
            Connection = p.CloseCurve ? VideoControllerPointConnection.Loop : VideoControllerPointConnection.Line,
        });

        var handles = new ControllerPoint[controlPoints.Length];
        for (int i = 0; i < controlPoints.Length; i++)
        {
            var (ax, ay, _) = item.GetControlPointAnimations(i);
            handles[i] = CreateDragPoint(
                controlPoints[i],
                i == 0 ? VideoControllerPointShape.PointSquare : VideoControllerPointShape.Circle,
                ax, ay);
        }

        list.Add(new VideoEffectController(item, handles) { Connection = VideoControllerPointConnection.None });
    }

    private static void AddFieldControllers(List<VideoEffectController> list, TilingPlusEffect item, in TilingFrameParams p)
    {
        Vector3 center = p.FieldCenter;
        float rx = MathF.Max(1f, MathF.Abs(p.FieldRadius.X));
        float ry = MathF.Max(1f, MathF.Abs(p.FieldRadius.Y));

        var centerPt = CreateDragPoint(center, VideoControllerPointShape.PointPlus, item.FieldCenterX, item.FieldCenterY);
        var rightPt = CreateSingleAxisPoint(center + new Vector3(rx, 0f, 0f), item.FieldRadiusX, isY: false);
        var bottomPt = CreateSingleAxisPoint(center + new Vector3(0f, ry, 0f), item.FieldRadiusY, isY: true);

        list.Add(new VideoEffectController(item, [centerPt, rightPt, bottomPt]) { Connection = VideoControllerPointConnection.None });

        ControllerPoint[] outline;
        if (p.FieldShape is FieldShape.Box or FieldShape.LinearX or FieldShape.LinearY)
        {
            outline =
            [
                CreateDragPoint(center + new Vector3(-rx, -ry, 0f), VideoControllerPointShape.None, item.FieldCenterX, item.FieldCenterY),
                CreateDragPoint(center + new Vector3(rx, -ry, 0f), VideoControllerPointShape.None, item.FieldCenterX, item.FieldCenterY),
                CreateDragPoint(center + new Vector3(rx, ry, 0f), VideoControllerPointShape.None, item.FieldCenterX, item.FieldCenterY),
                CreateDragPoint(center + new Vector3(-rx, ry, 0f), VideoControllerPointShape.None, item.FieldCenterX, item.FieldCenterY),
            ];
        }
        else
        {
            const int segs = 32;
            outline = new ControllerPoint[segs];
            for (int s = 0; s < segs; s++)
            {
                float a = (float)s / segs * MathF.Tau;
                var pt = center + new Vector3(MathF.Cos(a) * rx, MathF.Sin(a) * ry, 0f);
                outline[s] = CreateDragPoint(pt, VideoControllerPointShape.None, item.FieldCenterX, item.FieldCenterY);
            }
        }

        list.Add(new VideoEffectController(item, outline) { Connection = VideoControllerPointConnection.Loop });
    }

    private static ControllerPoint CreateDragPoint(Vector3 pos, VideoControllerPointShape shape, Animation ax, Animation ay) =>
        new(pos, e => { ax.AddToEachValues(e.Delta.X); ay.AddToEachValues(e.Delta.Y); })
        {
            Shape = shape,
            OnDragStart = e => { ax.BeginEdit(); ay.BeginEdit(); },
            OnDragEnd = e => { _ = ax.EndEditAsync(); _ = ay.EndEditAsync(); },
        };

    private static ControllerPoint CreateSingleAxisPoint(Vector3 pos, Animation anim, bool isY) =>
        new(pos, e => anim.AddToEachValues(isY ? e.Delta.Y : e.Delta.X))
        {
            Shape = VideoControllerPointShape.Square,
            OnDragStart = e => anim.BeginEdit(),
            OnDragEnd = e => { _ = anim.EndEditAsync(); },
        };
}
