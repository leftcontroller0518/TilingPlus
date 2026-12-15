using System.ComponentModel.DataAnnotations;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Exo;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Effects;

namespace TilingPlus.Effects;

[VideoEffect(
    "敷き詰めプラス：ソース登録",
    [VideoEffectCategories.Composition, VideoEffectCategories.Drawing],
    ["敷き詰めプラス", "ソース登録", "クローナー", "外部ソース", "tiling", "source", "register"],
    IsAviUtlSupported = false)]
public class TilingPlusSourceEffect : VideoEffectBase
{
    private bool hideOriginal = true;
    private bool bakeItemTransform = false;

    public override string Label => $"敷き詰めプラス：ソース登録 [スロット {(int)Math.Round(SlotNumber.Values[0].Value)}]";

    [Display(GroupName = "ソース登録設定", Name = "スロット番号", Description = "このアイテムを登録するソーススロット番号（0〜99）。敷き詰めプラス側の「先頭スロット番号」から参照されます。")]
    [AnimationSlider("F0", "番", 0, 20)]
    public Animation SlotNumber { get; } = new(1, 0, 99);

    [Display(GroupName = "ソース登録設定", Name = "元アイテムを非表示", Description = "ONにすると、ソース登録用アイテム自体は画面に表示せず、敷き詰めプラス側でのみ描画します。")]
    [ToggleSlider]
    public bool HideOriginal
    {
        get => hideOriginal;
        set => Set(ref hideOriginal, value);
    }

    [Display(GroupName = "ソース登録設定", Name = "アイテム拡大・回転を反映", Description = "ONにすると、ソース登録アイテム自身の拡大率・Z回転・不透明度を反映した状態で登録します。")]
    [ToggleSlider]
    public bool BakeItemTransform
    {
        get => bakeItemTransform;
        set => Set(ref bakeItemTransform, value);
    }

    public override IEnumerable<string> CreateExoVideoFilters(int keyFrameIndex, ExoOutputDescription exoOutputDescription)
        => [];

    public override IVideoEffectProcessor CreateVideoEffect(IGraphicsDevicesAndContext devices)
        => new TilingPlusSourceProcessor(devices, this);

    protected override IEnumerable<IAnimatable> GetAnimatables()
        => [SlotNumber];
}
