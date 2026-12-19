#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using EnemyBoard.Core;
using Proto;

namespace EnemyBoard.Game
{
    public sealed class CardCatalogItem
    {
        public readonly int BaseId;
        public readonly string Name;

        public CardCatalogItem(int baseId, string name)
        {
            BaseId = baseId;
            Name = name ?? "";
        }
    }

    /// <summary>
    /// 单张卡牌的静态只读元数据缓存，供剥离式原生卡面池零开销复用。
    /// </summary>
    public sealed class CardMeta
    {
        public readonly int CardId;
        public readonly int BaseId;
        public readonly int StarLevel;
        public readonly int RealmLevel;
        public readonly int AnimaCost;
        public readonly int HpCost;
        public readonly string Name;
        public readonly string RichDescription;
        public readonly string ArtSpriteAddr;
        public readonly string FrameSpriteAddr;
        public readonly string BottomSpriteAddr;
        public readonly bool IsNormalAttack;

        public CardMeta(
            int cardId,
            int baseId,
            int starLevel,
            int realmLevel,
            int animaCost,
            int hpCost,
            string name,
            string richDescription,
            string artSpriteAddr,
            string frameSpriteAddr,
            string bottomSpriteAddr,
            bool isNormalAttack)
        {
            CardId = cardId;
            BaseId = baseId;
            StarLevel = starLevel;
            RealmLevel = realmLevel;
            AnimaCost = animaCost;
            HpCost = hpCost;
            Name = name ?? "";
            RichDescription = richDescription ?? "";
            ArtSpriteAddr = artSpriteAddr ?? "";
            FrameSpriteAddr = frameSpriteAddr ?? "";
            BottomSpriteAddr = bottomSpriteAddr ?? "";
            IsNormalAttack = isNormalAttack;
        }
    }

    /// <summary>
    /// 游戏卡表只读查询与缓存：cardId → 完整视觉元数据（名称/星级/消耗/富文本描述/卡画/原版卡框/门派卡底），以及按牌名模糊检索。
    /// 使用 string 键字典以规避 ILRuntime YX014 值类型泛型告警。
    /// </summary>
    public sealed class CardNames : ICardNameResolver
    {
        readonly Dictionary<string, CardMeta> _metaByCardId = new Dictionary<string, CardMeta>();
        readonly List<CardCatalogItem> _catalog = new List<CardCatalogItem>();
        readonly Dictionary<string, CardCatalogItem> _itemByLowerName = new Dictionary<string, CardCatalogItem>();
        bool _catalogLoaded;

        public bool IsCatalogLoaded
        {
            get { return _catalogLoaded; }
        }

        public bool EnsureCatalogLoaded()
        {
            if (_catalogLoaded) return true;
            try
            {
                List<CardConfig> all = ConfigManager.GetCardConfigs((SeasonMechanismType)0, true);
                if (all == null || all.Count == 0) return false;

                _catalog.Clear();
                _itemByLowerName.Clear();
                var seenBaseKeys = new Dictionary<string, CardCatalogItem>();

                for (int i = 0; i < all.Count; i++)
                {
                    CardConfig c = all[i];
                    if (c == null || c.id <= 0 || c.obsolete) continue;

                    string displayName = SafeTranslateName(c.id, c.name);
                    if (string.IsNullOrEmpty(displayName)) continue;

                    int baseId = SafeBaseId(c.id);
                    string key = CardIdMath.IntText(baseId);

                    CardCatalogItem item;
                    if (!seenBaseKeys.TryGetValue(key, out item))
                    {
                        item = new CardCatalogItem(baseId, displayName);
                        seenBaseKeys[key] = item;
                        _catalog.Add(item);
                    }

                    string lower = displayName.ToLowerInvariant();
                    if (!_itemByLowerName.ContainsKey(lower))
                    {
                        _itemByLowerName[lower] = item;
                    }
                    if (!string.IsNullOrEmpty(c.name))
                    {
                        string rawLower = c.name.ToLowerInvariant();
                        if (!_itemByLowerName.ContainsKey(rawLower))
                        {
                            _itemByLowerName[rawLower] = item;
                        }
                    }
                }

                _catalogLoaded = _catalog.Count > 0;
                return _catalogLoaded;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// 将 DangerList 中已配置的牌名（含别名）解析并回填为游戏内的基础卡 ID。
        /// </summary>
        public int ResolveDangerIds(DangerList danger)
        {
            if (danger == null) return 0;
            if (!EnsureCatalogLoaded()) return 0;

            int updated = 0;
            List<DangerEntry> entries = danger.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                DangerEntry e = entries[i];
                if (e == null || e.BaseId > 0) continue;

                CardCatalogItem found = FindCatalogByName(e.Name);
                if (found == null && e.Aliases != null)
                {
                    for (int a = 0; a < e.Aliases.Length; a++)
                    {
                        found = FindCatalogByName(e.Aliases[a]);
                        if (found != null) break;
                    }
                }

                if (found != null && found.BaseId > 0)
                {
                    updated += danger.BindBaseId(found.Name, found.BaseId);
                }
            }
            return updated;
        }

        CardCatalogItem FindCatalogByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            CardCatalogItem found;
            if (_itemByLowerName.TryGetValue(name.Trim().ToLowerInvariant(), out found))
            {
                return found;
            }
            return null;
        }

