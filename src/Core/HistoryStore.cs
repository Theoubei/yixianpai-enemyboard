using System;
using System.Collections.Generic;
using System.Globalization;
using Yx.ModSdk;

namespace EnemyBoard.Core
{
    /// <summary>
    /// 窗口大小档位与自由拖动位置持久化模型。
    /// SizeTier: 0=小, 1=中(默认), 2=大。
    /// </summary>
    public sealed class UiPrefs
    {
        public const int TierSmall = 0;
        public const int TierMedium = 1;
        public const int TierLarge = 2;

        public int SizeTier = TierMedium;
        public bool HasPosition;
        public float PosX;
        public float PosY;

        public static int ClampTier(int tier)
        {
            if (tier < TierSmall) return TierSmall;
            if (tier > TierLarge) return TierLarge;
            return tier;
        }
    }

    /// <summary>
    /// 负责 MatchHistory、DangerList 与 UiPrefs 和 ctx.Data（JSON 容器）的双向序列化。
    /// 仅使用 string / int / float / bool / List&lt;object&gt; / Dictionary&lt;string, object&gt;，
    /// 并兼容 JSON 反序列化后数字以 double 返回的情况。
    /// </summary>
    public static class HistoryStore
    {
        public const string MatchDataKey = "matchHistory";
        public const string DangerDataKey = "dangerConfig";
        public const string UiPrefsDataKey = "uiPrefs";

        public static void SaveMatch(ModData data, MatchHistory history)
        {
            if (data == null || history == null) return;
            if (!history.HasData || history.IsEnded)
            {
                data.Remove(MatchDataKey);
                return;
            }

            var root = new Dictionary<string, object>();
            root["matchKey"] = history.MatchKey ?? "";
            root["currentRound"] = history.CurrentRound;
            root["selfUid"] = history.SelfUid ?? "";
            root["nextOpponentUid"] = history.NextOpponentUid ?? "";

            var players = history.GetAllPlayers();
            var playerList = new List<object>(players.Count);
            for (int i = 0; i < players.Count; i++)
            {
                PlayerHistory ph = players[i];
                var pMap = new Dictionary<string, object>();
                pMap["uid"] = ph.Uid ?? "";
                pMap["name"] = ph.Name ?? "";
                pMap["charId"] = ph.CharacterId;
                pMap["skin"] = ph.SkinNumber;
                pMap["career"] = ph.Career;
                pMap["life"] = ph.CurrentLife;
                pMap["level"] = ph.CurrentLevel;
                pMap["exp"] = ph.CurrentExp;
                pMap["extraMaxHp"] = ph.CurrentExtraMaxHp;
                pMap["maxHp"] = ph.CurrentTotalMaxHp;
                pMap["talents"] = IntArrayToObjList(ph.CurrentTalents);
                pMap["eliminated"] = ph.IsEliminated;
                pMap["isSelf"] = ph.IsSelf;

                var roundList = new List<object>(ph.Rounds.Count);
                for (int r = 0; r < ph.Rounds.Count; r++)
                {
                    RoundSnapshot snap = ph.Rounds[r];
                    var rMap = new Dictionary<string, object>();
                    rMap["r"] = snap.Round;
                    rMap["lv"] = snap.Level;
                    rMap["hp"] = snap.Life;
                    rMap["exp"] = snap.Exp;
                    rMap["ehp"] = snap.ExtraMaxHp;
                    rMap["mhp"] = snap.TotalMaxHp;
                    rMap["cards"] = IntArrayToObjList(snap.CardIds);
                    rMap["talents"] = IntArrayToObjList(snap.Talents);
                    roundList.Add(rMap);
                }

                pMap["rounds"] = roundList;
                playerList.Add(pMap);
            }

            root["players"] = playerList;
            data.Set(MatchDataKey, root);
        }

        public static void ClearMatch(ModData data)
        {
            if (data == null) return;
            data.Remove(MatchDataKey);
        }

