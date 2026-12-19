using System;
using System.Globalization;

namespace EnemyBoard.Core
{
    /// <summary>
    /// 与游戏内 CardFactory.GetBaseCardId / GetCardRarity 对齐的纯数学辅助方法（可在纯 Core / TestHost 运行）。
    /// </summary>
    public static class CardIdMath
    {
        public const int NormalAttackCardId = 286;

        public static int GetBaseCardId(int cardId)
        {
            if (cardId <= 0) return 0;
            int rarity = (cardId / 10000) % 100;
            int baseId = cardId - rarity * 10000;
            return baseId > 0 ? baseId : cardId;
        }

        public static int GetStarLevel(int cardId)
        {
            if (cardId <= 0) return 0;
            int rarity = (cardId / 10000) % 100;
            if (rarity >= 0 && rarity <= 2) return rarity + 1;
            return 1;
        }

        public static int CardCopyCost(int cardId)
        {
            if (cardId <= 0 || cardId == NormalAttackCardId) return 0;
            int star = GetStarLevel(cardId);
            if (star == 3) return 4;
            if (star == 2) return 2;
            return 1;
        }

        public static string RealmName(int level)
        {
            switch (level)
            {
                case 1: return "炼气";
                case 2: return "筑基";
                case 3: return "金丹";
                case 4: return "元婴";
                case 5: return "化神";
                case 6: return "返虚";
                default: return "";
            }
        }

        public static int FallbackBaseMaxHp(int level)
        {
            switch (level)
            {
                case 1: return 40;
                case 2: return 45;
                case 3: return 52;
                case 4: return 62;
                case 5: return 75;
                case 6: return 90;
                default: return 40;
            }
        }

        public static string IntText(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        public static string SignedIntText(int value)
        {
            if (value >= 0) return "+" + value.ToString(CultureInfo.InvariantCulture);
            return value.ToString(CultureInfo.InvariantCulture);
        }

        public static bool IntArrayEquals(int[] a, int[] b)
        {
            int lenA = a != null ? a.Length : 0;
            int lenB = b != null ? b.Length : 0;
            if (lenA != lenB) return false;
            for (int i = 0; i < lenA; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        public static int[] CopyIntArray(int[] src)
        {
            if (src == null || src.Length == 0) return new int[0];
            int[] dst = new int[src.Length];
            Array.Copy(src, dst, src.Length);
            return dst;
        }

        public static bool ContainsInt(int[] arr, int target)
        {
            if (arr == null) return false;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] == target) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 某一轮某位玩家的场上摆牌与公开数值快照（含境界、命元、修为、血限与该轮已选仙命，不记录手牌）。
    /// </summary>
    public sealed class RoundSnapshot
    {
        public int Round;
        public int Level;
        public int Life;
        public int Exp;
        public int ExtraMaxHp;
        public int TotalMaxHp;
        public int[] CardIds;
        public int[] Talents;

        public RoundSnapshot(int round, int level, int life, int[] cardIds)
            : this(round, level, life, 0, 0, CardIdMath.FallbackBaseMaxHp(level), cardIds, null)
        {
        }

        public RoundSnapshot(int round, int level, int life, int exp, int extraMaxHp, int totalMaxHp, int[] cardIds)
            : this(round, level, life, exp, extraMaxHp, totalMaxHp, cardIds, null)
        {
        }

        public RoundSnapshot(int round, int level, int life, int exp, int extraMaxHp, int totalMaxHp, int[] cardIds, int[] talents)
        {
            Round = round;
            Level = level;
            Life = life;
            Exp = exp;
            ExtraMaxHp = extraMaxHp;
            TotalMaxHp = totalMaxHp > 0 ? totalMaxHp : (CardIdMath.FallbackBaseMaxHp(level) + extraMaxHp);
            CardIds = CardIdMath.CopyIntArray(cardIds);
            Talents = CardIdMath.CopyIntArray(talents);
        }

        public bool HasAnyCard
        {
            get
            {
                if (CardIds == null) return false;
                for (int i = 0; i < CardIds.Length; i++)
                {
                    if (CardIds[i] > 0) return true;
                }
                return false;
            }
        }

        public int BoardCardCopyCount
        {
            get
            {
                if (CardIds == null) return 0;
                int sum = 0;
                for (int i = 0; i < CardIds.Length; i++)
                {
                    sum += CardIdMath.CardCopyCost(CardIds[i]);
                }
                return sum;
            }
        }

        public bool EqualsContent(RoundSnapshot other)
        {
            if (other == null) return false;
            if (Round != other.Round
                || Level != other.Level
                || Life != other.Life
                || Exp != other.Exp
                || ExtraMaxHp != other.ExtraMaxHp
                || TotalMaxHp != other.TotalMaxHp)
            {
                return false;
            }
            if (!CardIdMath.IntArrayEquals(CardIds, other.CardIds)) return false;
            if (!CardIdMath.IntArrayEquals(Talents, other.Talents)) return false;
            return true;
        }
    }
}