        public CardMeta GetMeta(int cardId)
        {
            if (cardId <= 0) return null;

            string key = CardIdMath.IntText(cardId);
            CardMeta cached;
            if (_metaByCardId.TryGetValue(key, out cached)) return cached;

            bool isNormalAttack = cardId == ConfigManager.SPECIAL_NORMAL_ATTACK_ID;
            int baseId = SafeBaseId(cardId);
            int star = CardIdMath.GetStarLevel(cardId);
            int realmLevel = 1;
            int animaCost = 0;
            int hpCost = 0;
            string name = "";
            string richDesc = "";
            string frameAddr = "";
            string bottomAddr = "";

            try
            {
                CardConfig conf = CardFactory.FindCardConfig(cardId);
                if (conf != null)
                {
                    if (conf.rarity >= 0 && conf.rarity <= 2) star = conf.rarity + 1;
                    realmLevel = (int)conf.level;
                    // 对齐游戏原版 CardItem.ApplyCardFace：仅 conf.anima < 0 表示消耗灵气
                    animaCost = conf.anima < 0 ? -conf.anima : 0;
                    hpCost = conf.hpCost != 0 ? (conf.hpCost < 0 ? -conf.hpCost : conf.hpCost) : 0;
                    name = SafeTranslateName(cardId, conf.name);
                    richDesc = SafeRichDescription(conf);
                    frameAddr = SafeFrameSpriteAddr(conf);
                    bottomAddr = SafeBottomSpriteAddr(conf);
                }
            }
            catch (Exception)
            {
            }

            if (string.IsNullOrEmpty(name))
            {
                name = SafeTranslateName(cardId, "");
            }
            if (string.IsNullOrEmpty(name))
            {
                name = isNormalAttack ? "普通攻击" : ("#" + key);
            }
            if (isNormalAttack && string.IsNullOrEmpty(richDesc))
            {
                richDesc = "3攻";
            }
            if (string.IsNullOrEmpty(frameAddr))
            {
                int r = star > 0 ? (star - 1) : 0;
                frameAddr = "CardUI_" + LevelKey(realmLevel) + "_" + CardIdMath.IntText(r);
            }

            string artAddr = SafeArtSpriteAddr(baseId);
            var meta = new CardMeta(
                cardId,
                baseId,
                isNormalAttack ? 0 : star,
                realmLevel,
                animaCost,
                hpCost,
                name,
                richDesc,
                artAddr,
                frameAddr,
                bottomAddr,
                isNormalAttack);

            if (!name.StartsWith("#", StringComparison.Ordinal))
            {
                _metaByCardId[key] = meta;
            }
            return meta;
        }

        public int GetBaseId(int cardId)
        {
            CardMeta meta = GetMeta(cardId);
            return meta != null ? meta.BaseId : 0;
        }

        public string GetName(int cardId)
        {
            if (cardId <= 0) return "空位";
            CardMeta meta = GetMeta(cardId);
            return meta != null ? meta.Name : ("#" + CardIdMath.IntText(cardId));
        }

        public int GetStarLevel(int cardId)
        {
            CardMeta meta = GetMeta(cardId);
            return meta != null ? meta.StarLevel : 0;
        }

