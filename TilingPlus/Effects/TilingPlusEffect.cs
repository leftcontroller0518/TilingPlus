using System.ComponentModel.DataAnnotations;
using TilingPlus.Models;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Exo;
using YukkuriMovieMaker.ItemEditor.CustomVisibilityAttributes;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Effects;

namespace TilingPlus.Effects;

[VideoEffect(
    "敷き詰めプラス",
    [VideoEffectCategories.Composition, VideoEffectCategories.Drawing],
    ["敷き詰めプラス", "敷き詰め", "配列", "クローナー", "グリッド", "パス", "3D", "外部ソース", "HLSL", "tiling", "cloner", "array"],
    IsAviUtlSupported = false)]
public class TilingPlusEffect : VideoEffectBase
{
    public const int MaxControlPoints = 10;

    private LayoutStyle style = LayoutStyle.Grid3D;
    private bool useGpuFastGrid = true;
    private bool depthSort = true;
    private bool centerAlignment = true;
    private bool billboard = false;

    private GridPattern gridPattern = GridPattern.Standard;

    private CurveInterpolation curveInterpolation = CurveInterpolation.CatmullRom;
    private bool closeCurve = false;
    private bool alignToTangent = true;
    private bool showCurveGuide = true;

    private bool ringFaceOutward = true;

    private bool useStepTransform = false;
    private WaveAxis waveAxis = WaveAxis.Y;

    private bool randomFlipX = false;

    private bool useField = false;
    private FieldShape fieldShape = FieldShape.Ellipsoid;
    private bool showFieldGuide = true;
    private bool invertField = false;
    private FieldCurve fieldCurve = FieldCurve.SmoothStep;
    private FieldMoveMode fieldMoveMode = FieldMoveMode.Directional;

    private bool useExternalSources = false;
    private SourceAssignMode sourceAssignMode = SourceAssignMode.FixedCountReplace;
    private EmptySlotBehavior emptySlotBehavior = EmptySlotBehavior.Blank;

    public override string Label => "敷き詰めプラス";

    [Display(GroupName = "1. 基本・配置スタイル", Name = "配列スタイル", Description = "オブジェクトを並べるレイアウト方式（3D格子／曲線／円形・螺旋／3D散布）を選択します。")]
    [EnumComboBox]
    public LayoutStyle Style
    {
        get => style;
        set => Set(ref style, value);
    }

    [Display(GroupName = "1. 基本・配置スタイル", Name = "単体スケール", Description = "複製される各オブジェクトの基本サイズ倍率です。")]
    [AnimationSlider("F1", "%", 0, 300)]
    public Animation ElementScale { get; } = new(100, 0, 5000);

    [Display(GroupName = "1. 基本・配置スタイル", Name = "中央揃え", Description = "ONにすると配列全体の中央がアイテム原点に揃います。")]
    [ToggleSlider]
    public bool CenterAlignment
    {
        get => centerAlignment;
        set => Set(ref centerAlignment, value);
    }

    [Display(GroupName = "1. 基本・配置スタイル", Name = "遠近感（パース）", Description = "Z軸の奥行きに対する遠近感の強さです。0%で平行投影、100%で標準パースになります。")]
    [AnimationSlider("F0", "%", 0, 250)]
    public Animation PerspectiveStrength { get; } = new(100, 0, 500);

    [Display(GroupName = "1. 基本・配置スタイル", Name = "奥行きソート", Description = "ONにすると、Z座標が奥にあるオブジェクトから手前の順に描画します。")]
    [ToggleSlider]
    public bool DepthSort
    {
        get => depthSort;
        set => Set(ref depthSort, value);
    }

    [Display(GroupName = "1. 基本・配置スタイル", Name = "奥行きフェード距離", Description = "0より大きい値を設定すると、Z座標が奥へ行くほど自然に半透明になります（空気遠近感）。")]
    [AnimationSlider("F0", "px", 0, 3000)]
    public Animation DepthFadeDistance { get; } = new(0, 0, 50000);

    [Display(GroupName = "1. 基本・配置スタイル", Name = "全体3D回転 X", Description = "敷き詰めた3D空間全体をX軸（上下チルト）で回転させます。Z軸に散らしたタイルが立体的に見えます。")]
    [AnimationSlider("F1", "°", -180, 180)]
    public Animation WorldRotX { get; } = new(0, -36000, 36000);

    [Display(GroupName = "1. 基本・配置スタイル", Name = "全体3D回転 Y", Description = "敷き詰めた3D空間全体をY軸（左右パン）で回転させます。")]
    [AnimationSlider("F1", "°", -180, 180)]
    public Animation WorldRotY { get; } = new(0, -36000, 36000);

