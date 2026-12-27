using ns;

namespace ns.Net
{
    /// <summary>
    /// 桌下藏身点：无门机构，仅声明桌子对应的动画参数映射
    /// </summary>
    public class NetDeskHideout : NetHideout
    {
        public override HideoutType HideoutType => HideoutType.Desk;

        public override string GetHideAnimPara(AnimPara animPara)
            => animPara != null ? animPara.hideDeskAnim : string.Empty;

        protected override string GetFoundAnimPara(AnimPara animPara)
            => animPara != null ? animPara.isFoundDeskAnim : string.Empty;

        public override string GetEnemySearchAnimPara(ZombieAnimPara animPara)
            => animPara?.searchPara != null && animPara.searchPara.Count > 0
                ? animPara.searchPara[0]
                : string.Empty;
    }
}