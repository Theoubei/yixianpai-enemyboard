#if YX_GAME
using System;
using EnemyBoard.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Yx.ModSdk;
using Yx.ModSdk.Unity;

namespace EnemyBoard.Game
{
    /// <summary>
    /// 单次加载并剥离战斗/ILR 脚本的原版 "CardItem" 纯视觉模板缓存：
    ///   - 整个生命周期最多调用 1 次 Addressables 实例化（在未激活父节点下进行，不触发 CardItem.OnInit）；
    ///   - 立即剥离所有 ILRComponentBridge 与战斗/动效子节点，只保留原生卡底/卡框/卡画/竖排卡名/彩字描述/消耗角标；
    ///   - 池化卡槽通过 UnityEngine.Object.Instantiate 直接克隆纯视觉模板，切换对手与滚轮翻页全程 0 Instantiate / 0 Destroy。
    /// </summary>
    public sealed class NativeCardTemplateCache
    {
        GameObject _holder;
        GameObject _template;
        bool _triedLoad;
        float _nativeW = 220f;
        float _nativeH = 326f;

        public float NativeWidth { get { return _nativeW; } }
        public float NativeHeight { get { return _nativeH; } }

        public GameObject CloneVisual(Transform hostParent, Transform templateOwner, ModContext ctx)
        {
            if (hostParent == null) return null;
            EnsureTemplate(templateOwner, ctx);
            if (_template == null) return null;

            try
            {
                GameObject clone = UnityEngine.Object.Instantiate(_template, hostParent, false);
                if (clone != null)
                {
                    clone.name = "NativeVisualCard";
                    clone.SetActive(true);
                }
                return clone;
            }
            catch (Exception)
            {
                return null;
            }
        }

        void EnsureTemplate(Transform owner, ModContext ctx)
        {
            if (_triedLoad) return;
            _triedLoad = true;
            if (owner == null) return;

            try
            {
                _holder = new GameObject("YxEnemyBoardCardTemplateHolder", typeof(RectTransform));
                _holder.transform.SetParent(owner, false);
                _holder.SetActive(false);

                GameObject raw = ProjectUtils.InstantiateAddressablePrefab("CardItem", _holder.transform);
                if (raw == null) return;

                // 1. 立即剥离所有 ILRComponentBridge，杜绝克隆体触发 ILRuntime 卡牌战斗生命周期
                ILRComponentBridge[] bridges = raw.GetComponentsInChildren<ILRComponentBridge>(true);
                for (int i = 0; i < bridges.Length; i++)
                {
                    if (bridges[i] != null) UnityEngine.Object.DestroyImmediate(bridges[i]);
                }

                // 2. 删除非展示用战斗/背面/动效子节点，显著降低克隆体节点数与渲染开销
                DestroyDeepChild(raw.transform, "CardBack");
                DestroyDeepChild(raw.transform, "DelayShowAnim");
                DestroyDeepChild(raw.transform, "AllTypeFlag");
                DestroyDeepChild(raw.transform, "UpgradableFX");
                DestroyDeepChild(raw.transform, "KeywordsDescPos");
                DestroyDeepChild(raw.transform, "FaceFlashImage");
                DestroyDeepChild(raw.transform, "MixedCardFaceRoot");
                DestroyDeepChild(raw.transform, "HoleCardFlag");
                DestroyDeepChild(raw.transform, "BackAnimRoot");
                DestroyDeepChild(raw.transform, "FrontAnimRoot");

                Transform cardFace = FindDeep(raw.transform, "CardFace");
                if (cardFace != null) cardFace.gameObject.SetActive(true);

                // 隐藏英文卡名层（严格防止误关中文 NameLabel 共同父节点）
                Transform nameZh = FindDeep(raw.transform, "NameLabel");
                Transform nameEn = FindDeep(raw.transform, "NameLabel_EN");
                if (nameEn != null)
                {
                    if (nameEn.parent != null && nameEn.parent != raw.transform && (nameZh == null || nameEn.parent != nameZh.parent))
                    {
                        nameEn.parent.gameObject.SetActive(false);
                    }
                    else
                    {
                        nameEn.gameObject.SetActive(false);
                    }
                }

                // 3. 关闭全部 raycastTarget，统一由外层点击按钮接管
                CanvasGroup cg = raw.GetComponent<CanvasGroup>();
                if (cg == null) cg = raw.AddComponent<CanvasGroup>();
                cg.blocksRaycasts = false;
                cg.interactable = false;

                Graphic[] graphics = raw.GetComponentsInChildren<Graphic>(true);
                for (int i = 0; i < graphics.Length; i++)
                {
                    if (graphics[i] != null) graphics[i].raycastTarget = false;
                }

                RectTransform rt = raw.GetComponent<RectTransform>();
                if (rt != null)
                {
                    if (rt.rect.width > 10f) _nativeW = rt.rect.width;
                    if (rt.rect.height > 10f) _nativeH = rt.rect.height;
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = Vector2.zero;
                }

                // 校验必备视觉节点存在
                if (FindDeep(raw.transform, "Icon") == null
                    || FindDeep(raw.transform, "LevelBG") == null
                    || nameZh == null)
                {
                    ReleaseHolder();
                    return;
                }

                _template = raw;
            }
            catch (Exception ex)
            {
                if (ctx != null) ctx.Log.Debug("构建原生 CardItem 剥离模板失败，将自动降级显示：" + ex.Message);
                ReleaseHolder();
            }
        }