    [Display(GroupName = "1. 基本・配置スタイル", Name = "全体3D回転 Z", Description = "敷き詰めた3D空間全体をZ軸（ロール）で回転させます。")]
    [AnimationSlider("F1", "°", -180, 180)]
    public Animation WorldRotZ { get; } = new(0, -36000, 36000);

    [Display(GroupName = "1. 基本・配置スタイル", Name = "常に正面を向く（ビルボード）", Description = "ONにすると、全体3D回転しても各タイル自体は常にカメラ正面を向きます。")]
    [ToggleSlider]
    public bool Billboard
    {
        get => billboard;
        set => Set(ref billboard, value);
    }

    [Display(GroupName = "1. 基本・配置スタイル", Name = "GPU高速化 (HLSL)", Description = "2Dグリッド敷き詰め時にHLSLピクセルシェーダーで1パス高速描画します（3D・外部ソース時は自動切替）。")]
    [ToggleSlider]
    public bool UseGpuFastGrid
    {
        get => useGpuFastGrid;
        set => Set(ref useGpuFastGrid, value);
    }

    [Display(GroupName = "2. 格子（3Dグリッド）", Name = "列数 (X)", Description = "横方向（X軸）に並べる個数です。")]
    [AnimationSlider("F0", "個", 1, 20)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Grid3D)]
    public Animation GridCountX { get; } = new(5, 1, 50);

    [Display(GroupName = "2. 格子（3Dグリッド）", Name = "行数 (Y)", Description = "縦方向（Y軸）に並べる個数です。")]
    [AnimationSlider("F0", "個", 1, 20)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Grid3D)]
    public Animation GridCountY { get; } = new(3, 1, 50);

    [Display(GroupName = "2. 格子（3Dグリッド）", Name = "奥行き数 (Z)", Description = "奥行き方向（Z軸）に並べる層数です。2以上で3D格子になります。")]
    [AnimationSlider("F0", "個", 1, 15)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Grid3D)]
    public Animation GridCountZ { get; } = new(1, 1, 30);

    [Display(GroupName = "2. 格子（3Dグリッド）", Name = "横ピッチ (X)", Description = "X方向の配置間隔（ピクセル）です。")]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Grid3D)]
    public Animation GridPitchX { get; } = new(120, -5000, 5000);

    [Display(GroupName = "2. 格子（3Dグリッド）", Name = "縦ピッチ (Y)", Description = "Y方向の配置間隔（ピクセル）です。")]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Grid3D)]
    public Animation GridPitchY { get; } = new(120, -5000, 5000);

    [Display(GroupName = "2. 格子（3Dグリッド）", Name = "奥行ピッチ (Z)", Description = "Z方向の配置間隔（ピクセル）です。")]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Grid3D)]
    public Animation GridPitchZ { get; } = new(120, -5000, 5000);

    [Display(GroupName = "2. 格子（3Dグリッド）", Name = "グリッド形状", Description = "標準格子・レンガ積み・市松間引きなどの並びパターンを選択します。")]
    [EnumComboBox]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Grid3D)]
    public GridPattern GridPattern
    {
        get => gridPattern;
        set => Set(ref gridPattern, value);
    }

    [Display(GroupName = "2. 格子（3Dグリッド）", Name = "互い違いオフセット", Description = "奇数行（または奇数列）をピッチに対する割合でずらします。")]
    [AnimationSlider("F1", "%", -100, 100)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Grid3D)]
    public Animation StaggerOffset { get; } = new(0, -500, 500);

    [Display(GroupName = "2. 曲線（ベジェ / スプライン）", Name = "配置個数", Description = "曲線上に配置するオブジェクトの個数です。")]
    [AnimationSlider("F0", "個", 1, 60)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Curve)]
    public Animation CurveCount { get; } = new(10, 1, 200);

    [Display(GroupName = "2. 曲線（ベジェ / スプライン）", Name = "進行シフト", Description = "曲線に沿ってオブジェクト全体をずらします。アニメーションで流すことができます。")]
    [AnimationSlider("F1", "%", -100, 100)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Curve)]
    public Animation CurveShift { get; } = new(0, -10000, 10000);

    [Display(GroupName = "2. 曲線（ベジェ / スプライン）", Name = "制御点数", Description = "プレビュー上でドラッグ編集できる曲線の制御点の数（2〜10個）です。")]
    [AnimationSlider("F0", "点", 2, MaxControlPoints)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Curve)]
    public Animation ControlPointCount { get; } = new(4, 2, MaxControlPoints);

    [Display(GroupName = "2. 曲線（ベジェ / スプライン）", Name = "曲線タイプ", Description = "制御点間の補間アルゴリズムを選択します。")]
    [EnumComboBox]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Curve)]
    public CurveInterpolation CurveInterpolation
    {
        get => curveInterpolation;
        set => Set(ref curveInterpolation, value);
    }

    [Display(GroupName = "2. 曲線（ベジェ / スプライン）", Name = "ループ接続", Description = "ONにすると始点と終点を滑らかに繋いで閉じたパスにします。")]
    [ToggleSlider]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Curve)]
    public bool CloseCurve
    {
        get => closeCurve;
        set => Set(ref closeCurve, value);
    }

    [Display(GroupName = "2. 曲線（ベジェ / スプライン）", Name = "接線に追従", Description = "ONにすると曲線の進行方向に合わせて各オブジェクトを回転させます。")]
    [ToggleSlider]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Curve)]
    public bool AlignToTangent
    {
        get => alignToTangent;
        set => Set(ref alignToTangent, value);
    }

    [Display(GroupName = "2. 曲線（ベジェ / スプライン）", Name = "曲線ガイド表示", Description = "プレビュー上にドラッグ可能な制御点と滑らかな曲線軌道を表示します（書き出し動画には映りません）。")]
    [ToggleSlider]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Curve)]
    public bool ShowCurveGuide
    {
        get => showCurveGuide;
        set => Set(ref showCurveGuide, value);
    }

    // 曲線制御点（プレビュー上のコントローラーでドラッグ操作・UIには非表示・プロジェクト保存対象）
    [Display(AutoGenerateField = false)] public Animation CtrlP0X { get; } = new(-360, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP0Y { get; } = new(0, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP0Z { get; } = new(0, -20000, 20000);

    [Display(AutoGenerateField = false)] public Animation CtrlP1X { get; } = new(-120, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP1Y { get; } = new(-160, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP1Z { get; } = new(0, -20000, 20000);

    [Display(AutoGenerateField = false)] public Animation CtrlP2X { get; } = new(120, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP2Y { get; } = new(160, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP2Z { get; } = new(0, -20000, 20000);

    [Display(AutoGenerateField = false)] public Animation CtrlP3X { get; } = new(360, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP3Y { get; } = new(0, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP3Z { get; } = new(0, -20000, 20000);

    [Display(AutoGenerateField = false)] public Animation CtrlP4X { get; } = new(480, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP4Y { get; } = new(-120, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP4Z { get; } = new(0, -20000, 20000);

    [Display(AutoGenerateField = false)] public Animation CtrlP5X { get; } = new(600, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP5Y { get; } = new(120, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP5Z { get; } = new(0, -20000, 20000);

    [Display(AutoGenerateField = false)] public Animation CtrlP6X { get; } = new(720, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP6Y { get; } = new(-120, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP6Z { get; } = new(0, -20000, 20000);

    [Display(AutoGenerateField = false)] public Animation CtrlP7X { get; } = new(840, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP7Y { get; } = new(0, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP7Z { get; } = new(0, -20000, 20000);

    [Display(AutoGenerateField = false)] public Animation CtrlP8X { get; } = new(960, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP8Y { get; } = new(-120, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP8Z { get; } = new(0, -20000, 20000);

    [Display(AutoGenerateField = false)] public Animation CtrlP9X { get; } = new(1080, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP9Y { get; } = new(0, -20000, 20000);
    [Display(AutoGenerateField = false)] public Animation CtrlP9Z { get; } = new(0, -20000, 20000);

    internal (Animation X, Animation Y, Animation Z) GetControlPointAnimations(int index) => index switch
    {
        0 => (CtrlP0X, CtrlP0Y, CtrlP0Z),
        1 => (CtrlP1X, CtrlP1Y, CtrlP1Z),
        2 => (CtrlP2X, CtrlP2Y, CtrlP2Z),
        3 => (CtrlP3X, CtrlP3Y, CtrlP3Z),
        4 => (CtrlP4X, CtrlP4Y, CtrlP4Z),
        5 => (CtrlP5X, CtrlP5Y, CtrlP5Z),
        6 => (CtrlP6X, CtrlP6Y, CtrlP6Z),
        7 => (CtrlP7X, CtrlP7Y, CtrlP7Z),
        8 => (CtrlP8X, CtrlP8Y, CtrlP8Z),
        _ => (CtrlP9X, CtrlP9Y, CtrlP9Z),
    };

    [Display(GroupName = "2. 円形・螺旋（リング）", Name = "配置個数", Description = "円周・螺旋上に配置する個数です。")]
    [AnimationSlider("F0", "個", 1, 60)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.RingHelix)]
    public Animation RingCount { get; } = new(8, 1, 200);

    [Display(GroupName = "2. 円形・螺旋（リング）", Name = "半径 X", Description = "円の横方向の半径（ピクセル）です。")]
    [AnimationSlider("F1", "px", 0, 1000)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.RingHelix)]
    public Animation RingRadiusX { get; } = new(220, -5000, 5000);

    [Display(GroupName = "2. 円形・螺旋（リング）", Name = "半径 Y", Description = "円の縦方向の半径（ピクセル）です。")]
    [AnimationSlider("F1", "px", 0, 1000)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.RingHelix)]
    public Animation RingRadiusY { get; } = new(220, -5000, 5000);

    [Display(GroupName = "2. 円形・螺旋（リング）", Name = "展開角度", Description = "配置する円弧の角度（360°で全周、720°で2周の螺旋）です。")]
    [AnimationSlider("F1", "°", -720, 720)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.RingHelix)]
    public Animation RingArcAngle { get; } = new(360, -3600, 3600);

    [Display(GroupName = "2. 円形・螺旋（リング）", Name = "開始角度", Description = "配置を開始する角度です。アニメーションで回転させることができます。")]
    [AnimationSlider("F1", "°", -360, 360)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.RingHelix)]
    public Animation RingStartAngle { get; } = new(0, -36000, 36000);

    [Display(GroupName = "2. 円形・螺旋（リング）", Name = "螺旋ピッチ Z", Description = "1個ごとにZ軸方向へずらす距離です。0以外で3D螺旋になります。")]
    [AnimationSlider("F1", "px", -300, 300)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.RingHelix)]
    public Animation RingHelixZ { get; } = new(0, -5000, 5000);

    [Display(GroupName = "2. 円形・螺旋（リング）", Name = "外側を向く", Description = "ONにすると各オブジェクトが円の外周方向を向くように自動回転します。")]
    [ToggleSlider]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.RingHelix)]
    public bool RingFaceOutward
    {
        get => ringFaceOutward;
        set => Set(ref ringFaceOutward, value);
    }

    [Display(GroupName = "2. 3D空間散布", Name = "散布個数", Description = "3D空間内にランダム散布する個数です。")]
    [AnimationSlider("F0", "個", 1, 100)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Scatter3D)]
    public Animation ScatterCount { get; } = new(20, 1, 200);

    [Display(GroupName = "2. 3D空間散布", Name = "散布シード", Description = "3D空間散布の配置パターンを決めるシード値です。")]
    [AnimationSlider("F0", "", 0, 1000)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Scatter3D)]
    public Animation ScatterSeed { get; } = new(0, -100000, 100000);

    [Display(GroupName = "2. 3D空間散布", Name = "散布幅 X", Description = "X方向の散布範囲の幅です。")]
    [AnimationSlider("F1", "px", 0, 2000)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Scatter3D)]
    public Animation ScatterRangeX { get; } = new(800, 0, 10000);

    [Display(GroupName = "2. 3D空間散布", Name = "散布高さ Y", Description = "Y方向の散布範囲の高さです。")]
    [AnimationSlider("F1", "px", 0, 2000)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Scatter3D)]
    public Animation ScatterRangeY { get; } = new(500, 0, 10000);

    [Display(GroupName = "2. 3D空間散布", Name = "散布奥行 Z", Description = "Z方向の散布範囲の奥行きです。")]
    [AnimationSlider("F1", "px", 0, 2000)]
    [ShowPropertyEditorWhen(nameof(Style), LayoutStyle.Scatter3D)]
    public Animation ScatterRangeZ { get; } = new(500, 0, 10000);

    [Display(GroupName = "3. 連番・波打ち", Name = "連番・波打ちを有効化", Description = "ONにすると、複製番号に応じた段階的な変形・色相シフト・波打ちアニメーションを設定できます。")]
    [ToggleSlider]
    public bool UseStepTransform
    {
        get => useStepTransform;
        set => Set(ref useStepTransform, value);
    }

    [Display(GroupName = "3. 連番・波打ち", Name = "連番スケール変化", Description = "複製番号が1つ進むごとに加算されるサイズ変化量です。")]
    [AnimationSlider("F1", "%", -50, 50)]
    [ShowPropertyEditorWhen(nameof(UseStepTransform), true)]
    public Animation StepScale { get; } = new(0, -500, 500);

    [Display(GroupName = "3. 連番・波打ち", Name = "連番シフト Z", Description = "複製番号が進むごとにZ座標（奥行き）へ加算される移動量です。5x5x1でも階段状に奥行きを出せます。")]
    [AnimationSlider("F1", "px", -200, 200)]
    [ShowPropertyEditorWhen(nameof(UseStepTransform), true)]
    public Animation StepPosZ { get; } = new(0, -5000, 5000);

    [Display(GroupName = "3. 連番・波打ち", Name = "連番回転 X", Description = "複製番号が進むごとに加算されるX軸3D回転角です。")]
    [AnimationSlider("F1", "°", -90, 90)]
    [ShowPropertyEditorWhen(nameof(UseStepTransform), true)]
    public Animation StepRotX { get; } = new(0, -3600, 3600);

    [Display(GroupName = "3. 連番・波打ち", Name = "連番回転 Y", Description = "複製番号が進むごとに加算されるY軸3D回転角です。")]
    [AnimationSlider("F1", "°", -90, 90)]
    [ShowPropertyEditorWhen(nameof(UseStepTransform), true)]
    public Animation StepRotY { get; } = new(0, -3600, 3600);

    [Display(GroupName = "3. 連番・波打ち", Name = "連番回転 Z", Description = "複製番号が進むごとに加算されるZ軸回転角です。")]
    [AnimationSlider("F1", "°", -90, 90)]
    [ShowPropertyEditorWhen(nameof(UseStepTransform), true)]
    public Animation StepRotZ { get; } = new(0, -3600, 3600);

    [Display(GroupName = "3. 連番・波打ち", Name = "連番不透明度", Description = "複製番号が進むごとに加算される不透明度変化量です（負値で徐々に透明）。")]
    [AnimationSlider("F1", "%", -30, 30)]
    [ShowPropertyEditorWhen(nameof(UseStepTransform), true)]
    public Animation StepOpacity { get; } = new(0, -100, 100);

    [Display(GroupName = "3. 連番・波打ち", Name = "連番カラーシフト", Description = "複製番号が進むごとに色相をずらす角度です（虹色グラデーション展開）。")]
    [AnimationSlider("F1", "°", -180, 180)]
    [ShowPropertyEditorWhen(nameof(UseStepTransform), true)]
    public Animation StepHueShift { get; } = new(0, -3600, 3600);

    [Display(GroupName = "3. 連番・波打ち", Name = "波打ち軸", Description = "サイン波で揺らす方向（上下 Y / 手前・奥 Z / 左右 X）を選択します。")]
    [EnumComboBox]
    [ShowPropertyEditorWhen(nameof(UseStepTransform), true)]
    public WaveAxis WaveAxis
    {
        get => waveAxis;
        set => Set(ref waveAxis, value);
    }

    [Display(GroupName = "3. 連番・波打ち", Name = "波打ち振幅", Description = "サイン波でうねらせる振幅（ピクセル）です。")]
    [AnimationSlider("F1", "px", 0, 300)]
    [ShowPropertyEditorWhen(nameof(UseStepTransform), true)]
    public Animation WaveAmplitude { get; } = new(0, -5000, 5000);

    [Display(GroupName = "3. 連番・波打ち", Name = "波打ち周期", Description = "配列全体に含まれる波のサイクル数です。")]
    [AnimationSlider("F2", "回", 0.1, 10)]
    [ShowPropertyEditorWhen(nameof(UseStepTransform), true)]
    public Animation WaveFrequency { get; } = new(1, 0, 100);

    [Display(GroupName = "3. 連番・波打ち", Name = "波打ち位相", Description = "波の位相角度です。アニメーションさせるとウェーブが流れます。")]
    [AnimationSlider("F1", "°", -360, 360)]
    [ShowPropertyEditorWhen(nameof(UseStepTransform), true)]
    public Animation WavePhase { get; } = new(0, -36000, 36000);

    [Display(GroupName = "4. ランダムゆらぎ", Name = "ゆらぎシード", Description = "座標・回転・サイズ・透明度ゆらぎのパターンを決めるシード値です。")]
    [AnimationSlider("F0", "", 0, 1000)]
    public Animation RandomSeed { get; } = new(0, -100000, 100000);

    [Display(GroupName = "4. ランダムゆらぎ", Name = "座標ゆらぎ X", Description = "X座標のランダムなばらつき幅です（マイナス値で符号反転）。")]
    [AnimationSlider("F1", "px", -500, 500)]
    public Animation JitterPosX { get; } = new(0, -10000, 10000);

    [Display(GroupName = "4. ランダムゆらぎ", Name = "座標ゆらぎ Y", Description = "Y座標のランダムなばらつき幅です（マイナス値で符号反転）。")]
    [AnimationSlider("F1", "px", -500, 500)]
    public Animation JitterPosY { get; } = new(0, -10000, 10000);

    [Display(GroupName = "4. ランダムゆらぎ", Name = "座標ゆらぎ Z", Description = "Z座標（手前・奥）のランダムなばらつき幅です（マイナス値で前後反転）。5x5x1の平面タイルでもランダムに奥行きを与えられます。")]
    [AnimationSlider("F1", "px", -800, 800)]
    public Animation JitterPosZ { get; } = new(0, -10000, 10000);

    [Display(GroupName = "4. ランダムゆらぎ", Name = "Z変動する割合", Description = "全タイルのうちランダムにZ座標を動かす割合です（100%で全タイル、30%で一部のタイルだけ手前・奥に飛び出します）。")]
    [AnimationSlider("F0", "%", 0, 100)]
    public Animation JitterZChance { get; } = new(100, 0, 100);

    [Display(GroupName = "4. ランダムゆらぎ", Name = "回転ゆらぎ X", Description = "X軸3D回転のランダムなばらつき幅です（マイナス値で反転）。")]
    [AnimationSlider("F1", "°", -180, 180)]
    public Animation JitterRotX { get; } = new(0, -3600, 3600);

    [Display(GroupName = "4. ランダムゆらぎ", Name = "回転ゆらぎ Y", Description = "Y軸3D回転のランダムなばらつき幅です（マイナス値で反転）。")]
    [AnimationSlider("F1", "°", -180, 180)]
    public Animation JitterRotY { get; } = new(0, -3600, 3600);

    [Display(GroupName = "4. ランダムゆらぎ", Name = "回転ゆらぎ Z", Description = "Z軸回転のランダムなばらつき幅です（マイナス値で反転）。")]
    [AnimationSlider("F1", "°", -180, 180)]
    public Animation JitterRotZ { get; } = new(0, -3600, 3600);

    [Display(GroupName = "4. ランダムゆらぎ", Name = "サイズゆらぎ", Description = "各オブジェクトの拡大率のランダムなばらつき幅です。")]
    [AnimationSlider("F1", "%", 0, 100)]
    public Animation JitterScale { get; } = new(0, 0, 1000);

    [Display(GroupName = "4. ランダムゆらぎ", Name = "透明度ゆらぎ", Description = "各オブジェクトの不透明度をランダムに減衰させる最大割合です。")]
    [AnimationSlider("F1", "%", 0, 100)]
    public Animation JitterOpacity { get; } = new(0, 0, 100);

    [Display(GroupName = "4. ランダムゆらぎ", Name = "ランダム左右反転", Description = "ONにすると各オブジェクトを50%の確率で左右反転させます。")]
    [ToggleSlider]
    public bool RandomFlipX
    {
        get => randomFlipX;
        set => Set(ref randomFlipX, value);
    }

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "影響エリアを有効化", Description = "ONにすると、指定した3D範囲内（または範囲外）のオブジェクトだけを移動・回転・拡縮・フェードできます。")]
    [ToggleSlider]
    public bool UseField
    {
        get => useField;
        set => Set(ref useField, value);
    }

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "エリア形状", Description = "影響エリアの3D形状を選択します。")]
    [EnumComboBox]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public FieldShape FieldShape
    {
        get => fieldShape;
        set => Set(ref fieldShape, value);
    }

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "エリアガイド表示", Description = "プレビュー上にドラッグ可能なエリア中心・サイズハンドルと枠を表示します（書き出し動画には映りません）。")]
    [ToggleSlider]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public bool ShowFieldGuide
    {
        get => showFieldGuide;
        set => Set(ref showFieldGuide, value);
    }

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "エリア反転", Description = "ONにすると、エリアの「内側」ではなく「外側」にアクションを適用します。")]
    [ToggleSlider]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public bool InvertField
    {
        get => invertField;
        set => Set(ref invertField, value);
    }

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "減衰カーブ", Description = "エリア境界における効果のかかり方（イージング）を選択します。")]
    [EnumComboBox]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public FieldCurve FieldCurve
    {
        get => fieldCurve;
        set => Set(ref fieldCurve, value);
    }

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "ぼかし幅", Description = "エリア境界のグラデーション幅（%）です。小さいほど境界がくっきりします。")]
    [AnimationSlider("F0", "%", 0, 100)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldFeather { get; } = new(100, 0, 100);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "エリア中心 X", Description = "影響エリアの中心X座標です。")]
    [AnimationSlider("F1", "px", -1000, 1000)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldCenterX { get; } = new(0, -20000, 20000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "エリア中心 Y", Description = "影響エリアの中心Y座標です。")]
    [AnimationSlider("F1", "px", -1000, 1000)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldCenterY { get; } = new(0, -20000, 20000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "エリア中心 Z", Description = "影響エリアの中心Z座標です。")]
    [AnimationSlider("F1", "px", -1000, 1000)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldCenterZ { get; } = new(0, -20000, 20000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "エリア半径 X", Description = "影響エリアの横方向サイズです。")]
    [AnimationSlider("F1", "px", 1, 1500)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldRadiusX { get; } = new(400, 1, 20000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "エリア半径 Y", Description = "影響エリアの縦方向サイズです。")]
    [AnimationSlider("F1", "px", 1, 1500)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldRadiusY { get; } = new(400, 1, 20000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "エリア半径 Z", Description = "影響エリアの奥行き方向サイズです。")]
    [AnimationSlider("F1", "px", 1, 1500)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldRadiusZ { get; } = new(400, 1, 20000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "押し出し方式", Description = "エリア内のオブジェクトを移動させる方式（軸方向／反発／吸引／ランダム飛散）を選択します。")]
    [EnumComboBox]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public FieldMoveMode FieldMoveMode
    {
        get => fieldMoveMode;
        set => Set(ref fieldMoveMode, value);
    }

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "エリア乱数シード", Description = "「ランダム飛散」時の飛び散り方向・回転パターンを決めるシード値です。")]
    [AnimationSlider("F0", "", 0, 1000)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldRandomSeed { get; } = new(0, -100000, 100000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "シフト量 X", Description = "影響エリア内で加算されるX移動量です。")]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldOffsetX { get; } = new(0, -10000, 10000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "シフト量 Y", Description = "影響エリア内で加算されるY移動量です。")]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldOffsetY { get; } = new(0, -10000, 10000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "シフト量 Z", Description = "影響エリア内で加算されるZ移動量です。")]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldOffsetZ { get; } = new(0, -10000, 10000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "反発・吸引・飛散の強さ", Description = "「中心から反発」「中心へ吸引」「ランダム飛散」時の移動距離（ピクセル）です。")]
    [AnimationSlider("F1", "px", -500, 500)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldRadialStrength { get; } = new(0, -10000, 10000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "回転アクション X", Description = "影響エリア内で加算されるX軸3D回転角です。")]
    [AnimationSlider("F1", "°", -360, 360)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldRotX { get; } = new(0, -3600, 3600);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "回転アクション Y", Description = "影響エリア内で加算されるY軸3D回転角です。")]
    [AnimationSlider("F1", "°", -360, 360)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldRotY { get; } = new(0, -3600, 3600);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "回転アクション Z", Description = "影響エリア内で加算されるZ軸回転角です。")]
    [AnimationSlider("F1", "°", -360, 360)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldRotZ { get; } = new(0, -3600, 3600);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "スケールアクション", Description = "影響エリア内でのサイズ増減（-100%で消滅、+100%で2倍）です。")]
    [AnimationSlider("F1", "%", -100, 200)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldScaleDelta { get; } = new(-100, -100, 1000);

    [Display(GroupName = "5. 影響エリア（範囲・アクション）", Name = "不透明度アクション", Description = "影響エリア内での不透明度増減（-100%で完全透明）です。")]
    [AnimationSlider("F1", "%", -100, 100)]
    [ShowPropertyEditorWhen(nameof(UseField), true)]
    public Animation FieldOpacityDelta { get; } = new(0, -100, 100);

    [Display(GroupName = "6. 外部ソース連携", Name = "外部ソースを有効化", Description = "ONにすると「敷き詰めプラス：ソース登録」で登録した別アイテムを混ぜて敷き詰めます。")]
    [ToggleSlider]
    public bool UseExternalSources
    {
        get => useExternalSources;
        set => Set(ref useExternalSources, value);
    }

    [Display(GroupName = "6. 外部ソース連携", Name = "割り当て方式", Description = "外部ソースの選び方です。「指定個数をランダム置換」では全体の指定個数だけを外部ソースに差し替えます。")]
    [EnumComboBox]
    [ShowPropertyEditorWhen(nameof(UseExternalSources), true)]
    public SourceAssignMode SourceAssignMode
    {
        get => sourceAssignMode;
        set => Set(ref sourceAssignMode, value);
    }

    [Display(GroupName = "6. 外部ソース連携", Name = "先頭スロット番号", Description = "参照を開始するソーススロット番号です。例：1から2個ならスロット1と2を使用します。")]
    [AnimationSlider("F0", "番", 0, 20)]
    [ShowPropertyEditorWhen(nameof(UseExternalSources), true)]
    public Animation SourceStartSlot { get; } = new(1, 0, 99);

    [Display(GroupName = "6. 外部ソース連携", Name = "参照スロット数", Description = "先頭スロットから連続して参照するスロットの個数です。")]
    [AnimationSlider("F0", "個", 1, 20)]
    [ShowPropertyEditorWhen(nameof(UseExternalSources), true)]
    public Animation SourceSlotCount { get; } = new(1, 1, 50);

    [Display(GroupName = "6. 外部ソース連携", Name = "置換個数", Description = "全体の中から外部ソースへ差し替える個数です（※「割り当て方式」が「指定個数をランダム置換」のときに有効）。")]
    [AnimationSlider("F0", "個", 0, 100)]
    [ShowPropertyEditorWhen(nameof(UseExternalSources), true)]
    public Animation ReplaceCount { get; } = new(3, 0, 400);

    [Display(GroupName = "6. 外部ソース連携", Name = "未登録スロットの扱い", Description = "選択されたスロットにアイテムが登録されていない場合の挙動です。")]
    [EnumComboBox]
    [ShowPropertyEditorWhen(nameof(UseExternalSources), true)]
    public EmptySlotBehavior EmptySlotBehavior
    {
        get => emptySlotBehavior;
        set => Set(ref emptySlotBehavior, value);
    }

    [Display(GroupName = "6. 外部ソース連携", Name = "ソース乱数シード", Description = "ランダム選択・ランダム置換のシャッフルパターンを決めるシード値です。")]
    [AnimationSlider("F0", "", 0, 1000)]
    [ShowPropertyEditorWhen(nameof(UseExternalSources), true)]
    public Animation SourceSeed { get; } = new(0, -100000, 100000);

    public override IEnumerable<string> CreateExoVideoFilters(int keyFrameIndex, ExoOutputDescription exoOutputDescription)
        => [];

    public override IVideoEffectProcessor CreateVideoEffect(IGraphicsDevicesAndContext devices)
        => new TilingPlusEffectProcessor(devices, this);

    protected override IEnumerable<IAnimatable> GetAnimatables() =>
    [
        ElementScale, PerspectiveStrength, DepthFadeDistance, WorldRotX, WorldRotY, WorldRotZ,
        GridCountX, GridCountY, GridCountZ, GridPitchX, GridPitchY, GridPitchZ, StaggerOffset,
        CurveCount, CurveShift, ControlPointCount,
        CtrlP0X, CtrlP0Y, CtrlP0Z,
        CtrlP1X, CtrlP1Y, CtrlP1Z,
        CtrlP2X, CtrlP2Y, CtrlP2Z,
        CtrlP3X, CtrlP3Y, CtrlP3Z,
        CtrlP4X, CtrlP4Y, CtrlP4Z,
        CtrlP5X, CtrlP5Y, CtrlP5Z,
        CtrlP6X, CtrlP6Y, CtrlP6Z,
        CtrlP7X, CtrlP7Y, CtrlP7Z,
        CtrlP8X, CtrlP8Y, CtrlP8Z,
        CtrlP9X, CtrlP9Y, CtrlP9Z,
        RingCount, RingRadiusX, RingRadiusY, RingArcAngle, RingStartAngle, RingHelixZ,
        ScatterCount, ScatterSeed, ScatterRangeX, ScatterRangeY, ScatterRangeZ,
        StepScale, StepPosZ, StepRotX, StepRotY, StepRotZ, StepOpacity, StepHueShift, WaveAmplitude, WaveFrequency, WavePhase,
        RandomSeed, JitterPosX, JitterPosY, JitterPosZ, JitterZChance, JitterRotX, JitterRotY, JitterRotZ, JitterScale, JitterOpacity,
        FieldFeather, FieldCenterX, FieldCenterY, FieldCenterZ, FieldRadiusX, FieldRadiusY, FieldRadiusZ,
        FieldOffsetX, FieldOffsetY, FieldOffsetZ, FieldRadialStrength, FieldRandomSeed, FieldRotX, FieldRotY, FieldRotZ, FieldScaleDelta, FieldOpacityDelta,
        SourceStartSlot, SourceSlotCount, ReplaceCount, SourceSeed,
    ];
}
