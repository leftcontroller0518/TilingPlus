using System.ComponentModel.DataAnnotations;

namespace TilingPlus.Models;

public enum LayoutStyle
{
    [Display(Name = "3D格子（グリッド）")]
    Grid3D = 0,

    [Display(Name = "曲線（ベジェ / スプライン）")]
    Curve = 1,

    [Display(Name = "円形・螺旋（リング）")]
    RingHelix = 2,

    [Display(Name = "3D空間散布（スキャッター）")]
    Scatter3D = 3,
}

public enum GridPattern
{
    [Display(Name = "標準グリッド")]
    Standard = 0,

    [Display(Name = "レンガ積み（横ずらし）")]
    BrickX = 1,

    [Display(Name = "レンガ積み（縦ずらし）")]
    BrickY = 2,

    [Display(Name = "市松模様（チェッカー間引き）")]
    Checkerboard = 3,
}

public enum CurveInterpolation
{
    [Display(Name = "滑らかスプライン (Catmull-Rom)")]
    CatmullRom = 0,

    [Display(Name = "2次ベジェ曲線")]
    QuadraticBezier = 1,

    [Display(Name = "直線（ポリライン）")]
    Linear = 2,
}

public enum FieldShape
{
    [Display(Name = "無効")]
    None = 0,

    [Display(Name = "楕円体 / 球")]
    Ellipsoid = 1,

    [Display(Name = "直方体 / ボックス")]
    Box = 2,

    [Display(Name = "線形グラデーション（横方向）")]
    LinearX = 3,

    [Display(Name = "線形グラデーション（縦方向）")]
    LinearY = 4,

    [Display(Name = "リング（ドーナツ状）")]
    Ring = 5,
}

public enum FieldCurve
{
    [Display(Name = "直線（リニア）")]
    Linear = 0,

    [Display(Name = "滑らか（スムーズステップ）")]
    SmoothStep = 1,

    [Display(Name = "急峻（イーズイン）")]
    EaseIn = 2,

    [Display(Name = "緩やか（イーズアウト）")]
    EaseOut = 3,

    [Display(Name = "くっきり（ステップ）")]
    HardStep = 4,
}

public enum FieldMoveMode
{
    [Display(Name = "軸方向シフト")]
    Directional = 0,

    [Display(Name = "中心から反発（放射）")]
    RepelFromCenter = 1,

    [Display(Name = "中心へ吸引")]
    AttractToCenter = 2,

    [Display(Name = "ランダム飛散")]
    RandomScatter = 3,
}

public enum SourceAssignMode
{
    [Display(Name = "順番ループ")]
    Sequential = 0,

    [Display(Name = "ランダム選択")]
    Random = 1,

    [Display(Name = "指定個数をランダム置換")]
    FixedCountReplace = 2,

    [Display(Name = "往復（ピンポン）")]
    PingPong = 3,
}

public enum EmptySlotBehavior
{
    [Display(Name = "空白（描画しない）")]
    Blank = 0,

    [Display(Name = "元のアイテムを描画")]
    OriginalItem = 1,
}

public enum WaveAxis
{
    [Display(Name = "Y軸（上下）")]
    Y = 0,

    [Display(Name = "Z軸（手前・奥）")]
    Z = 1,

    [Display(Name = "X軸（左右）")]
    X = 2,
}
