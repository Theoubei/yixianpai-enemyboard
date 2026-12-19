using System;
using System.Collections.Generic;
using System.Text;

namespace EnemyBoard.Core
{
    /// <summary>
    /// 卡牌名称与基础 ID 解析接口（自有接口，无泛型方法，完全满足 ILRuntime 约束）。
    /// </summary>
    public interface ICardNameResolver
    {
        string GetName(int cardId);
        int GetBaseId(int cardId);
    }

    public sealed class DangerEntry
    {
        public string Name;
        public int BaseId;
        public bool IsBuiltin;
        public bool Enabled;
        public string Note;
        public string[] Aliases;

        public DangerEntry(string name, int baseId, bool isBuiltin, bool enabled, string note, string[] aliases)
        {
            Name = name ?? "";
            BaseId = baseId;
            IsBuiltin = isBuiltin;
            Enabled = enabled;
            Note = note ?? "";
            Aliases = aliases ?? new string[0];
        }

        public DangerEntry(string name, int baseId, bool isBuiltin, bool enabled, string note)
            : this(name, baseId, isBuiltin, enabled, note, null)
        {
        }

        public bool MatchesName(string candidate)
        {
            if (string.IsNullOrEmpty(candidate)) return false;
            string trimmed = candidate.Trim();
            if (trimmed.Length == 0) return false;
            if (!string.IsNullOrEmpty(Name) && string.Equals(Name, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (Aliases != null)
            {
                for (int i = 0; i < Aliases.Length; i++)
                {
                    if (!string.IsNullOrEmpty(Aliases[i])
                        && string.Equals(Aliases[i], trimmed, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public string DisplayLabel
        {
            get
            {
                if (!string.IsNullOrEmpty(Name)) return Name;
                if (BaseId > 0) return "#" + CardIdMath.IntText(BaseId);
                return "(未命名)";
            }
        }
    }

    public sealed class DangerHit
    {
        public int BaseId;
        public int CardId;
        public string CardName;
        public int LatestRound;
        public int SeenRounds;

        public DangerHit(int baseId, int cardId, string cardName, int latestRound)
        {
            BaseId = baseId;
            CardId = cardId;
            CardName = cardName ?? "";
            LatestRound = latestRound;
            SeenRounds = 1;
        }
    }

    /// <summary>
    /// 危险牌清单管理（内置可逐条开关 + 手动增删 + 别名兼容）与按基础卡 ID 匹配逻辑。
    /// </summary>
    public sealed class DangerList
    {
        readonly List<DangerEntry> _entries = new List<DangerEntry>();

        public DangerList()
        {
            ResetToDefaults();
        }

        public List<DangerEntry> Entries
        {
            get { return _entries; }
        }

        public int EnabledCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i].Enabled) count++;
                }
                return count;
            }
        }

        public void ResetToDefaults()
        {
            _entries.Clear();
            DefaultDangerDef[] defs = DefaultDangerCards.CreateDefaults();
            for (int i = 0; i < defs.Length; i++)
            {
                DefaultDangerDef d = defs[i];
                if (d == null || string.IsNullOrEmpty(d.Name)) continue;
                _entries.Add(new DangerEntry(d.Name, 0, true, true, d.Note, d.Aliases));
            }
        }

        public DangerEntry FindEntry(string name, int baseId)
        {
            int normalizedBase = baseId > 0 ? CardIdMath.GetBaseCardId(baseId) : 0;
            string trimmed = name != null ? name.Trim() : "";

            for (int i = 0; i < _entries.Count; i++)
            {
                DangerEntry e = _entries[i];
                if (normalizedBase > 0 && e.BaseId > 0 && e.BaseId == normalizedBase) return e;
                if (e.MatchesName(trimmed)) return e;
            }
            return null;
        }

        public bool AddManual(string name, int baseId)
        {
            return AddManual(name, baseId, true);
        }

        public bool AddManual(string name, int baseId, bool enabled)
        {
            string trimmed = name != null ? name.Trim() : "";
            int normalizedBase = baseId > 0 ? CardIdMath.GetBaseCardId(baseId) : 0;
            if (string.IsNullOrEmpty(trimmed) && normalizedBase <= 0) return false;

            DangerEntry existing = FindEntry(trimmed, normalizedBase);
            if (existing != null)
            {
                bool changed = false;
                if (normalizedBase > 0 && existing.BaseId <= 0)
                {
                    existing.BaseId = normalizedBase;
                    changed = true;
                }
                if (!string.IsNullOrEmpty(trimmed) && string.IsNullOrEmpty(existing.Name))
                {
                    existing.Name = trimmed;
                    changed = true;
                }
                if (enabled && !existing.Enabled)
                {
                    existing.Enabled = true;
                    changed = true;
                }
                return changed;
            }

            _entries.Add(new DangerEntry(trimmed, normalizedBase, false, enabled, "手动添加", null));
            return true;
        }

        public bool RemoveManualAt(int index)
        {
            if (index < 0 || index >= _entries.Count) return false;
            if (_entries[index].IsBuiltin) return false;
            _entries.RemoveAt(index);
            return true;
        }

        public bool RemoveManual(string name, int baseId)
        {
            int normalizedBase = baseId > 0 ? CardIdMath.GetBaseCardId(baseId) : 0;
            string trimmed = name != null ? name.Trim() : "";

            for (int i = 0; i < _entries.Count; i++)
            {
                DangerEntry e = _entries[i];
                if (e.IsBuiltin) continue;
                bool matchId = normalizedBase > 0 && e.BaseId > 0 && e.BaseId == normalizedBase;
                bool matchName = e.MatchesName(trimmed);
                if (matchId || matchName)
                {
                    _entries.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 取消一张已启用危险牌的预警（用于历史卡面双击取消）：
        /// 手动添加的直接移除，内置默认的则关闭启用状态。返回是否发生变化。
        /// </summary>
        public bool CancelDanger(string name, int baseId)
        {
            int normalizedBase = baseId > 0 ? CardIdMath.GetBaseCardId(baseId) : 0;
            string trimmed = name != null ? name.Trim() : "";
            bool changed = false;

            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                DangerEntry e = _entries[i];
                bool matchId = normalizedBase > 0 && e.BaseId > 0 && e.BaseId == normalizedBase;
                bool matchName = e.MatchesName(trimmed);
                if (!matchId && !matchName) continue;

                if (e.IsBuiltin)
                {
                    if (e.Enabled)
                    {
                        e.Enabled = false;
                        changed = true;
                    }
                }
                else
                {
                    _entries.RemoveAt(i);
                    changed = true;
                }
            }

            return changed;
        }

        public bool SetEnabledAt(int index, bool enabled)
        {
            if (index < 0 || index >= _entries.Count) return false;
            if (_entries[index].Enabled == enabled) return false;
            _entries[index].Enabled = enabled;
            return true;
        }

        public bool SetBuiltinEnabled(string name, bool enabled)
        {
            if (string.IsNullOrEmpty(name)) return false;
            for (int i = 0; i < _entries.Count; i++)
            {
                DangerEntry e = _entries[i];
                if (!e.IsBuiltin) continue;
                if (e.MatchesName(name))
                {
                    if (e.Enabled == enabled) return false;
                    e.Enabled = enabled;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 将牌名（或别名）绑定到游戏内的基础卡 ID，同时把显示名同步为官方卡名（若命中别名）。
        /// </summary>
        public int BindBaseId(string officialName, int baseId)
        {
            if (string.IsNullOrEmpty(officialName) || baseId <= 0) return 0;
            int normalizedBase = CardIdMath.GetBaseCardId(baseId);
            int updated = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                DangerEntry e = _entries[i];
                if (e.MatchesName(officialName))
                {
                    if (e.BaseId != normalizedBase)
                    {
                        e.BaseId = normalizedBase;
                        updated++;
                    }
                    // 若是别名命中的官方卡表名，保留原名到别名并把主名同步为游戏官方名
                    if (!string.Equals(e.Name, officialName, StringComparison.OrdinalIgnoreCase))
                    {
                        string oldName = e.Name;
                        e.Name = officialName;
                        AddAliasIfMissing(e, oldName);
                    }
                }
            }
            return updated;
        }

        static void AddAliasIfMissing(DangerEntry e, string alias)
        {
            if (e == null || string.IsNullOrEmpty(alias)) return;
            if (e.Aliases != null)
            {
                for (int i = 0; i < e.Aliases.Length; i++)
                {
                    if (string.Equals(e.Aliases[i], alias, StringComparison.OrdinalIgnoreCase)) return;
                }
            }
            int oldLen = e.Aliases != null ? e.Aliases.Length : 0;
            string[] next = new string[oldLen + 1];
            for (int i = 0; i < oldLen; i++) next[i] = e.Aliases[i];
            next[oldLen] = alias;
            e.Aliases = next;
        }

        public bool IsDanger(int cardId, int baseId, string cardName)
        {
            int resolvedBase = baseId > 0 ? CardIdMath.GetBaseCardId(baseId) : CardIdMath.GetBaseCardId(cardId);
            for (int i = 0; i < _entries.Count; i++)
            {
                DangerEntry e = _entries[i];
                if (!e.Enabled) continue;

                if (e.BaseId > 0 && resolvedBase > 0 && e.BaseId == resolvedBase)
                {
                    return true;
                }

                if (e.MatchesName(cardName))
                {
                    if (e.BaseId <= 0 && resolvedBase > 0) e.BaseId = resolvedBase;
                    return true;
                }
            }
            return false;
        }

        public List<DangerHit> FindHits(PlayerHistory player, ICardNameResolver resolver)
        {
            var hits = new List<DangerHit>();
            if (player == null || player.RoundCount == 0) return hits;

            var byKey = new Dictionary<string, DangerHit>();
            var rounds = player.Rounds;

            for (int r = 0; r < rounds.Count; r++)
            {
                RoundSnapshot snap = rounds[r];
                if (snap == null || snap.CardIds == null) continue;

                var seenThisRound = new Dictionary<string, string>();

                for (int c = 0; c < snap.CardIds.Length; c++)
                {
                    int cardId = snap.CardIds[c];
                    if (cardId <= 0) continue;

                    int baseId = resolver != null ? resolver.GetBaseId(cardId) : CardIdMath.GetBaseCardId(cardId);
                    if (baseId <= 0) baseId = CardIdMath.GetBaseCardId(cardId);
                    string cardName = resolver != null ? resolver.GetName(cardId) : "";

                    if (!IsDanger(cardId, baseId, cardName)) continue;

                    string key = baseId > 0
                        ? "id:" + CardIdMath.IntText(baseId)
                        : "name:" + (cardName ?? "");

                    if (seenThisRound.ContainsKey(key)) continue;
                    seenThisRound[key] = "1";

                    DangerHit existing;
                    if (byKey.TryGetValue(key, out existing))
                    {
                        existing.SeenRounds++;
                        if (snap.Round > existing.LatestRound)
                        {
                            existing.LatestRound = snap.Round;
                            existing.CardId = cardId;
                            if (!string.IsNullOrEmpty(cardName)) existing.CardName = cardName;
                        }
                    }
                    else
                    {
                        string display = !string.IsNullOrEmpty(cardName)
                            ? cardName
                            : ResolveLabelByBaseId(baseId, cardId);
                        var hit = new DangerHit(baseId, cardId, display, snap.Round);
                        byKey[key] = hit;
                        hits.Add(hit);
                    }
                }
            }

            return hits;
        }

        string ResolveLabelByBaseId(int baseId, int fallbackCardId)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                DangerEntry e = _entries[i];
                if (e.BaseId > 0 && e.BaseId == baseId && !string.IsNullOrEmpty(e.Name))
                {
                    return e.Name;
                }
            }
            return "#" + CardIdMath.IntText(fallbackCardId);
        }

        public static string FormatAlertMessage(string opponentName, List<DangerHit> hits)
        {
            if (hits == null || hits.Count == 0) return "";
            var sb = new StringBuilder(128);
            sb.Append("危险牌预警");
            if (!string.IsNullOrEmpty(opponentName))
            {
                sb.Append("[");
                sb.Append(opponentName);
                sb.Append("]");
            }
            sb.Append("：");

            int limit = hits.Count > 4 ? 4 : hits.Count;
            for (int i = 0; i < limit; i++)
            {
                if (i > 0) sb.Append("、");
                DangerHit h = hits[i];
                sb.Append(h.CardName);
                sb.Append("(R");
                sb.Append(CardIdMath.IntText(h.LatestRound));
                sb.Append(")");
            }
            if (hits.Count > limit)
            {
                sb.Append(" 等");
                sb.Append(CardIdMath.IntText(hits.Count));
                sb.Append("张");
            }
            return sb.ToString();
        }
    }
}