        public static bool LoadMatch(ModData data, MatchHistory history)
        {
            if (data == null || history == null) return false;
            history.Clear();
            if (!data.Has(MatchDataKey)) return false;

            Dictionary<string, object> root = data.Get<Dictionary<string, object>>(MatchDataKey, null);
            if (root == null) return false;

            history.MatchKey = GetStr(root, "matchKey", "");
            history.CurrentRound = GetInt(root, "currentRound", 0);
            history.SelfUid = GetStr(root, "selfUid", "");
            history.NextOpponentUid = GetStr(root, "nextOpponentUid", "");

            List<object> playerList = GetList(root, "players");
            if (playerList != null)
            {
                for (int i = 0; i < playerList.Count; i++)
                {
                    Dictionary<string, object> pMap = playerList[i] as Dictionary<string, object>;
                    if (pMap == null) continue;
                    string uid = GetStr(pMap, "uid", "");
                    if (string.IsNullOrEmpty(uid)) continue;

                    var ph = new PlayerHistory(uid, GetStr(pMap, "name", uid));
                    ph.CharacterId = GetInt(pMap, "charId", 0);
                    ph.SkinNumber = GetInt(pMap, "skin", 0);
                    ph.Career = GetInt(pMap, "career", 0);
                    ph.CurrentLife = GetInt(pMap, "life", 0);
                    ph.CurrentLevel = GetInt(pMap, "level", 0);
                    ph.CurrentExp = GetInt(pMap, "exp", 0);
                    ph.CurrentExtraMaxHp = GetInt(pMap, "extraMaxHp", 0);
                    ph.CurrentTotalMaxHp = GetInt(pMap, "maxHp", CardIdMath.FallbackBaseMaxHp(ph.CurrentLevel) + ph.CurrentExtraMaxHp);
                    ph.CurrentTalents = ObjListToIntArray(GetList(pMap, "talents"));
                    ph.IsEliminated = GetBool(pMap, "eliminated", false);
                    ph.IsSelf = GetBool(pMap, "isSelf", false);

                    List<object> roundList = GetList(pMap, "rounds");
                    if (roundList != null)
                    {
                        for (int r = 0; r < roundList.Count; r++)
                        {
                            Dictionary<string, object> rMap = roundList[r] as Dictionary<string, object>;
                            if (rMap == null) continue;
                            int round = GetInt(rMap, "r", 0);
                            if (round <= 0) continue;
                            int level = GetInt(rMap, "lv", 0);
                            int life = GetInt(rMap, "hp", 0);
                            int exp = GetInt(rMap, "exp", 0);
                            int extraMaxHp = GetInt(rMap, "ehp", 0);
                            int totalMaxHp = GetInt(rMap, "mhp", CardIdMath.FallbackBaseMaxHp(level) + extraMaxHp);
                            int[] cardIds = ObjListToIntArray(GetList(rMap, "cards"));
                            int[] talents = ObjListToIntArray(GetList(rMap, "talents"));

                            ph.UpsertRound(new RoundSnapshot(round, level, life, exp, extraMaxHp, totalMaxHp, cardIds, talents));
                        }
                    }

                    history.RestorePlayer(ph);
                }
            }

            return history.HasData;
        }

        public static void SaveDanger(ModData data, DangerList danger)
        {
            if (data == null || danger == null) return;

            var root = new Dictionary<string, object>();
            var disabledBuiltins = new List<object>();
            var manualCards = new List<object>();

            List<DangerEntry> entries = danger.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                DangerEntry e = entries[i];
                if (e.IsBuiltin)
                {
                    if (!e.Enabled && !string.IsNullOrEmpty(e.Name))
                    {
                        disabledBuiltins.Add(e.Name);
                    }
                }
                else
                {
                    var m = new Dictionary<string, object>();
                    m["name"] = e.Name ?? "";
                    m["baseId"] = e.BaseId;
                    m["enabled"] = e.Enabled;
                    manualCards.Add(m);
                }
            }

            root["disabledBuiltins"] = disabledBuiltins;
            root["manualCards"] = manualCards;
            data.Set(DangerDataKey, root);
        }