        public string FormatCardWithStar(int cardId)
        {
            if (cardId <= 0) return "空";
            CardMeta meta = GetMeta(cardId);
            if (meta == null) return "#" + CardIdMath.IntText(cardId);
            if (meta.IsNormalAttack || meta.StarLevel <= 0) return meta.Name;
            return meta.Name + " " + CardIdMath.IntText(meta.StarLevel) + "星";
        }

        public List<CardCatalogItem> SearchCatalog(string query, int maxResults)
        {
            var results = new List<CardCatalogItem>();
            if (maxResults <= 0 || string.IsNullOrEmpty(query)) return results;
            string trimmed = query.Trim();
            if (trimmed.Length == 0) return results;

            EnsureCatalogLoaded();

            int numericId;
            if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out numericId) && numericId > 0)
            {
                int baseId = SafeBaseId(numericId);
                string name = GetName(numericId);
                if (!string.IsNullOrEmpty(name) && !name.StartsWith("#", StringComparison.Ordinal))
                {
                    results.Add(new CardCatalogItem(baseId, name));
                    return results;
                }
            }

            if (!_catalogLoaded) return results;

            var exact = new List<CardCatalogItem>();
            var prefix = new List<CardCatalogItem>();
            var partial = new List<CardCatalogItem>();

            for (int i = 0; i < _catalog.Count; i++)
            {
                CardCatalogItem item = _catalog[i];
                if (string.Equals(item.Name, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    exact.Add(item);
                }
                else if (item.Name.StartsWith(trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    prefix.Add(item);
                }
                else if (item.Name.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    partial.Add(item);
                }
            }

            AppendUpTo(results, exact, maxResults);
            AppendUpTo(results, prefix, maxResults);
            AppendUpTo(results, partial, maxResults);
            return results;
        }

        static void AppendUpTo(List<CardCatalogItem> target, List<CardCatalogItem> source, int maxResults)
        {
            for (int i = 0; i < source.Count && target.Count < maxResults; i++)
            {
                target.Add(source[i]);
            }
        }

        static int SafeBaseId(int cardId)
        {
            try
            {
                int r = CardFactory.GetBaseCardId(cardId);
                if (r > 0) return r;
            }
            catch (Exception)
            {
            }
            return CardIdMath.GetBaseCardId(cardId);
        }

        static string SafeTranslateName(int cardId, string fallbackName)
        {
            try
            {
                string translated = TranslateUtil.GetCardNameTranslate(cardId);
                if (!string.IsNullOrEmpty(translated)) return translated;
            }
            catch (Exception)
            {
            }
            return fallbackName ?? "";
        }

        static string SafeRichDescription(CardConfig conf)
        {
            if (conf == null) return "";
            try
            {
                string rich = ConfigExtension.ParseDescription(conf, null);
                if (!string.IsNullOrEmpty(rich)) return rich;
            }
            catch (Exception)
            {
            }
            try
            {
                string plain = ConfigExtension.ParsePlainDescription(conf);
                if (!string.IsNullOrEmpty(plain)) return plain;
            }
            catch (Exception)
            {
            }
            return conf.desc ?? "";
        }

        static string SafeFrameSpriteAddr(CardConfig conf)
        {
            if (conf == null) return "";
            try
            {
                string lvKey = LevelKey((int)conf.level);
                if (conf.subcategory == Subcategory.DreamCard)
                {
                    return "DreamCardUI_" + lvKey;
                }
                int rarity = conf.rarity >= 0 && conf.rarity <= 2 ? conf.rarity : 0;
                return "CardUI_" + lvKey + "_" + CardIdMath.IntText(rarity);
            }
            catch (Exception)
            {
                return "";
            }
        }

        static string SafeBottomSpriteAddr(CardConfig conf)
        {
            if (conf == null) return "";
            try
            {
                return AssetNameUtil.GetCardBottomSpritePath(conf) ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        static string SafeArtSpriteAddr(int baseId)
        {
            if (baseId <= 0) return "";
            try
            {
                return AssetNameUtil.GetCardSpriteName(baseId, 0, null) ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        static string LevelKey(int levelInt)
        {
            switch (levelInt)
            {
                case 1: return "LianQi";
                case 2: return "ZhuJi";
                case 3: return "JinDan";
                case 4: return "YuanYing";
                case 5: return "HuaShen";
                case 6: return "FanXu";
                default: return "LianQi";
            }
        }
    }
}
#endif
