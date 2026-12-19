using System;

namespace EnemyBoard.Core
{
    /// <summary>
    /// 每轮公开关键数值的纯客观格式化器（仅记录数值与相对上一轮的纯增量，不做任何异常预警或仙命推算）。
    /// </summary>
    public static class RoundStatFormatter
    {
        public static string FormatRoundBadge(RoundSnapshot snap)
        {
            if (snap == null) return "";
            string realm = CardIdMath.RealmName(snap.Level);
            string baseText = "第" + CardIdMath.IntText(snap.Round) + "轮";
            return !string.IsNullOrEmpty(realm) ? (baseText + "·" + realm) : baseText;
        }

        public static string FormatLife(int life)
        {
            return "命元 " + CardIdMath.IntText(life);
        }

        public static string FormatExp(int exp, bool hasPrev, int prevExp)
        {
            string val = "修为 " + CardIdMath.IntText(exp);
            if (!hasPrev) return val;
            int delta = exp - prevExp;
            return val + "(" + CardIdMath.SignedIntText(delta) + ")";
        }

        public static string FormatMaxHp(int totalMaxHp, bool hasPrev, int prevTotalMaxHp)
        {
            string val = "血限 " + CardIdMath.IntText(totalMaxHp);
            if (!hasPrev) return val;
            int delta = totalMaxHp - prevTotalMaxHp;
            return val + "(" + CardIdMath.SignedIntText(delta) + ")";
        }

        public static string FormatSnapshotExp(RoundSnapshot snap, RoundSnapshot prevSnap)
        {
            if (snap == null) return "";
            if (prevSnap == null) return FormatExp(snap.Exp, false, 0);
            return FormatExp(snap.Exp, true, prevSnap.Exp);
        }

        public static string FormatSnapshotMaxHp(RoundSnapshot snap, RoundSnapshot prevSnap)
        {
            if (snap == null) return "";
            if (prevSnap == null) return FormatMaxHp(snap.TotalMaxHp, false, 0);
            return FormatMaxHp(snap.TotalMaxHp, true, prevSnap.TotalMaxHp);
        }

        public static string FormatPlayerLiveSummary(PlayerHistory player, bool isNextOpponent)
        {
            if (player == null) return "等待对局状态...";

            string prefix = isNextOpponent ? "下轮：" : "";
            string realm = CardIdMath.RealmName(player.CurrentLevel);
            string realmPart = !string.IsNullOrEmpty(realm) ? (" · " + realm) : "";

            RoundSnapshot latest = player.RoundCount > 0 ? player.Rounds[0] : null;
            bool hasPrev = latest != null;
            string expPart = FormatExp(player.CurrentExp, hasPrev, hasPrev ? latest.Exp : 0);
            string hpPart = FormatMaxHp(player.CurrentTotalMaxHp, hasPrev, hasPrev ? latest.TotalMaxHp : 0);

            return prefix + player.DisplayName
                + realmPart
                + " · " + FormatLife(player.CurrentLife)
                + " · " + expPart
                + " · " + hpPart;
        }
    }
}