        public static void LoadDanger(ModData data, DangerList danger)
        {
            if (danger == null) return;
            danger.ResetToDefaults();
            if (data == null || !data.Has(DangerDataKey)) return;

            Dictionary<string, object> root = data.Get<Dictionary<string, object>>(DangerDataKey, null);
            if (root == null) return;

            List<object> disabledBuiltins = GetList(root, "disabledBuiltins");
            if (disabledBuiltins != null)
            {
                for (int i = 0; i < disabledBuiltins.Count; i++)
                {
                    string name = ToStr(disabledBuiltins[i], "");
                    if (!string.IsNullOrEmpty(name))
                    {
                        danger.SetBuiltinEnabled(name, false);
                    }
                }
            }

            List<object> manualCards = GetList(root, "manualCards");
            if (manualCards != null)
            {
                for (int i = 0; i < manualCards.Count; i++)
                {
                    Dictionary<string, object> m = manualCards[i] as Dictionary<string, object>;
                    if (m == null) continue;
                    string name = GetStr(m, "name", "");
                    int baseId = GetInt(m, "baseId", 0);
                    bool enabled = GetBool(m, "enabled", true);
                    danger.AddManual(name, baseId, enabled);
                }
            }
        }

        public static void SaveUiPrefs(ModData data, UiPrefs prefs)
        {
            if (data == null || prefs == null) return;
            var root = new Dictionary<string, object>();
            root["sizeTier"] = UiPrefs.ClampTier(prefs.SizeTier);
            root["hasPos"] = prefs.HasPosition;
            root["posX"] = (double)prefs.PosX;
            root["posY"] = (double)prefs.PosY;
            data.Set(UiPrefsDataKey, root);
        }

        public static void LoadUiPrefs(ModData data, UiPrefs prefs)
        {
            if (prefs == null) return;
            prefs.SizeTier = UiPrefs.TierMedium;
            prefs.HasPosition = false;
            prefs.PosX = 0f;
            prefs.PosY = 0f;
            if (data == null || !data.Has(UiPrefsDataKey)) return;

            Dictionary<string, object> root = data.Get<Dictionary<string, object>>(UiPrefsDataKey, null);
            if (root == null) return;

            prefs.SizeTier = UiPrefs.ClampTier(GetInt(root, "sizeTier", UiPrefs.TierMedium));
            prefs.HasPosition = GetBool(root, "hasPos", false);
            prefs.PosX = GetFloat(root, "posX", 0f);
            prefs.PosY = GetFloat(root, "posY", 0f);
        }

        static float GetFloat(Dictionary<string, object> map, string key, float fallback)
        {
            object v;
            if (!map.TryGetValue(key, out v) || v == null) return fallback;
            if (v is float) return (float)v;
            if (v is double) return (float)(double)v;
            if (v is int) return (float)(int)v;
            if (v is long) return (float)(long)v;
            string s = v as string;
            if (s != null)
            {
                float parsed;
                if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                {
                    return parsed;
                }
            }
            return fallback;
        }

        static string GetStr(Dictionary<string, object> map, string key, string fallback)
        {
            object v;
            if (!map.TryGetValue(key, out v)) return fallback;
            return ToStr(v, fallback);
        }

        static int GetInt(Dictionary<string, object> map, string key, int fallback)
        {
            object v;
            if (!map.TryGetValue(key, out v)) return fallback;
            return ToInt(v, fallback);
        }

        static bool GetBool(Dictionary<string, object> map, string key, bool fallback)
        {
            object v;
            if (!map.TryGetValue(key, out v)) return fallback;
            if (v is bool) return (bool)v;
            string s = v as string;
            if (s != null)
            {
                if (string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return false;
            }
            return fallback;
        }

        static List<object> IntArrayToObjList(int[] arr)
        {
            int len = arr != null ? arr.Length : 0;
            var list = new List<object>(len);
            for (int i = 0; i < len; i++) list.Add(arr[i]);
            return list;
        }

        static int[] ObjListToIntArray(List<object> list)
        {
            if (list == null || list.Count == 0) return new int[0];
            int[] arr = new int[list.Count];
            for (int i = 0; i < list.Count; i++) arr[i] = ToInt(list[i], 0);
            return arr;
        }

        static List<object> GetList(Dictionary<string, object> map, string key)
        {
            object v;
            if (!map.TryGetValue(key, out v)) return null;
            return v as List<object>;
        }

        static string ToStr(object v, string fallback)
        {
            if (v == null) return fallback;
            string s = v as string;
            if (s != null) return s;
            return fallback;
        }

        static int ToInt(object v, int fallback)
        {
            if (v == null) return fallback;
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            if (v is double) return (int)Math.Round((double)v);
            if (v is float) return (int)Math.Round((float)v);
            string s = v as string;
            if (s != null)
            {
                int parsed;
                if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                {
                    return parsed;
                }
            }
            return fallback;
        }
    }
}
