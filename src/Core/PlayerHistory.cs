using System;
using System.Collections.Generic;

namespace EnemyBoard.Core
{
    /// <summary>
    /// 单个玩家在当前对局中的实时状态、角色/副职/仙命信息与历轮摆牌记录（Rounds 按回合倒序排列）。
    /// </summary>
    public sealed class PlayerHistory
    {
        public string Uid;
        public string Name;
        public int CharacterId;
        public int SkinNumber;
        public int Career;
        public int CurrentLife;
        public int CurrentLevel;
        public int CurrentExp;
        public int CurrentExtraMaxHp;
        public int CurrentTotalMaxHp;
        public int[] CurrentTalents = new int[0];
        public bool IsEliminated;
        public bool IsSelf;

        readonly List<RoundSnapshot> _rounds = new List<RoundSnapshot>();

        public PlayerHistory(string uid, string name)
        {
            Uid = uid ?? "";
            Name = !string.IsNullOrEmpty(name) ? name : Uid;
        }

        /// <summary>
        /// 按回合倒序（最新在前）的快照列表。
        /// </summary>
        public List<RoundSnapshot> Rounds
        {
            get { return _rounds; }
        }

        public int RoundCount
        {
            get { return _rounds.Count; }
        }

        public RoundSnapshot FindRound(int round)
        {
            for (int i = 0; i < _rounds.Count; i++)
            {
                if (_rounds[i].Round == round) return _rounds[i];
            }
            return null;
        }

        public RoundSnapshot FindPreviousRound(int beforeRound)
        {
            RoundSnapshot best = null;
            for (int i = 0; i < _rounds.Count; i++)
            {
                RoundSnapshot s = _rounds[i];
                if (s.Round < beforeRound && (best == null || s.Round > best.Round))
                {
                    best = s;
                }
            }
            return best;
        }

        public bool UpsertRound(RoundSnapshot snapshot)
        {
            if (snapshot == null || snapshot.Round <= 0) return false;

            for (int i = 0; i < _rounds.Count; i++)
            {
                RoundSnapshot existing = _rounds[i];
                if (existing.Round == snapshot.Round)
                {
                    if (existing.EqualsContent(snapshot)) return false;
                    if (existing.HasAnyCard && !snapshot.HasAnyCard) return false;
                    _rounds[i] = snapshot;
                    return true;
                }
            }

            int insertAt = _rounds.Count;
            for (int i = 0; i < _rounds.Count; i++)
            {
                if (snapshot.Round > _rounds[i].Round)
                {
                    insertAt = i;
                    break;
                }
            }
            _rounds.Insert(insertAt, snapshot);
            return true;
        }

        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(Name)) return Name;
                return Uid ?? "";
            }
        }
    }
}
