#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using EnemyBoard.Core;
using Proto;
using Yx.ModSdk.Unity;

namespace EnemyBoard.Game
{
    /// <summary>
    /// 只读协议提取器：将服务器下发的 Proto.GameStatus 转为 Core 层的 MatchFrame。
    /// 绝不发包、绝不读取 lastRoundData.handCards；观战/回放模式下完全返回 null。
    /// </summary>
    public static class StatusReader
    {
        /// <summary>
        /// 检测当前是否处于观战、裁判或回放模式。
        /// </summary>
        public static bool IsObserverOrReplay()
        {
            try
            {
                if (SceneDetector.IsObserver()) return true;
            }
            catch (Exception)
            {
            }

            try
            {
                BattleManager bm = BattleManager.Instance;
                if (bm != null && (bm.isSpectating || bm.isJudge || bm.replaying || bm.isRealtimeSpectating))
                {
                    return true;
                }
            }
            catch (Exception)
            {
            }

            return false;
        }

        /// <summary>
        /// 仅从本机内存读取当前对局状态（用于热重载后立刻同步，不发送任何网络请求）。
        /// </summary>
        public static GameStatus TryReadInMemoryStatus()
        {
            try
            {
                BattleManager bm = BattleManager.Instance;
                if (bm == null) return null;
                return bm.currentGameStatus;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// 将 Proto.GameStatus 提取为纯 Core 的 MatchFrame；观战/回放或无效状态返回 null。
        /// </summary>
        public static MatchFrame Extract(GameStatus status)
        {
            if (status == null) return null;
            if (IsObserverOrReplay()) return null;

            var frame = new MatchFrame();
            frame.Round = status.round;
            frame.IsEnded = status.isEnded;
            frame.MatchKey = BuildMatchKey(status);
            frame.SelfUid = ResolveSelfUid(status);

            List<BattlePlayerData> players = status.battlePlayerDatas;
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    BattlePlayerData bp = players[i];
                    if (bp == null || string.IsNullOrEmpty(bp.uid)) continue;

                    var pf = new PlayerFrame();
                    pf.Uid = bp.uid;
                    pf.Name = !string.IsNullOrEmpty(bp.username) ? bp.username : bp.uid;
                    pf.CharacterId = bp.characterId;
                    pf.SkinNumber = bp.skinNumber;
                    pf.Career = (int)bp.career;
                    pf.CurrentLife = bp.life;
                    pf.CurrentLevel = (int)bp.level;
                    pf.CurrentExp = bp.exp;
                    pf.CurrentExtraMaxHp = bp.extraMaxHp;
                    pf.CurrentTotalMaxHp = ResolveBaseMaxHp(bp.level) + bp.extraMaxHp;
                    pf.CurrentTalents = CopyIntList(bp.talents);
                    pf.IsEliminated = bp.settled || bp.life <= 0;
                    pf.IsSelf = !string.IsNullOrEmpty(frame.SelfUid)
                        && string.Equals(bp.uid, frame.SelfUid, StringComparison.Ordinal);
                    pf.NextOpponentUid = bp.nextOpponent ?? "";

                    if (pf.IsSelf && !string.IsNullOrEmpty(pf.NextOpponentUid))
                    {
                        frame.NextOpponentUid = pf.NextOpponentUid;
                    }

                    // 只读取 lastRoundData 中的场上摆牌（usedCards）、境界、命元、修为、额外血限与仙命，绝不碰 handCards
                    BattlePlayerLastRoundData last = bp.lastRoundData;
                    if (last != null)
                    {
                        pf.HasLastRound = true;
                        pf.LastRoundLevel = (int)last.level;
                        pf.LastRoundLife = last.life;
                        pf.LastRoundExp = last.exp;
                        pf.LastRoundExtraMaxHp = last.extraMaxHp;
                        pf.LastRoundTotalMaxHp = ResolveBaseMaxHp(last.level) + last.extraMaxHp;
                        pf.LastRoundUsedCards = CopyIntList(last.usedCards);
                        pf.LastRoundTalents = CopyIntList(last.talents);
                    }

                    frame.Players.Add(pf);
                }
            }

            return frame;
        }

        static int[] CopyIntList(List<int> list)
        {
            if (list == null || list.Count == 0) return new int[0];
            int[] arr = new int[list.Count];
            for (int i = 0; i < list.Count; i++) arr[i] = list[i];
            return arr;
        }

        static int ResolveBaseMaxHp(Level level)
        {
            try
            {
                LevelConfig conf = CardFactory.FindLevelConfig(level);
                if (conf != null && conf.baseMaxHp > 0) return conf.baseMaxHp;
            }
            catch (Exception)
            {
            }
            return CardIdMath.FallbackBaseMaxHp((int)level);
        }

        static string BuildMatchKey(GameStatus status)
        {
            if (status.beginTs > 0)
            {
                return "ts_" + status.beginTs.ToString(CultureInfo.InvariantCulture);
            }
            if (status.codeId > 0)
            {
                return "code_" + status.codeId.ToString(CultureInfo.InvariantCulture);
            }
            return "";
        }

        static string ResolveSelfUid(GameStatus status)
        {
            try
            {
                string uid = GameClientUtil.uid;
                if (!string.IsNullOrEmpty(uid)) return uid;
            }
            catch (Exception)
            {
            }

            try
            {
                if (status.playerPrivateData != null && !string.IsNullOrEmpty(status.playerPrivateData.uid))
                {
                    return status.playerPrivateData.uid;
                }
            }
            catch (Exception)
            {
            }

            try
            {
                BattlePlayerData self = GameStatusExtension.GetSelfBattlePlayerData(status);
                if (self != null && !string.IsNullOrEmpty(self.uid))
                {
                    return self.uid;
                }
            }
            catch (Exception)
            {
            }

            return "";
        }
    }
}
#endif
