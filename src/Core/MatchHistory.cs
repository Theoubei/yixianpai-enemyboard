using System;
using System.Collections.Generic;

namespace EnemyBoard.Core
{
    /// <summary>
    /// 单次协议帧中某位玩家的提取数据（纯 Core DTO，不依赖 Proto.*）。
    /// </summary>
    public sealed class PlayerFrame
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
        public int[] CurrentTalents;
        public bool IsEliminated;
        public bool IsSelf;
        public string NextOpponentUid;
        public bool HasLastRound;
        public int LastRoundLevel;
        public int LastRoundLife;
        public int LastRoundExp;
        public int LastRoundExtraMaxHp;
        public int LastRoundTotalMaxHp;
        public int[] LastRoundUsedCards;
        public int[] LastRoundTalents;
    }

    /// <summary>
    /// 单次协议帧提取的整局视图（只读解析自 Proto.GameStatus）。
    /// </summary>
    public sealed class MatchFrame
    {
        public string MatchKey;
        public int Round;
        public bool IsEnded;
        public string SelfUid;
        public string NextOpponentUid;
        public readonly List<PlayerFrame> Players = new List<PlayerFrame>();
    }

    public sealed class IngestResult
    {
        public bool MatchReset;
        public bool MatchEnded;
        public bool RoundAdvanced;
        public bool Changed;
    }

    /// <summary>
    /// 当前对局的全部玩家摆牌历史管理器。
    /// 只保留当前对局；换局或对局结束时自动清空。
    /// </summary>
    public sealed class MatchHistory
    {
        readonly Dictionary<string, PlayerHistory> _byUid = new Dictionary<string, PlayerHistory>();
        readonly List<PlayerHistory> _ordered = new List<PlayerHistory>();

        public string MatchKey = "";
        public int CurrentRound;
        public string SelfUid = "";
        public string NextOpponentUid = "";
        public bool IsEnded;

        public bool HasData
        {
            get { return _ordered.Count > 0 || !string.IsNullOrEmpty(MatchKey) || CurrentRound > 0; }
        }

        public int PlayerCount
        {
            get { return _ordered.Count; }
        }

        public void Clear()
        {
            _byUid.Clear();
            _ordered.Clear();
            MatchKey = "";
            CurrentRound = 0;
            SelfUid = "";
            NextOpponentUid = "";
            IsEnded = false;
        }

        /// <summary>
        /// 摄入一次 GameStatus 提取帧，按 (round - 1) 累积每位玩家的上一轮摆牌与数值快照。
        /// </summary>
        public IngestResult Ingest(MatchFrame frame)
        {
            var res = new IngestResult();
            if (frame == null) return res;

            if (frame.IsEnded)
            {
                bool hadData = HasData;
                Clear();
                IsEnded = true;
                res.MatchEnded = true;
                res.MatchReset = hadData;
                res.Changed = hadData;
                return res;
            }

            IsEnded = false;

            string incomingKey = frame.MatchKey ?? "";
            bool keyChanged = !string.IsNullOrEmpty(incomingKey)
                && !string.IsNullOrEmpty(MatchKey)
                && !string.Equals(MatchKey, incomingKey, StringComparison.Ordinal);
            bool roundRegressedToStart = frame.Round == 1 && CurrentRound > 1;

            if (keyChanged || roundRegressedToStart)
            {
                Clear();
                res.MatchReset = true;
                res.Changed = true;
            }

            if (!string.IsNullOrEmpty(incomingKey) && !string.Equals(MatchKey, incomingKey, StringComparison.Ordinal))
            {
                MatchKey = incomingKey;
                res.Changed = true;
            }

            if (frame.Round > CurrentRound)
            {
                CurrentRound = frame.Round;
                res.RoundAdvanced = true;
                res.Changed = true;
            }
            else if (CurrentRound == 0 && frame.Round > 0)
            {
                CurrentRound = frame.Round;
                res.Changed = true;
            }

            if (!string.IsNullOrEmpty(frame.SelfUid) && !string.Equals(SelfUid, frame.SelfUid, StringComparison.Ordinal))
            {
                SelfUid = frame.SelfUid;
                res.Changed = true;
            }

            string resolvedNextOpponent = frame.NextOpponentUid ?? "";
            int snapshotRound = frame.Round > 1 ? frame.Round - 1 : 0;

            for (int i = 0; i < frame.Players.Count; i++)
            {
                PlayerFrame pf = frame.Players[i];
                if (pf == null || string.IsNullOrEmpty(pf.Uid)) continue;

                PlayerHistory ph;
                if (!_byUid.TryGetValue(pf.Uid, out ph))
                {
                    ph = new PlayerHistory(pf.Uid, pf.Name);
                    _byUid[pf.Uid] = ph;
                    _ordered.Add(ph);
                    res.Changed = true;
                }

                string newName = !string.IsNullOrEmpty(pf.Name) ? pf.Name : ph.Name;
                if (!string.Equals(ph.Name, newName, StringComparison.Ordinal))
                {
                    ph.Name = newName;
                    res.Changed = true;
                }
                if (pf.CharacterId > 0 && ph.CharacterId != pf.CharacterId)
                {
                    ph.CharacterId = pf.CharacterId;
                    res.Changed = true;
                }
                if (ph.SkinNumber != pf.SkinNumber)
                {
                    ph.SkinNumber = pf.SkinNumber;
                    res.Changed = true;
                }
                if (pf.Career > 0 && ph.Career != pf.Career)
                {
                    ph.Career = pf.Career;
                    res.Changed = true;
                }
                if (pf.CurrentTalents != null && !CardIdMath.IntArrayEquals(ph.CurrentTalents, pf.CurrentTalents))
                {
                    ph.CurrentTalents = CardIdMath.CopyIntArray(pf.CurrentTalents);
                    res.Changed = true;
                }
                if (ph.CurrentLife != pf.CurrentLife)
                {
                    ph.CurrentLife = pf.CurrentLife;
                    res.Changed = true;
                }
                if (ph.CurrentLevel != pf.CurrentLevel)
                {
                    ph.CurrentLevel = pf.CurrentLevel;
                    res.Changed = true;
                }
                if (ph.CurrentExp != pf.CurrentExp)
                {
                    ph.CurrentExp = pf.CurrentExp;
                    res.Changed = true;
                }
                if (ph.CurrentExtraMaxHp != pf.CurrentExtraMaxHp)
                {
                    ph.CurrentExtraMaxHp = pf.CurrentExtraMaxHp;
                    res.Changed = true;
                }
                int currTotalHp = pf.CurrentTotalMaxHp > 0
                    ? pf.CurrentTotalMaxHp
                    : (CardIdMath.FallbackBaseMaxHp(pf.CurrentLevel) + pf.CurrentExtraMaxHp);
                if (ph.CurrentTotalMaxHp != currTotalHp)
                {
                    ph.CurrentTotalMaxHp = currTotalHp;
                    res.Changed = true;
                }
                if (ph.IsEliminated != pf.IsEliminated)
                {
                    ph.IsEliminated = pf.IsEliminated;
                    res.Changed = true;
                }

                bool isSelf = pf.IsSelf || (!string.IsNullOrEmpty(SelfUid) && string.Equals(pf.Uid, SelfUid, StringComparison.Ordinal));
                if (ph.IsSelf != isSelf)
                {
                    ph.IsSelf = isSelf;
                    res.Changed = true;
                }

                if (isSelf && string.IsNullOrEmpty(resolvedNextOpponent) && !string.IsNullOrEmpty(pf.NextOpponentUid))
                {
                    resolvedNextOpponent = pf.NextOpponentUid;
                }

                if (snapshotRound >= 1 && pf.HasLastRound && pf.LastRoundUsedCards != null && pf.LastRoundUsedCards.Length > 0)
                {
                    int snapTotalHp = pf.LastRoundTotalMaxHp > 0
                        ? pf.LastRoundTotalMaxHp
                        : (CardIdMath.FallbackBaseMaxHp(pf.LastRoundLevel) + pf.LastRoundExtraMaxHp);
                    var snap = new RoundSnapshot(
                        snapshotRound,
                        pf.LastRoundLevel,
                        pf.LastRoundLife,
                        pf.LastRoundExp,
                        pf.LastRoundExtraMaxHp,
                        snapTotalHp,
                        pf.LastRoundUsedCards,
                        pf.LastRoundTalents);
                    if (snap.HasAnyCard && ph.UpsertRound(snap))
                    {
                        res.Changed = true;
                    }
                }
            }

            if (!string.IsNullOrEmpty(resolvedNextOpponent) && !string.Equals(NextOpponentUid, resolvedNextOpponent, StringComparison.Ordinal))
            {
                NextOpponentUid = resolvedNextOpponent;
                res.Changed = true;
            }

            return res;
        }

        public void RestorePlayer(PlayerHistory player)
        {
            if (player == null || string.IsNullOrEmpty(player.Uid)) return;
            if (_byUid.ContainsKey(player.Uid)) return;
            _byUid[player.Uid] = player;
            _ordered.Add(player);
        }

        public PlayerHistory GetPlayer(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return null;
            PlayerHistory ph;
            if (_byUid.TryGetValue(uid, out ph)) return ph;
            return null;
        }

        public PlayerHistory GetNextOpponent()
        {
            if (string.IsNullOrEmpty(NextOpponentUid)) return null;
            return GetPlayer(NextOpponentUid);
        }

        public List<PlayerHistory> GetAllPlayers()
        {
            var list = new List<PlayerHistory>(_ordered.Count);
            for (int i = 0; i < _ordered.Count; i++) list.Add(_ordered[i]);
            return list;
        }

        public List<PlayerHistory> GetSelectableOpponents()
        {
            var result = new List<PlayerHistory>(_ordered.Count);
            PlayerHistory next = GetNextOpponent();
            if (next != null && !next.IsSelf)
            {
                result.Add(next);
            }

            for (int i = 0; i < _ordered.Count; i++)
            {
                PlayerHistory ph = _ordered[i];
                if (ph.IsSelf) continue;
                if (next != null && string.Equals(ph.Uid, next.Uid, StringComparison.Ordinal)) continue;
                result.Add(ph);
            }

            if (result.Count == 0)
            {
                for (int i = 0; i < _ordered.Count; i++) result.Add(_ordered[i]);
            }

            return result;
        }
    }
}