        void ReleaseHolder()
        {
            _template = null;
            if (_holder != null)
            {
                try { ProjectUtils.ReleaseAddressableInstances(_holder.transform, null, detach: true); } catch (Exception) { }
                try { UnityEngine.Object.Destroy(_holder); } catch (Exception) { }
                _holder = null;
            }
        }

        public void Dispose()
        {
            ReleaseHolder();
            _triedLoad = false;
        }

        static void DestroyDeepChild(Transform root, string childName)
        {
            Transform t = FindDeep(root, childName);
            if (t != null) UnityEngine.Object.DestroyImmediate(t.gameObject);
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name == name) return c;
                Transform sub = FindDeep(c, name);
                if (sub != null) return sub;
            }
            return null;
        }
    }

    /// <summary>
    /// 池化复用的原版完整卡面槽位（图三 100% 原版颜值 × v0.5 毫秒级流畅度）：
    ///   - 使用剥离脚本的原版 CardItem 视觉模板：完整还原原版 1/2/3 级卡框、底部境界圆点、门派底图、竖排卡名、官方彩字描述与灵气/血耗；
    ///   - 所有卡底/卡框/卡画通过 UiSpritePool 内存缓存 0ms 瞬切；
    ///   - 危险牌时原地亮起图三同款 3.5px 鲜红发光外框 + 右上角「危」角标；
    ///   - 悬停平滑放大 1.20x 并置顶；左键单击/双击管理危牌；右键呼出游戏原版 CardDetailPanel 1/2/3 星大图详情。
    /// </summary>
    public sealed class StrippedCardSlot
    {
        const float HoverScaleTarget = 1.20f;

        readonly ModContext _ctx;
        readonly UiKit _ui;
        readonly SidebarTheme _theme;
        readonly UiSpritePool _spritePool;
        readonly NativeCardTemplateCache _templateCache;
        readonly Transform _templateOwner;
        readonly Transform _rowRoot;
        readonly Action<StrippedCardSlot> _onLeftClick;

        GameObject _root;
        RectTransform _rootRt;
        RectTransform _visualRt;

        GameObject _dangerBorder;
        GameObject _dangerBadge;
        GameObject _cardHostGo;
        GameObject _emptyBoxGo;

        // 剥离式原生视觉节点直连引用
        bool _usingNative;
        GameObject _sectBgGo;
        CachedSpriteSlot _sectSlot;
        CachedSpriteSlot _frameSlot;
        CachedSpriteSlot _artSlot;
        TextMeshProUGUI _nameLbl;
        TextMeshProUGUI _descLbl;
        GameObject _animaGo;
        TextMeshProUGUI _animaLbl;
        GameObject _hpGo;
        TextMeshProUGUI _hpLbl;

        // 降级显示节点
        TextMeshProUGUI _fallbackLbl;

        CardMeta _meta;
        int _boundCardId = -1;
        bool _isEmpty;
        bool _isDanger;
        bool _isVisible;
        bool _wasHovered;
        float _currentScale = 1f;

        public StrippedCardSlot(
            ModContext ctx,
            UiKit ui,
            SidebarTheme theme,
            UiSpritePool spritePool,
            NativeCardTemplateCache templateCache,
            Transform templateOwner,
            Transform rowRoot,
            Action<StrippedCardSlot> onLeftClick)
        {
            _ctx = ctx;
            _ui = ui;
            _theme = theme;
            _spritePool = spritePool;
            _templateCache = templateCache;
            _templateOwner = templateOwner;
            _rowRoot = rowRoot;
            _onLeftClick = onLeftClick;
        }

        public CardMeta Meta { get { return _meta; } }
        public int CardId { get { return _meta != null ? _meta.CardId : 0; } }
        public int BaseId { get { return _meta != null ? _meta.BaseId : 0; } }
        public string CardName { get { return _meta != null ? _meta.Name : ""; } }
        public bool IsEmpty { get { return _isEmpty; } }
        public bool IsDanger { get { return _isDanger; } }
        public bool IsVisible { get { return _isVisible; } }
        public RectTransform HitRect { get { return _rootRt; } }
        public bool IsAlive { get { return _root != null; } }

        public void Build(Transform parent, string name, float x, float y, float width, float height)
        {
            _root = SidebarTheme.CreateTopLeftChild(parent, name, x, y, width, height);
            _rootRt = _root.GetComponent<RectTransform>();

            var visualGo = new GameObject("VisualRoot", typeof(RectTransform));
            visualGo.transform.SetParent(_root.transform, false);
            _visualRt = visualGo.GetComponent<RectTransform>();
            _visualRt.anchorMin = new Vector2(0.5f, 0.5f);
            _visualRt.anchorMax = new Vector2(0.5f, 0.5f);
            _visualRt.pivot = new Vector2(0.5f, 0.5f);
            _visualRt.anchoredPosition = Vector2.zero;
            _visualRt.sizeDelta = new Vector2(width, height);

            // 1. 图三同款危险牌鲜红高亮外框（默认置于卡面底层，略大 3.5px）
            _dangerBorder = SidebarTheme.CreateStretchChild(_visualRt, "DangerBorder", -3.5f, -3.5f, 3.5f, 3.5f);
            Image dBorderImg = _dangerBorder.AddComponent<Image>();
            dBorderImg.color = new Color(0.96f, 0.18f, 0.16f, 0.98f);
            dBorderImg.raycastTarget = false;
            _dangerBorder.SetActive(false);

            // 2. 原生卡面容器
            _cardHostGo = SidebarTheme.CreateStretchChild(_visualRt, "CardHost", 0f, 0f, 0f, 0f);
            if (!TryAttachStrippedNative(_cardHostGo.transform, width, height))
            {
                BuildFallbackVisual(_cardHostGo.transform, width, height);
            }

            // 3. 空位占位框（复用同槽位展示空位，零创建）
            _emptyBoxGo = SidebarTheme.CreateStretchChild(_visualRt, "EmptySlot", 0f, 0f, 0f, 0f);
            Image eBg = _emptyBoxGo.AddComponent<Image>();
            eBg.color = new Color(0.055f, 0.070f, 0.084f, 0.86f);
            eBg.raycastTarget = false;
            _theme.CreateLabel(_emptyBoxGo.transform, "EmptyLbl", "空位", 2f, -(height * 0.5f - 10f), width - 4f, 20f, 11f, SidebarTheme.TextMuted, false, TextAlignmentOptions.Center);
            _emptyBoxGo.SetActive(false);

            // 4. 图三同款右上角「危」红色角标
            float badgeSize = width >= 96f ? 24f : (width >= 76f ? 20f : 17f);
            float badgeFont = width >= 96f ? 14f : (width >= 76f ? 12f : 10.5f);
            _dangerBadge = new GameObject("DangerBadge", typeof(RectTransform), typeof(CanvasRenderer));
            _dangerBadge.transform.SetParent(_visualRt, false);
            RectTransform brt = _dangerBadge.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(1f, 1f);
            brt.anchorMax = new Vector2(1f, 1f);
            brt.pivot = new Vector2(1f, 1f);
            brt.anchoredPosition = new Vector2(2f, 2f);
            brt.sizeDelta = new Vector2(badgeSize, badgeSize);
            Image bBg = _dangerBadge.AddComponent<Image>();
            bBg.color = new Color(0.86f, 0.12f, 0.12f, 0.98f);
            bBg.raycastTarget = false;
            TextMeshProUGUI bLbl = _theme.CreateLabel(_dangerBadge.transform, "Lbl", "危", 0f, 0f, badgeSize, badgeSize, badgeFont, Color.white, true, TextAlignmentOptions.Center);
            if (bLbl != null)
            {
                RectTransform lrt = bLbl.rectTransform;
                lrt.anchorMin = Vector2.zero;
                lrt.anchorMax = Vector2.one;
                lrt.offsetMin = Vector2.zero;
                lrt.offsetMax = Vector2.zero;
            }
            _dangerBadge.SetActive(false);

            // 5. 透明左键点击层（右键由面板主循环统一拦截并弹原版大图）
            UiButton clickBtn = _ui.TextButton(_visualRt, "ClickOverlay", "", Vector2.zero, new Vector2(width, height), HandleLeftClick);
            if (clickBtn != null && clickBtn.GameObject != null)
            {
                RectTransform crt = clickBtn.GameObject.GetComponent<RectTransform>();
                if (crt != null)
                {
                    crt.anchorMin = Vector2.zero;
                    crt.anchorMax = Vector2.one;
                    crt.offsetMin = Vector2.zero;
                    crt.offsetMax = Vector2.zero;
                }
                Image cImg = clickBtn.GameObject.GetComponent<Image>();
                if (cImg != null) cImg.color = new Color(1f, 1f, 1f, 0f);
                Button uBtn = clickBtn.GameObject.GetComponent<Button>();
                if (uBtn != null)
                {
                    ColorBlock cb = uBtn.colors;
                    cb.normalColor = new Color(1f, 1f, 1f, 0f);
                    cb.highlightedColor = new Color(1f, 0.95f, 0.80f, 0.10f);
                    cb.pressedColor = new Color(1f, 0.90f, 0.70f, 0.18f);
                    cb.fadeDuration = 0.04f;
                    uBtn.colors = cb;
                }
            }

            SetVisible(false);
        }

        bool TryAttachStrippedNative(Transform host, float width, float height)
        {
            if (_templateCache == null) return false;
            GameObject inst = _templateCache.CloneVisual(host, _templateOwner, _ctx);
            if (inst == null) return false;

            RectTransform rt = inst.GetComponent<RectTransform>();
            if (rt != null)
            {
                float sx = width / _templateCache.NativeWidth;
                float sy = height / _templateCache.NativeHeight;
                float scale = sx < sy ? sx : sy;
                rt.localScale = new Vector3(scale, scale, 1f);
            }

            Image sectImg = FindDeepImage(inst.transform, "SectBG");
            Image frameImg = FindDeepImage(inst.transform, "LevelBG");
            Image iconImg = FindDeepImage(inst.transform, "Icon");
            _nameLbl = FindDeepTmp(inst.transform, "NameLabel");
            _descLbl = FindDeepTmp(inst.transform, "DescLabel");

            if (iconImg == null || frameImg == null || _nameLbl == null)
            {
                UnityEngine.Object.Destroy(inst);
                return false;
            }

            if (sectImg != null)
            {
                _sectBgGo = sectImg.gameObject;
                _sectSlot = _spritePool.CreateSlot(sectImg, Color.white, new Color(1f, 1f, 1f, 0f));
            }
            _frameSlot = _spritePool.CreateSlot(frameImg, Color.white, new Color(1f, 1f, 1f, 0f));
            _artSlot = _spritePool.CreateSlot(iconImg, Color.white, new Color(1f, 1f, 1f, 0f));

            if (_descLbl != null)
            {
                _descLbl.richText = true;
                _descLbl.fontSizeMax = 20f;
                _descLbl.characterSpacing = 1f;
            }

            Transform animaT = NativeCardTemplateCache.FindDeep(inst.transform, "Anima");
            if (animaT != null)
            {
                _animaGo = animaT.gameObject;
                _animaLbl = animaT.GetComponentInChildren<TextMeshProUGUI>(true);
            }
            Transform hpT = NativeCardTemplateCache.FindDeep(inst.transform, "HpCost");
            if (hpT != null)
            {
                _hpGo = hpT.gameObject;
                _hpLbl = hpT.GetComponentInChildren<TextMeshProUGUI>(true);
            }

            _usingNative = true;
            return true;
        }

        void BuildFallbackVisual(Transform host, float width, float height)
        {
            _usingNative = false;
            GameObject bgGo = SidebarTheme.CreateStretchChild(host, "FallbackBg", 0f, 0f, 0f, 0f);
            Image img = bgGo.AddComponent<Image>();
            img.color = new Color(0.14f, 0.18f, 0.22f, 0.96f);
            img.raycastTarget = false;

            float fontSize = width >= 96f ? 13f : (width >= 76f ? 11.5f : 10f);
            _fallbackLbl = _theme.CreateLabel(host, "FallbackLbl", "", 4f, -6f, width - 8f, height - 12f, fontSize, SidebarTheme.TextParchment, true, TextAlignmentOptions.Center);
            if (_fallbackLbl != null)
            {
                _fallbackLbl.enableWordWrapping = true;
                _fallbackLbl.overflowMode = TextOverflowModes.Ellipsis;
            }
        }

        public void SetVisible(bool visible)
        {
            if (_root == null) return;
            if (_isVisible == visible && _root.activeSelf == visible) return;
            _isVisible = visible;
            _root.SetActive(visible);
            if (!visible) ResetHoverImmediate();
        }

        public void BindEmpty()
        {
            SetVisible(true);
            if (_isEmpty && _boundCardId == 0)
            {
                SetDanger(false);
                return;
            }

            _meta = null;
            _boundCardId = 0;
            _isEmpty = true;

            if (_cardHostGo != null) _cardHostGo.SetActive(false);
            if (_emptyBoxGo != null) _emptyBoxGo.SetActive(true);
            SetDanger(false);
            ResetHoverImmediate();
        }

        public void BindCard(CardMeta meta, bool isDanger)
        {
            if (meta == null || meta.CardId <= 0)
            {
                BindEmpty();
                return;
            }

            SetVisible(true);
            if (!_isEmpty && _boundCardId == meta.CardId && _meta == meta)
            {
                SetDanger(isDanger);
                return;
            }

            _meta = meta;
            _boundCardId = meta.CardId;
            _isEmpty = false;

            if (_emptyBoxGo != null) _emptyBoxGo.SetActive(false);
            if (_cardHostGo != null) _cardHostGo.SetActive(true);

            if (_usingNative)
            {
                if (_nameLbl != null) _nameLbl.text = meta.Name;
                if (_descLbl != null) _descLbl.text = meta.RichDescription;

                if (_animaGo != null)
                {
                    bool hasAnima = meta.AnimaCost > 0;
                    _animaGo.SetActive(hasAnima);
                    if (hasAnima && _animaLbl != null) _animaLbl.text = CardIdMath.IntText(meta.AnimaCost);
                }
                if (_hpGo != null)
                {
                    bool hasHp = meta.HpCost > 0;
                    _hpGo.SetActive(hasHp);
                    if (hasHp && _hpLbl != null) _hpLbl.text = CardIdMath.IntText(meta.HpCost);
                }

                if (_sectSlot != null && _sectBgGo != null)
                {
                    if (!string.IsNullOrEmpty(meta.BottomSpriteAddr))
                    {
                        _sectBgGo.SetActive(true);
                        _sectSlot.Bind(meta.BottomSpriteAddr);
                    }
                    else
                    {
                        _sectSlot.Clear();
                        _sectBgGo.SetActive(false);
                    }
                }
                if (_frameSlot != null) _frameSlot.Bind(meta.FrameSpriteAddr);
                if (_artSlot != null) _artSlot.Bind(meta.ArtSpriteAddr);
            }
            else if (_fallbackLbl != null)
            {
                string starPart = (!meta.IsNormalAttack && meta.StarLevel > 0)
                    ? ("\n" + CardIdMath.IntText(meta.StarLevel) + "星")
                    : "";
                _fallbackLbl.text = meta.Name + starPart;
            }

            SetDanger(isDanger);
        }

        public void SetDanger(bool isDanger)
        {
            _isDanger = isDanger && !_isEmpty;
            if (_dangerBorder != null) _dangerBorder.SetActive(_isDanger);
            if (_dangerBadge != null) _dangerBadge.SetActive(_isDanger);
        }

        public bool UpdateHover(bool hovered, float dt)
        {
            if (_visualRt == null || _rootRt == null || _isEmpty || !_isVisible) return false;

            if (hovered && !_wasHovered)
            {
                _rootRt.SetAsLastSibling();
                if (_rowRoot != null) _rowRoot.SetAsLastSibling();
            }
            _wasHovered = hovered;

            float target = hovered ? HoverScaleTarget : 1f;
            if (Mathf.Abs(_currentScale - target) > 0.003f)
            {
                float speed = 14f * (dt > 0f ? dt : 0.016f);
                if (speed > 1f) speed = 1f;
                _currentScale = Mathf.Lerp(_currentScale, target, speed);
                _visualRt.localScale = new Vector3(_currentScale, _currentScale, 1f);
                return true;
            }
            if (_currentScale != target)
            {
                _currentScale = target;
                _visualRt.localScale = new Vector3(_currentScale, _currentScale, 1f);
            }
            return false;
        }

        public void ResetHoverImmediate()
        {
            _wasHovered = false;
            _currentScale = 1f;
            if (_visualRt != null) _visualRt.localScale = Vector3.one;
        }

        void HandleLeftClick()
        {
            if (_isEmpty || _meta == null) return;
            if (_onLeftClick != null) _onLeftClick(this);
        }

        static Image FindDeepImage(Transform root, string name)
        {
            Transform t = NativeCardTemplateCache.FindDeep(root, name);
            return t != null ? t.GetComponent<Image>() : null;
        }

        static TextMeshProUGUI FindDeepTmp(Transform root, string name)
        {
            Transform t = NativeCardTemplateCache.FindDeep(root, name);
            return t != null ? t.GetComponent<TextMeshProUGUI>() : null;
        }

        /// <summary>
        /// 调用游戏原生的 TooltipsPanel -> CardDetailPanel 展示完整 1/2/3 星卡牌详情大图。
        /// </summary>
        public static bool TryShowNativeCardDetail(int cardId)
        {
            if (cardId <= 0) return false;
            try
            {
                TooltipsPanel tooltips = ILRPanelBase.FindILRPanel<TooltipsPanel>();
                if (tooltips == null) return false;
                CardDetailPanel detail = tooltips.FindILRSubPanel<CardDetailPanel>();
                if (detail == null) return false;
                detail.Show(cardId, 0, null, null);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
#endif
