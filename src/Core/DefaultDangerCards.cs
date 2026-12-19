namespace EnemyBoard.Core
{
    public sealed class DefaultDangerDef
    {
        public readonly string Name;
        public readonly string Note;
        public readonly string[] Aliases;

        public DefaultDangerDef(string name, string note, params string[] aliases)
        {
            Name = name;
            Note = note;
            Aliases = aliases ?? new string[0];
        }
    }

    /// <summary>
    /// 内置 15 张正式预设危险牌清单。
    /// 运行时进入游戏后会自动根据官方卡表（含别名兼容）绑定到对应的基础卡 ID。
    /// </summary>
    public static class DefaultDangerCards
    {
        public static DefaultDangerDef[] CreateDefaults()
        {
            return new DefaultDangerDef[]
            {
                new DefaultDangerDef("星弈·虎", "七星阁·虚弱防爆发"),
                new DefaultDangerDef("星弈·断", "七星阁·打断关键牌"),
                new DefaultDangerDef("万法归灵剑", "云灵剑宗·高爆发斩杀"),
                new DefaultDangerDef("冰灵护体丹", "炼丹师·护体防斩杀"),
                new DefaultDangerDef("弱体符", "符咒师·虚弱减伤"),
                new DefaultDangerDef("扰心符", "符咒师·干扰节奏"),
                new DefaultDangerDef("万邪入体咒", "符咒师·多负面破防", "万邪入体符"),
                new DefaultDangerDef("镇魂封元符", "符咒师·镇魂封元"),
                new DefaultDangerDef("幽绪乱心曲", "琴师·多段克制", "幽虚乱心曲"),
                new DefaultDangerDef("天音困仙曲", "琴师·封禁再动"),
                new DefaultDangerDef("九煞破灵曲", "琴师·破灵干扰"),
                new DefaultDangerDef("噬仙古藤", "灵植师·变异再动反制"),
                new DefaultDangerDef("缚仙古藤", "灵植师·再动限制"),
                new DefaultDangerDef("冰封雪莲", "灵植师·高防对策"),
                new DefaultDangerDef("冰封血莲", "灵植师·变异防御对策")
            };
        }
    }
}
