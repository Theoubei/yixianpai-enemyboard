#if YX_GAME
using System;
using System.Collections.Generic;
using EnemyBoard.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Yx.ModSdk;
using Yx.ModSdk.Unity;
using Yx.Shared;

namespace EnemyBoard.Game
{
    /// <summary>
    /// 回归图三 v0.3 完整原版卡面与整体排版 + v0.5 毫秒级零卡顿架构的「对手牌谱」窗口（v0.6.0）：
    ///   - 顶部保留图三经典分层：34px 标题栏 + 30px 页签与操作提示栏 + 44px 固定 8 槽头像对手栏（左头像右文字严格分离零重叠）+ 28px 摘要与危险牌条；
    ///   - 历史列表采用固定 6 行可视区虚拟滚动池 + 单次剥离脚本的原版 CardItem 视觉模板（100% 还原图三原版 1/2/3 星边框、境界圆点、竖排卡名与彩字描述）；
    ///   - 结合 UiSpritePool 内存贴图缓存与脏检查，关闭仅隐藏、打开 0ms 瞬开、切人与翻页全程 0 Instantiate / 0 Destroy；
    ///   - 每轮客观记录「境界、命元、修为(+Δ)、血限(+Δ)」；悬停平滑放大 1.20x（无额外黑框浮窗）；左键加/双击消危牌；右键呼出原版 CardDetailPanel 大图。
    /// </summary>
    public sealed class SidebarPanel
    {
        const float Pad = 10f;
        const float TitleBarH = 34f;
        const float TabBarH = 30f;
        const float PlayerBarH = 44f;
        const float SummaryBarH = 28f;
        const float RoundBarH = 24f;
        const float TrayPadY = 5f;
        const float RowGap = 6f;
        const float DoubleClickWindow = 0.42f;
        const int MaxPlayerSlots = 8;
        const int RowPoolSize = 6;

        readonly ModContext _ctx;
        readonly UiKit _ui;
        readonly SidebarTheme _theme;
        readonly UiSpritePool _spritePool = new UiSpritePool();
        readonly NativeCardTemplateCache _templateCache = new NativeCardTemplateCache();
        readonly MatchHistory _history;
        readonly DangerList _danger;
        readonly CardNames _cardNames;
        readonly UiPrefs _prefs;
        readonly SidebarTab _tab;
        readonly Action _onDangerChanged;
        readonly Action _onPrefsChanged;
        readonly Action _onVisibilityChanged;

        readonly PlayerAvatarSlot[] _playerSlots = new PlayerAvatarSlot[MaxPlayerSlots];
        readonly RoundRowView[] _rowPool = new RoundRowView[RowPoolSize];

        GameObject _root;
        RectTransform _rootRt;
        RectTransform _titleBarRt;
        Canvas _cachedCanvas;
        Camera _cachedCamera;

        TextMeshProUGUI _titleLabel;
        TextMeshProUGUI _titleHintLabel;
        UiButton _pinBtn;
        UiButton _sizeSmallBtn;
        UiButton _sizeMediumBtn;
        UiButton _sizeLargeBtn;
        UiButton _tabHistoryBtn;
        UiButton _tabDangerBtn;

        // 历史页固定复用容器
        GameObject _historyView;
        TextMeshProUGUI _noPlayersLabel;
        Image _summaryBarBg;
        TextMeshProUGUI _summaryLeftLabel;
        TextMeshProUGUI _summaryRightAlertLabel;
        RectTransform _historyViewportRt;
        RectTransform _historyContentRt;
        TextMeshProUGUI _emptyHistoryLabel;

        // 危险牌管理页容器
        GameObject _dangerView;
        UiInput _searchInput;
        Transform _suggestRoot;
        RectTransform _dangerContentRt;

        ISubscription _frameSub;

        // 当前档位尺寸参数（对齐图三原版卡面比例）
        float _panelW = 760f;
        float _panelH = 580f;
        float _cardW = 84f;
        float _cardH = 125f;
        float _cardGap = 6f;
        float _trayPadX = 8f;
        float _rowH = 159f;
        float _rowStep = 165f;
        float _dragMaxX = 550f;
        float _bodyH = 502f;

        bool _isOpen;
        bool _isPinned;
        bool _showingDangerTab;
        string _selectedUid = "";
        bool _userPinnedPlayer;
        string _lastSearchText = "";
        int _openedFrame = -1;

        // 脏检查版本号
        int _dataVersion = 1;
        int _dangerVersion = 1;
        int _renderedDataVersion = -1;
        int _renderedDangerVersion = -1;
        bool _renderedDangerTab;
        string _renderedUid = "";
        int _renderedRoundCount = -1;

        // 虚拟滚动与悬停状态缓存
        PlayerHistory _activePlayer;
        List<RoundSnapshot> _activeRounds;
        float _lastScrollY = -9999f;
        int _lastFirstRow = -1;
        int _lastLastRow = -1;
        Vector2 _lastMousePos = new Vector2(-9999f, -9999f);
        bool _hoverAnimating;

        // 标题栏拖拽状态
        bool _dragPressed;
        bool _dragMoved;
        Vector2 _dragDownLocal;
        Vector2 _dragStartPos;

        // 双击取消危险牌状态
        float _lastDangerClickTime = -10f;
        int _lastDangerClickBaseId;
        string _lastDangerClickName = "";

        public SidebarPanel(
            ModContext ctx,
            MatchHistory history,
            DangerList danger,
            CardNames cardNames,
            UiPrefs prefs,
            SidebarTab tab,
            Action onDangerChanged,
            Action onPrefsChanged,
            Action onVisibilityChanged)
        {
            _ctx = ctx;
            _ui = new UiKit(ctx);
            _theme = new SidebarTheme(_ui);
            _history = history;
            _danger = danger;
            _cardNames = cardNames;
            _prefs = prefs ?? new UiPrefs();
            _tab = tab;
            _onDangerChanged = onDangerChanged;
            _onPrefsChanged = onPrefsChanged;
            _onVisibilityChanged = onVisibilityChanged;
            ApplyTierMetrics(_prefs.SizeTier);
        }

        public bool IsOpen
        {
            get { return _isOpen; }
        }

        public void MarkDataDirty()
        {
            _dataVersion++;
        }

        public void MarkDangerDirty()
        {
            _dangerVersion++;
        }

        public void Open()
        {
            EnsureBuilt();
            if (_root == null) return;

            _isOpen = true;
            _openedFrame = Time.frameCount;
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
            ApplyPositionFromPrefs();

            if (NeedsRefresh())
            {
                Refresh();
            }

            EnsureFrameLoop();
            if (_onVisibilityChanged != null) _onVisibilityChanged();
        }

        public void Close()
        {
            _isOpen = false;
            _dragPressed = false;
            _dragMoved = false;
            ClearHoverState();
            StopFrameLoop();
            if (_root != null) _root.SetActive(false);
            if (_onVisibilityChanged != null) _onVisibilityChanged();
        }

        public void HideImmediate()
        {
            Close();
        }

        public void OnNewRoundFocusNextOpponent()
        {
            _dataVersion++;
            _userPinnedPlayer = false;
            if (!string.IsNullOrEmpty(_history.NextOpponentUid))
            {
                _selectedUid = _history.NextOpponentUid;
            }
            if (_isOpen) Refresh();
        }

        public void OnDataUpdated()
        {
            _dataVersion++;
            if (_isOpen) Refresh();
        }

        public void Refresh()
        {
            if (_root == null) return;

            ResolveSelectedPlayer();
            UpdateHeaderAndTabs();

            if (_historyView != null) _historyView.SetActive(!_showingDangerTab);
            if (_dangerView != null) _dangerView.SetActive(_showingDangerTab);

            if (_showingDangerTab)
            {
                ClearHoverState();
                RebuildSuggestions(_searchInput != null ? _searchInput.Text : "");
                RebuildDangerList();
            }
            else
            {
                UpdatePlayerAvatarBar();
                PlayerHistory player = _history.GetPlayer(_selectedUid);
                UpdateSummaryBanner(player);
                BindHistoryVirtualList(player, true);
            }

            _renderedDataVersion = _dataVersion;
            _renderedDangerVersion = _dangerVersion;
            _renderedDangerTab = _showingDangerTab;
            _renderedUid = _selectedUid;
            PlayerHistory cur = _history.GetPlayer(_selectedUid);
            _renderedRoundCount = cur != null ? cur.RoundCount : 0;
        }

        bool NeedsRefresh()
        {
            if (_renderedDataVersion != _dataVersion) return true;
            if (_renderedDangerVersion != _dangerVersion) return true;
            if (_renderedDangerTab != _showingDangerTab) return true;
            if (!string.Equals(_renderedUid, _selectedUid, StringComparison.Ordinal)) return true;
            PlayerHistory cur = _history.GetPlayer(_selectedUid);
            int rc = cur != null ? cur.RoundCount : 0;
            if (_renderedRoundCount != rc) return true;
            return false;
        }

        void ApplyTierMetrics(int tier)
        {
            int t = UiPrefs.ClampTier(tier);
            if (t == UiPrefs.TierSmall)
            {
                _panelW = 620f;
                _panelH = 490f;
                _cardW = 68f;
                _cardH = 101f;
                _cardGap = 5f;
                _trayPadX = 6f;
            }
            else if (t == UiPrefs.TierLarge)
            {
                _panelW = 940f;
                _panelH = 700f;
                _cardW = 106f;
                _cardH = 157f;
                _cardGap = 6f;
                _trayPadX = 8f;
            }
            else
            {
                _panelW = 760f;
                _panelH = 580f;
                _cardW = 84f;
                _cardH = 125f;
                _cardGap = 6f;
                _trayPadX = 8f;
            }

            _rowH = RoundBarH + _cardH + TrayPadY * 2f;
            _rowStep = _rowH + RowGap;
            _dragMaxX = _panelW - 210f;
            _bodyH = _panelH - (TitleBarH + TabBarH + 12f);
        }

        void SetSizeTier(int tier)
        {
            int clamped = UiPrefs.ClampTier(tier);
            if (_prefs.SizeTier == clamped) return;

            if (_rootRt != null)
            {
                _prefs.HasPosition = true;
                _prefs.PosX = _rootRt.anchoredPosition.x;
                _prefs.PosY = _rootRt.anchoredPosition.y;
            }
            _prefs.SizeTier = clamped;
            if (_onPrefsChanged != null) _onPrefsChanged();

            bool wasOpen = _isOpen;
            RebuildShell();
            if (wasOpen) Open();
        }

        void TogglePin()
        {
            _isPinned = !_isPinned;
            UpdateHeaderAndTabs();
            Ui.Toast(_isPinned ? "已钉住窗口（点窗外不会自动收起）" : "已取消钉住（点击游戏区域自动收起）");
        }

        void RebuildShell()
        {
            ClearHoverState();
            _spritePool.CancelAllPending();
            _templateCache.Dispose();
            StopFrameLoop();
            _ui.DestroyAll();
            ClearShellReferences();
            ApplyTierMetrics(_prefs.SizeTier);
            _renderedDataVersion = -1;
        }

        void EnsureBuilt()
        {
            if (_root != null) return;
            _ui.DestroyAll();
            _theme.EnsureHarvestedOnce();

            var center = new Vector2(0.5f, 0.5f);
            _root = _ui.Panel("YxEnemyBoardWindow", center, center, Vector2.zero, new Vector2(_panelW, _panelH), SidebarTheme.WindowBg, true);
            if (_root == null) return;

            _rootRt = _root.GetComponent<RectTransform>();
            _cachedCanvas = _root.GetComponentInParent<Canvas>();
            _cachedCamera = (_cachedCanvas != null && _cachedCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? _cachedCanvas.worldCamera
                : null;

            _theme.ApplyWindowChrome(_root);

            float innerW = _panelW - Pad * 2f;

            // 1. 标题栏（34px，对齐图三风格，可自由拖拽移动窗口）
            GameObject titleBar = _ui.Row(_root.transform, "TitleBar", new Vector2(2f, -2f), new Vector2(_panelW - 4f, TitleBarH), SidebarTheme.HeaderBg);
            _titleBarRt = titleBar.GetComponent<RectTransform>();
            _theme.ApplyHeaderSurface(titleBar);

            _titleLabel = _theme.CreateLabel(titleBar.transform, "Title", "对手牌谱", Pad, -5f, 178f, 24f, 16f, SidebarTheme.AntiqueGold, true, TextAlignmentOptions.MidlineLeft);
            float hintW = _dragMaxX - 196f;
            if (hintW > 60f)
            {
                _titleHintLabel = _theme.CreateLabel(titleBar.transform, "TitleHint", "拖动标题栏移动 · CTRL+SHIFT+H", 190f, -7f, hintW, 20f, 11.5f, SidebarTheme.TextParchment, false, TextAlignmentOptions.MidlineLeft);
            }

            float closeX = (_panelW - 4f) - 56f;
            float largeX = closeX - 31f;
            float medX = largeX - 29f;
            float smallX = medX - 29f;
            float pinX = smallX - 48f;

            _pinBtn = _theme.CreateButton(titleBar.transform, "PinBtn", "钉住", pinX, -5f, 44f, 24f, SidebarButtonStyle.TabInactive, TogglePin, 11.5f);
            _sizeSmallBtn = _theme.CreateButton(titleBar.transform, "SizeS", "小", smallX, -5f, 26f, 24f, SidebarButtonStyle.TabInactive, OnClickSmall, 11.5f);
            _sizeMediumBtn = _theme.CreateButton(titleBar.transform, "SizeM", "中", medX, -5f, 26f, 24f, SidebarButtonStyle.TabActive, OnClickMedium, 11.5f);
            _sizeLargeBtn = _theme.CreateButton(titleBar.transform, "SizeL", "大", largeX, -5f, 26f, 24f, SidebarButtonStyle.TabInactive, OnClickLarge, 11.5f);
            _theme.CreateButton(titleBar.transform, "CloseBtn", "收起", closeX, -5f, 48f, 24f, SidebarButtonStyle.Close, Close, 11.5f);

            _theme.AddHorizontalDivider(_root.transform, "TitleDiv", 2f, -(TitleBarH + 2f), _panelW - 4f);

            // 2. 页签与操作提示栏（30px，对齐图三风格）
            float tabBarY = -(TitleBarH + 5f);
            GameObject tabBar = SidebarTheme.CreateTopLeftChild(_root.transform, "TabBar", Pad, tabBarY, innerW, TabBarH);
            _tabHistoryBtn = _theme.CreateButton(tabBar.transform, "TabHistory", "牌谱历史", 0f, -2f, 112f, 26f, SidebarButtonStyle.TabActive, SwitchToHistoryTab, 12.5f);
            _tabDangerBtn = _theme.CreateButton(tabBar.transform, "TabDanger", "危险牌 (15)", 118f, -2f, 120f, 26f, SidebarButtonStyle.TabInactive, SwitchToDangerTab, 12.5f);

            float opHintX = 246f;
            float opHintW = innerW - opHintX;
            if (opHintW > 120f)
            {
                _theme.CreateLabel(tabBar.transform, "OpHint", "单击加预警 · 双击取消 · 悬停放大 · 右键大图", opHintX, -5f, opHintW, 20f, 11f, SidebarTheme.TextMuted, false, TextAlignmentOptions.MidlineRight);
            }

            float bodyTop = -(TitleBarH + TabBarH + 8f);

            // 3. 历史视图
            _historyView = SidebarTheme.CreateTopLeftChild(_root.transform, "HistoryView", 0f, bodyTop, _panelW, _bodyH);
            BuildHistoryView(_historyView.transform, innerW, _bodyH);

            // 4. 危险牌管理视图
            _dangerView = SidebarTheme.CreateTopLeftChild(_root.transform, "DangerView", 0f, bodyTop, _panelW, _bodyH);
            BuildDangerView(_dangerView.transform, innerW, _bodyH);
            _dangerView.SetActive(false);

            ApplyPositionFromPrefs();
        }

        void BuildHistoryView(Transform parent, float innerW, float bodyH)
        {
            // A. 固定 8 槽头像对手栏（44px，左头像右文字严格分离零重叠）
            GameObject playerBar = _ui.Row(parent, "PlayerBar", new Vector2(Pad, 0f), new Vector2(innerW, PlayerBarH), SidebarTheme.SubBarBg);
            _noPlayersLabel = _theme.CreateLabel(playerBar.transform, "NoPlayers", "尚未收到对手信息，进入对局后自动记录", 8f, -10f, innerW - 16f, 24f, 12f, SidebarTheme.TextMuted, false, TextAlignmentOptions.Center);

            for (int i = 0; i < MaxPlayerSlots; i++)
            {
                var slot = new PlayerAvatarSlot(this, _ui, _theme, _spritePool, i);
                slot.Build(playerBar.transform);
                _playerSlots[i] = slot;
            }

            // B. 图三同款单行摘要 + 右侧危险牌预警条（28px）
            float sumY = -(PlayerBarH + 4f);
            GameObject sumBar = _ui.Row(parent, "SummaryBanner", new Vector2(Pad, sumY), new Vector2(innerW, SummaryBarH), SidebarTheme.SummaryBg);
            _summaryBarBg = sumBar.GetComponent<Image>();

            float leftW = innerW * 0.62f;
            float rightW = innerW - leftW - 16f;
            _summaryLeftLabel = _theme.CreateLabel(sumBar.transform, "SummaryLeft", "等待对局状态...", 8f, -3f, leftW, 22f, 12.5f, SidebarTheme.AntiqueGold, true, TextAlignmentOptions.MidlineLeft);
            if (_summaryLeftLabel != null)
            {
                _summaryLeftLabel.enableAutoSizing = true;
                _summaryLeftLabel.fontSizeMin = 9.5f;
                _summaryLeftLabel.fontSizeMax = 12.5f;
            }

            _summaryRightAlertLabel = _theme.CreateLabel(sumBar.transform, "SummaryAlert", "", leftW + 10f, -3f, rightW, 22f, 11.5f, new Color(1f, 0.88f, 0.86f, 1f), true, TextAlignmentOptions.MidlineRight);
            if (_summaryRightAlertLabel != null)
            {
                _summaryRightAlertLabel.enableAutoSizing = true;
                _summaryRightAlertLabel.fontSizeMin = 9.5f;
                _summaryRightAlertLabel.fontSizeMax = 11.5f;
            }

            // C. 固定 6 行虚拟滚动原版卡面列表
            float listTop = -(PlayerBarH + 4f + SummaryBarH + 4f);
            float listH = bodyH + listTop - 4f;
            _historyContentRt = CreateScrollArea(parent, "HistoryScroll", Pad, listTop, innerW, listH, out _historyViewportRt);

            _emptyHistoryLabel = _theme.CreateLabel(_historyContentRt, "EmptyHistory", "第 2 轮起自动记录全部对手历轮摆牌（只读，不发包）", 8f, -26f, innerW - 20f, 26f, 13f, SidebarTheme.TextMuted, false, TextAlignmentOptions.Center);
            _emptyHistoryLabel.gameObject.SetActive(false);

            float rowW = innerW - 6f;
            for (int r = 0; r < RowPoolSize; r++)
            {
                var row = new RoundRowView(this, _ctx, _ui, _theme, _spritePool, _templateCache, _root.transform);
                row.Build(_historyContentRt, "RowPool_" + CardIdMath.IntText(r), rowW, _rowH, _cardW, _cardH, _cardGap, _trayPadX);
                _rowPool[r] = row;
            }
        }

        void BuildDangerView(Transform parent, float innerW, float bodyH)
        {
            _searchInput = _theme.CreateTextInput(parent, "SearchInput", Pad, -2f, innerW - 88f, 30f, 32, OnSearchSubmit, 13.5f);
            _theme.CreateButton(parent, "AddDangerBtn", "+ 添加", Pad + innerW - 82f, -2f, 82f, 30f, SidebarButtonStyle.Primary, OnAddButtonClick, 13f);

            _theme.CreateLabel(parent, "SearchHint", "输入牌名（实时模糊搜索官方卡表）或卡 ID 后点添加；在牌谱页左键单击加入、双击取消、右键看原版大图", Pad, -36f, innerW, 18f, 11f, SidebarTheme.TextMuted, false, TextAlignmentOptions.MidlineLeft);

            GameObject suggest = SidebarTheme.CreateTopLeftChild(parent, "SuggestArea", Pad, -57f, innerW, 30f);
            _suggestRoot = suggest.transform;

            _theme.AddHorizontalDivider(parent, "DangerDiv", Pad, -91f, innerW);
            _theme.CreateLabel(parent, "ListTitle", "当前危险牌清单（按基础卡 ID 匹配，不论星级）", Pad, -96f, innerW, 18f, 12f, SidebarTheme.AntiqueGold, true, TextAlignmentOptions.MidlineLeft);

            float listTop = -118f;
            float listH = bodyH - 122f;
            RectTransform unusedVp;
            _dangerContentRt = CreateScrollArea(parent, "DangerScroll", Pad, listTop, innerW, listH, out unusedVp);
        }

        RectTransform CreateScrollArea(Transform parent, string name, float x, float y, float w, float h, out RectTransform viewportRt)
        {
            GameObject scrollGo = SidebarTheme.CreateTopLeftChild(parent, name, x, y, w, h);
            Image scrollBg = scrollGo.AddComponent<Image>();
            scrollBg.color = new Color(0.048f, 0.062f, 0.074f, 0.56f);
            scrollBg.raycastTarget = true;

            GameObject viewport = SidebarTheme.CreateStretchChild(scrollGo.transform, "Viewport", 1f, 1f, -1f, -1f);
            viewportRt = viewport.GetComponent<RectTransform>();
            Image vpImg = viewport.AddComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0.01f);
            vpImg.raycastTarget = true;
            viewport.AddComponent<RectMask2D>();

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            RectTransform contentRt = content.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, h);

            ScrollRect sr = scrollGo.AddComponent<ScrollRect>();
            sr.viewport = viewportRt;
            sr.content = contentRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 48f;
            sr.inertia = true;
            sr.decelerationRate = 0.14f;

            return contentRt;
        }

        void UpdateHeaderAndTabs()
        {
            if (_titleLabel != null)
            {
                _titleLabel.text = _history.CurrentRound > 0
                    ? ("对手牌谱 · 第" + CardIdMath.IntText(_history.CurrentRound) + "轮")
                    : "对手牌谱";
            }
            if (_titleHintLabel != null)
            {
                _titleHintLabel.text = _isPinned
                    ? "已钉住 · 拖动标题栏移动 · CTRL+SHIFT+H"
                    : "拖动标题栏移动 · 点外自动收起 · CTRL+SHIFT+H";
            }
            if (_pinBtn != null)
            {
                _pinBtn.SetText(_isPinned ? "已钉" : "钉住");
                _theme.SetButtonStyle(_pinBtn, _isPinned ? SidebarButtonStyle.Primary : SidebarButtonStyle.TabInactive);
            }
            if (_sizeSmallBtn != null) _theme.SetButtonStyle(_sizeSmallBtn, _prefs.SizeTier == UiPrefs.TierSmall ? SidebarButtonStyle.TabActive : SidebarButtonStyle.TabInactive);
            if (_sizeMediumBtn != null) _theme.SetButtonStyle(_sizeMediumBtn, _prefs.SizeTier == UiPrefs.TierMedium ? SidebarButtonStyle.TabActive : SidebarButtonStyle.TabInactive);
            if (_sizeLargeBtn != null) _theme.SetButtonStyle(_sizeLargeBtn, _prefs.SizeTier == UiPrefs.TierLarge ? SidebarButtonStyle.TabActive : SidebarButtonStyle.TabInactive);

            if (_tabHistoryBtn != null)
            {
                _theme.SetButtonStyle(_tabHistoryBtn, _showingDangerTab ? SidebarButtonStyle.TabInactive : SidebarButtonStyle.TabActive);
            }
            if (_tabDangerBtn != null)
            {
                _tabDangerBtn.SetText("危险牌 (" + CardIdMath.IntText(_danger.EnabledCount) + ")");
                _theme.SetButtonStyle(_tabDangerBtn, _showingDangerTab ? SidebarButtonStyle.TabActive : SidebarButtonStyle.TabInactive);
            }
        }

        void UpdatePlayerAvatarBar()
        {
            List<PlayerHistory> players = _history.GetSelectableOpponents();
            int count = players.Count > MaxPlayerSlots ? MaxPlayerSlots : players.Count;

            if (_noPlayersLabel != null)
            {
                _noPlayersLabel.gameObject.SetActive(count == 0);
            }

            float innerW = _panelW - Pad * 2f;
            const float gapX = 3f;
            float slotW = count > 0 ? ((innerW - 6f - gapX * (count - 1)) / count) : 96f;
            if (slotW > 144f) slotW = 144f;

            for (int i = 0; i < MaxPlayerSlots; i++)
            {
                PlayerAvatarSlot slot = _playerSlots[i];
                if (slot == null) continue;
                if (i >= count)
                {
                    slot.Hide();
                    continue;
                }

                PlayerHistory ph = players[i];
                bool isNext = !string.IsNullOrEmpty(_history.NextOpponentUid)
                    && string.Equals(ph.Uid, _history.NextOpponentUid, StringComparison.Ordinal);
                bool isSelected = string.Equals(ph.Uid, _selectedUid, StringComparison.Ordinal);
                float x = 3f + i * (slotW + gapX);
                slot.Bind(ph, x, slotW, isNext, isSelected);
            }
        }

        void UpdateSummaryBanner(PlayerHistory player)
        {
            float innerW = _panelW - Pad * 2f;

            if (player == null)
            {
                if (_summaryLeftLabel != null)
                {
                    _summaryLeftLabel.rectTransform.sizeDelta = new Vector2(innerW - 16f, 22f);
                    _summaryLeftLabel.text = "暂无对手记录（第 2 轮起自动累积）";
                }
                if (_summaryRightAlertLabel != null) _summaryRightAlertLabel.text = "";
                if (_summaryBarBg != null) _summaryBarBg.color = SidebarTheme.SummaryBg;
                return;
            }

            bool isNext = !string.IsNullOrEmpty(_history.NextOpponentUid)
                && string.Equals(player.Uid, _history.NextOpponentUid, StringComparison.Ordinal);
            List<DangerHit> hits = _danger.FindHits(player, _cardNames);
            bool hasDanger = hits.Count > 0;

            if (_summaryLeftLabel != null)
            {
                float leftW = hasDanger ? (innerW * 0.60f) : (innerW - 16f);
                _summaryLeftLabel.rectTransform.sizeDelta = new Vector2(leftW, 22f);
                _summaryLeftLabel.text = RoundStatFormatter.FormatPlayerLiveSummary(player, isNext);
            }
            if (_summaryRightAlertLabel != null)
            {
                if (hasDanger)
                {
                    float leftW = innerW * 0.60f;
                    _summaryRightAlertLabel.rectTransform.anchoredPosition = new Vector2(leftW + 10f, -3f);
                    _summaryRightAlertLabel.rectTransform.sizeDelta = new Vector2(innerW - leftW - 16f, 22f);
                    _summaryRightAlertLabel.text = DangerList.FormatAlertMessage("", hits);
                }
                else
                {
                    _summaryRightAlertLabel.text = "";
                }
            }
            if (_summaryBarBg != null)
            {
                _summaryBarBg.color = hasDanger ? SidebarTheme.DangerBannerBg : SidebarTheme.SummaryBg;
            }
        }

        void BindHistoryVirtualList(PlayerHistory player, bool resetScrollToTop)
        {
            _activePlayer = player;
            _activeRounds = player != null ? player.Rounds : null;

            int count = _activeRounds != null ? _activeRounds.Count : 0;
            if (count == 0)
            {
                for (int i = 0; i < RowPoolSize; i++)
                {
                    if (_rowPool[i] != null) _rowPool[i].SetVisible(false);
                }
                if (_emptyHistoryLabel != null)
                {
                    _emptyHistoryLabel.text = player == null
                        ? "第 2 轮起自动记录全部对手历轮摆牌（只读，不发包）"
                        : "该对手暂无上一轮摆牌记录（第 2 轮起开始累积）";
                    _emptyHistoryLabel.gameObject.SetActive(true);
                }
                if (_historyContentRt != null)
                {
                    _historyContentRt.sizeDelta = new Vector2(0f, 120f);
                    _historyContentRt.anchoredPosition = Vector2.zero;
                }
                _lastFirstRow = -1;
                _lastLastRow = -1;
                _lastScrollY = 0f;
                return;
            }

            if (_emptyHistoryLabel != null) _emptyHistoryLabel.gameObject.SetActive(false);

            float vpH = _historyViewportRt != null && _historyViewportRt.rect.height > 20f
                ? _historyViewportRt.rect.height
                : (_bodyH - 86f);
            float totalH = count * _rowStep + 8f;
            if (totalH < vpH) totalH = vpH;

            if (_historyContentRt != null)
            {
                _historyContentRt.sizeDelta = new Vector2(0f, totalH);
                if (resetScrollToTop)
                {
                    _historyContentRt.anchoredPosition = Vector2.zero;
                }
                else
                {
                    float maxScroll = totalH > vpH ? (totalH - vpH) : 0f;
                    float curY = _historyContentRt.anchoredPosition.y;
                    if (curY < 0f) curY = 0f;
                    if (curY > maxScroll) curY = maxScroll;
                    _historyContentRt.anchoredPosition = new Vector2(0f, curY);
                }
            }

            SyncVirtualRows(true);
        }

        void SyncVirtualRows(bool forceRebind)
        {
            if (_historyContentRt == null || _activeRounds == null || _activeRounds.Count == 0) return;

            int count = _activeRounds.Count;
            float scrollY = _historyContentRt.anchoredPosition.y;
            if (scrollY < 0f) scrollY = 0f;
            _lastScrollY = scrollY;

            float vpH = _historyViewportRt != null && _historyViewportRt.rect.height > 20f
                ? _historyViewportRt.rect.height
                : (_bodyH - 86f);

            int firstIdx = (int)Mathf.Floor(scrollY / _rowStep);
            if (firstIdx > 0) firstIdx--;
            if (firstIdx < 0) firstIdx = 0;

            int span = (int)Mathf.Ceil(vpH / _rowStep) + 2;
            if (span > RowPoolSize) span = RowPoolSize;
            int lastIdx = firstIdx + span - 1;
            if (lastIdx >= count) lastIdx = count - 1;

            if (!forceRebind && firstIdx == _lastFirstRow && lastIdx == _lastLastRow)
            {
                return;
            }

            _lastFirstRow = firstIdx;
            _lastLastRow = lastIdx;

            bool[] usedPool = new bool[RowPoolSize];
            for (int dataIdx = firstIdx; dataIdx <= lastIdx; dataIdx++)
            {
                int poolIdx = dataIdx % RowPoolSize;
                usedPool[poolIdx] = true;
                RoundRowView row = _rowPool[poolIdx];
                if (row == null) continue;

                RoundSnapshot snap = _activeRounds[dataIdx];
                RoundSnapshot prevSnap = _activePlayer != null ? _activePlayer.FindPreviousRound(snap.Round) : null;
                float y = -(4f + dataIdx * _rowStep);
                row.Bind(dataIdx, y, snap, prevSnap, forceRebind);
            }

            for (int p = 0; p < RowPoolSize; p++)
            {
                if (!usedPool[p] && _rowPool[p] != null)
                {
                    _rowPool[p].SetVisible(false);
                }
            }
        }

        void RefreshDangerHighlightsInPlace()
        {
            _dangerVersion++;
            for (int r = 0; r < RowPoolSize; r++)
            {
                RoundRowView row = _rowPool[r];
                if (row != null && row.IsVisible)
                {
                    row.RefreshDangerInPlace(_danger);
                }
            }
            UpdateHeaderAndTabs();
            UpdateSummaryBanner(_history.GetPlayer(_selectedUid));
            _renderedDangerVersion = _dangerVersion;
        }

        void OnCardSlotLeftClicked(StrippedCardSlot slot)
        {
            if (slot == null || slot.IsEmpty || slot.Meta == null) return;
            string name = slot.CardName;
            int baseId = slot.BaseId;
            if (string.IsNullOrEmpty(name) && baseId <= 0) return;

            bool currentlyDanger = _danger.IsDanger(slot.CardId, baseId, name);
            if (!currentlyDanger)
            {
                _lastDangerClickTime = -10f;
                if (_danger.AddManual(name, baseId, true))
                {
                    string label = !string.IsNullOrEmpty(name) ? name : ("#" + CardIdMath.IntText(baseId));
                    Ui.Toast("已加入危险牌：" + label);
                    if (_onDangerChanged != null) _onDangerChanged();
                    RefreshDangerHighlightsInPlace();
                }
                return;
            }

            float now = Time.unscaledTime;
            bool sameCard = (baseId > 0 && baseId == _lastDangerClickBaseId)
                || (!string.IsNullOrEmpty(name) && string.Equals(name, _lastDangerClickName, StringComparison.OrdinalIgnoreCase));

            if (sameCard && (now - _lastDangerClickTime) <= DoubleClickWindow)
            {
                _lastDangerClickTime = -10f;
                _lastDangerClickBaseId = 0;
                _lastDangerClickName = "";
                if (_danger.CancelDanger(name, baseId))
                {
                    string label = !string.IsNullOrEmpty(name) ? name : ("#" + CardIdMath.IntText(baseId));
                    Ui.Toast("已取消危险牌：" + label);
                    if (_onDangerChanged != null) _onDangerChanged();
                    RefreshDangerHighlightsInPlace();
                }
            }
            else
            {
                _lastDangerClickTime = now;
                _lastDangerClickBaseId = baseId;
                _lastDangerClickName = name ?? "";
                string label = !string.IsNullOrEmpty(name) ? name : ("#" + CardIdMath.IntText(baseId));
                Ui.Toast("已在危险牌清单中：" + label + "（双击取消预警）");
            }
        }

        void OnPlayerSlotClicked(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= MaxPlayerSlots) return;
            PlayerAvatarSlot slot = _playerSlots[slotIndex];
            if (slot == null || string.IsNullOrEmpty(slot.BoundUid)) return;
            if (string.Equals(_selectedUid, slot.BoundUid, StringComparison.Ordinal)) return;

            _selectedUid = slot.BoundUid;
            _userPinnedPlayer = true;
            ClearHoverState();

            UpdatePlayerAvatarBar();
            PlayerHistory player = _history.GetPlayer(_selectedUid);
            UpdateSummaryBanner(player);
            BindHistoryVirtualList(player, true);

            _renderedUid = _selectedUid;
            _renderedRoundCount = player != null ? player.RoundCount : 0;
        }

        void OnClickSmall() { SetSizeTier(UiPrefs.TierSmall); }
        void OnClickMedium() { SetSizeTier(UiPrefs.TierMedium); }
        void OnClickLarge() { SetSizeTier(UiPrefs.TierLarge); }

        void SwitchToHistoryTab()
        {
            if (!_showingDangerTab) return;
            _showingDangerTab = false;
            Refresh();
        }

        void SwitchToDangerTab()
        {
            if (_showingDangerTab) return;
            _showingDangerTab = true;
            _cardNames.EnsureCatalogLoaded();
            _cardNames.ResolveDangerIds(_danger);
            Refresh();
        }

        void ResolveSelectedPlayer()
        {
            if (!_userPinnedPlayer && !string.IsNullOrEmpty(_history.NextOpponentUid))
            {
                _selectedUid = _history.NextOpponentUid;
            }
            if (!string.IsNullOrEmpty(_selectedUid) && _history.GetPlayer(_selectedUid) != null)
            {
                return;
            }
            if (!string.IsNullOrEmpty(_history.NextOpponentUid) && _history.GetPlayer(_history.NextOpponentUid) != null)
            {
                _selectedUid = _history.NextOpponentUid;
                return;
            }
            List<PlayerHistory> list = _history.GetSelectableOpponents();
            _selectedUid = list.Count > 0 ? list[0].Uid : "";
        }

        void ApplyPositionFromPrefs()
        {
            if (_rootRt == null) return;
            RectTransform parent = _rootRt.parent as RectTransform;
            if (parent == null) return;

            Vector2 pos;
            if (_prefs.HasPosition)
            {
                pos = new Vector2(_prefs.PosX, _prefs.PosY);
            }
            else
            {
                float rightEdge = parent.rect.xMax;
                pos = new Vector2(rightEdge - _panelW * 0.5f - 40f, 8f);
            }

            _rootRt.anchoredPosition = ClampToParent(pos, parent);
        }

        Vector2 ClampToParent(Vector2 pos, RectTransform parent)
        {
            float halfW = _panelW * 0.5f;
            float halfH = _panelH * 0.5f;
            float minX = parent.rect.xMin + halfW + 4f;
            float maxX = parent.rect.xMax - halfW - 4f;
            float minY = parent.rect.yMin + halfH + 4f;
            float maxY = parent.rect.yMax - halfH - 4f;
            if (minX > maxX) pos.x = 0f;
            else pos.x = Mathf.Clamp(pos.x, minX, maxX);
            if (minY > maxY) pos.y = 0f;
            else pos.y = Mathf.Clamp(pos.y, minY, maxY);
            return pos;
        }

        // ==================== 危险牌管理页 ====================

        void RebuildSuggestions(string query)
        {
            if (_suggestRoot == null) return;
            ClearChildren(_suggestRoot);

            float innerW = _panelW - Pad * 2f;
            string trimmed = query != null ? query.Trim() : "";
            if (trimmed.Length == 0)
            {
                _theme.CreateLabel(_suggestRoot, "SuggestEmpty", "输入关键词（如「护体」「困仙」「古藤」）实时匹配官方卡表", 2f, -3f, innerW - 4f, 22f, 12f, SidebarTheme.TextMuted, false, TextAlignmentOptions.Center);
                return;
            }

            List<CardCatalogItem> matches = _cardNames.SearchCatalog(trimmed, 4);
            if (matches.Count == 0)
            {
                string tip = _cardNames.IsCatalogLoaded
                    ? ("未在卡表匹配到「" + trimmed + "」，点「+ 添加」仍可按名称添加")
                    : ("卡表未加载，点「+ 添加」将按名称「" + trimmed + "」添加");
                _theme.CreateLabel(_suggestRoot, "NoMatch", tip, 2f, -3f, innerW - 4f, 22f, 12f, SidebarTheme.TextMuted, false, TextAlignmentOptions.Center);
                return;
            }

            int cols = matches.Count;
            const float gapX = 6f;
            float btnW = (innerW - gapX * (cols - 1)) / cols;
            if (btnW > 200f) btnW = 200f;
            const float btnH = 26f;

            for (int i = 0; i < matches.Count; i++)
            {
                CardCatalogItem item = matches[i];
                float x = i * (btnW + gapX);
                bool already = _danger.IsDanger(item.BaseId, item.BaseId, item.Name);
                string text = (already ? "[已有] " : "+ ") + item.Name;
                SidebarButtonStyle style = already ? SidebarButtonStyle.DangerAction : SidebarButtonStyle.Secondary;
                var binder = new SuggestClickBinder(this, item.Name, item.BaseId);
                _theme.CreateButton(_suggestRoot, "Sug_" + CardIdMath.IntText(i), text, x, 0f, btnW, btnH, style, binder.Invoke, 12f);
            }
        }

        void RebuildDangerList()
        {
            if (_dangerContentRt == null) return;
            float prevScrollY = _dangerContentRt.anchoredPosition.y;
            ClearChildren(_dangerContentRt);

            float contentW = (_panelW - Pad * 2f) - 6f;
            List<DangerEntry> entries = _danger.Entries;
            if (entries.Count == 0)
            {
                _theme.CreateLabel(_dangerContentRt, "EmptyDanger", "当前没有危险牌，请在上方搜索添加", 8f, -18f, contentW - 16f, 26f, 13f, SidebarTheme.TextMuted, false, TextAlignmentOptions.Center);
                _dangerContentRt.sizeDelta = new Vector2(0f, 100f);
                return;
            }

            float cursorY = -4f;
            const float rowH = 30f;
            for (int i = 0; i < entries.Count; i++)
            {
                DangerEntry e = entries[i];
                Color rowBg = e.Enabled ? SidebarTheme.SectionBg : new Color(0.055f, 0.068f, 0.080f, 0.70f);
                GameObject row = _ui.Row(_dangerContentRt, "D_" + CardIdMath.IntText(i), new Vector2(2f, cursorY), new Vector2(contentW, rowH), rowBg);

                string tag = e.IsBuiltin ? "[内置] " : "[手动] ";
                string idSuffix = e.BaseId > 0 ? (" #" + CardIdMath.IntText(e.BaseId)) : "";
                Color textColor = e.Enabled ? (e.IsBuiltin ? SidebarTheme.TextParchment : SidebarTheme.DangerText) : SidebarTheme.TextMuted;
                float labelW = e.IsBuiltin ? (contentW - 76f) : (contentW - 124f);
                _theme.CreateLabel(row.transform, "Name", tag + e.DisplayLabel + idSuffix, 8f, -3f, labelW, 24f, 12.5f, textColor, e.Enabled, TextAlignmentOptions.MidlineLeft);

                var toggleBinder = new DangerToggleBinder(this, i);
                string toggleText = e.Enabled ? "已启" : "已关";
                SidebarButtonStyle toggleStyle = e.Enabled ? SidebarButtonStyle.TabActive : SidebarButtonStyle.TabInactive;
                float toggleX = e.IsBuiltin ? (contentW - 62f) : (contentW - 110f);
                _theme.CreateButton(row.transform, "Tog", toggleText, toggleX, -2f, 54f, 26f, toggleStyle, toggleBinder.Invoke, 12f);

                if (!e.IsBuiltin)
                {
                    var removeBinder = new DangerRemoveBinder(this, i);
                    _theme.CreateButton(row.transform, "Del", "删", contentW - 50f, -2f, 42f, 26f, SidebarButtonStyle.DangerAction, removeBinder.Invoke, 12f);
                }

                cursorY -= (rowH + 3f);
            }

            float totalH = -cursorY + 8f;
            _dangerContentRt.sizeDelta = new Vector2(0f, totalH);
            float maxScroll = totalH > 220f ? (totalH - 220f) : 0f;
            float clampedY = prevScrollY < 0f ? 0f : (prevScrollY > maxScroll ? maxScroll : prevScrollY);
            _dangerContentRt.anchoredPosition = new Vector2(0f, clampedY);
        }

        void OnSuggestClicked(string cardName, int baseId)
        {
            if (string.IsNullOrEmpty(cardName) && baseId <= 0) return;
            DangerEntry existing = _danger.FindEntry(cardName, baseId);
            if (existing != null && existing.Enabled)
            {
                Ui.Toast("已在危险牌清单中：" + existing.DisplayLabel);
                return;
            }
            if (_danger.AddManual(cardName, baseId, true))
            {
                _dangerVersion++;
                Ui.Toast("已加入危险牌：" + cardName);
                if (_onDangerChanged != null) _onDangerChanged();
                Refresh();
            }
        }

        void OnSearchSubmit(string text)
        {
            _lastSearchText = text ?? "";
            RebuildSuggestions(_lastSearchText);
        }

        void OnAddButtonClick()
        {
            string query = _searchInput != null ? _searchInput.Text : "";
            string trimmed = query != null ? query.Trim() : "";
            if (trimmed.Length == 0)
            {
                Ui.Toast("请先输入牌名");
                return;
            }

            List<CardCatalogItem> matches = _cardNames.SearchCatalog(trimmed, 1);
            string addName = trimmed;
            int addBaseId = 0;
            if (matches.Count > 0)
            {
                addName = matches[0].Name;
                addBaseId = matches[0].BaseId;
            }

            bool changed = _danger.AddManual(addName, addBaseId, true);
            if (_searchInput != null) _searchInput.SetText("");
            _lastSearchText = "";

            if (changed)
            {
                _dangerVersion++;
                Ui.Toast("已添加危险牌：" + addName);
                if (_onDangerChanged != null) _onDangerChanged();
            }
            else
            {
                Ui.Toast("危险牌已存在：" + addName);
            }
            Refresh();
        }

        void OnDangerToggle(int index)
        {
            if (index < 0 || index >= _danger.Entries.Count) return;
            bool next = !_danger.Entries[index].Enabled;
            if (_danger.SetEnabledAt(index, next))
            {
                _dangerVersion++;
                if (_onDangerChanged != null) _onDangerChanged();
                Refresh();
            }
        }

        void OnDangerRemove(int index)
        {
            if (_danger.RemoveManualAt(index))
            {
                _dangerVersion++;
                if (_onDangerChanged != null) _onDangerChanged();
                Refresh();
            }
        }

        // ==================== 主帧循环（极致轻量） ====================

        void EnsureFrameLoop()
        {
            if (_frameSub == null || !_frameSub.IsActive)
            {
                _frameSub = _ctx.MainThread.EveryFrame(OnFrameTick);
            }
        }

        void StopFrameLoop()
        {
            if (_frameSub != null)
            {
                _frameSub.Cancel();
                _frameSub = null;
            }
        }

        void OnFrameTick()
        {
            if (_root == null || !_isOpen || !_root.activeInHierarchy)
            {
                ClearHoverState();
                StopFrameLoop();
                return;
            }

            if (_spritePool.HasPending)
            {
                _spritePool.PollPending();
            }

            if (CheckOutsideClickAutoHide())
            {
                return;
            }

            UpdateDrag();

            if (_showingDangerTab)
            {
                if (_searchInput != null && _searchInput.IsAlive)
                {
                    string current = _searchInput.Text ?? "";
                    if (!string.Equals(current, _lastSearchText, StringComparison.Ordinal))
                    {
                        _lastSearchText = current;
                        RebuildSuggestions(current);
                    }
                }
                return;
            }

            if (_historyContentRt != null)
            {
                float curScrollY = _historyContentRt.anchoredPosition.y;
                if (Mathf.Abs(curScrollY - _lastScrollY) > 0.5f)
                {
                    SyncVirtualRows(false);
                }
            }

            UpdateHoverAndRightClick();
        }

        bool CheckOutsideClickAutoHide()
        {
            if (_isPinned || _dragPressed || _rootRt == null) return false;
            if (Time.frameCount == _openedFrame) return false;
            if (!Input.GetMouseButtonDown(0) && !Input.GetMouseButtonDown(1)) return false;

            Vector2 mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
            if (RectTransformUtility.RectangleContainsScreenPoint(_rootRt, mouse, _cachedCamera))
            {
                return false;
            }
            if (_tab != null && _tab.ContainsScreenPoint(mouse, _cachedCamera))
            {
                return false;
            }

            Close();
            return true;
        }

        void UpdateDrag()
        {
            if (_rootRt == null || _titleBarRt == null) return;
            bool leftDown = Input.GetMouseButtonDown(0);
            if (!_dragPressed && !leftDown) return;

            RectTransform parent = _rootRt.parent as RectTransform;
            if (parent == null) return;

            Vector2 mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, mouse, _cachedCamera, out local)) return;

            if (leftDown)
            {
                Vector2 inBar;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_titleBarRt, mouse, _cachedCamera, out inBar)
                    && inBar.x >= 0f && inBar.x < _dragMaxX
                    && inBar.y <= 0f && inBar.y >= -TitleBarH)
                {
                    _dragPressed = true;
                    _dragMoved = false;
                    _dragDownLocal = local;
                    _dragStartPos = _rootRt.anchoredPosition;
                    _root.transform.SetAsLastSibling();
                    ClearHoverState();
                }
            }

            if (!_dragPressed) return;

            if ((local - _dragDownLocal).sqrMagnitude >= 25f)
            {
                _dragMoved = true;
            }

            if (_dragMoved)
            {
                _rootRt.anchoredPosition = ClampToParent(_dragStartPos + (local - _dragDownLocal), parent);
            }

            if (!Input.GetMouseButton(0))
            {
                bool moved = _dragMoved;
                _dragPressed = false;
                _dragMoved = false;
                if (moved)
                {
                    _prefs.HasPosition = true;
                    _prefs.PosX = _rootRt.anchoredPosition.x;
                    _prefs.PosY = _rootRt.anchoredPosition.y;
                    if (_onPrefsChanged != null) _onPrefsChanged();
                }
            }
        }

        void UpdateHoverAndRightClick()
        {
            if (_historyViewportRt == null) return;

            Vector2 mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
            bool rightClick = Input.GetMouseButtonDown(1);
            bool mouseMoved = (mouse - _lastMousePos).sqrMagnitude > 0.25f;

            if (!mouseMoved && !rightClick && !_hoverAnimating)
            {
                return;
            }
            _lastMousePos = mouse;

            StrippedCardSlot nextHover = null;
            if (!_dragPressed && RectTransformUtility.RectangleContainsScreenPoint(_historyViewportRt, mouse, _cachedCamera))
            {
                for (int r = 0; r < RowPoolSize; r++)
                {
                    RoundRowView row = _rowPool[r];
                    if (row == null || !row.IsVisible) continue;
                    StrippedCardSlot hit = row.HitTest(mouse, _cachedCamera);
                    if (hit != null)
                    {
                        nextHover = hit;
                        break;
                    }
                }
            }

            // 右键直接呼出游戏原版 1/2/3 星卡牌详情大图
            if (rightClick && nextHover != null && !nextHover.IsEmpty && nextHover.CardId > 0)
            {
                StrippedCardSlot.TryShowNativeCardDetail(nextHover.CardId);
                return;
            }

            float dt = Time.unscaledDeltaTime;
            bool stillAnimating = false;
            for (int r = 0; r < RowPoolSize; r++)
            {
                RoundRowView row = _rowPool[r];
                if (row == null || !row.IsVisible) continue;
                if (row.UpdateHover(nextHover, dt))
                {
                    stillAnimating = true;
                }
            }
            _hoverAnimating = stillAnimating;
        }

        void ClearHoverState()
        {
            _hoverAnimating = false;
            for (int r = 0; r < RowPoolSize; r++)
            {
                if (_rowPool[r] != null) _rowPool[r].ResetHoverImmediate();
            }
        }

        static string SafeAvatarSprite(int charId, int skinNumber)
        {
            if (charId <= 0) return "";
            try
            {
                string s = AssetNameUtil.GetCharacterAvatarSpriteName(charId, skinNumber);
                if (!string.IsNullOrEmpty(s)) return s;
            }
            catch (Exception)
            {
            }
            try
            {
                return AssetNameUtil.GetCharacterAvatarSpriteName(charId, 0) ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform child = parent.GetChild(i);
                if (child != null) UnityEngine.Object.Destroy(child.gameObject);
            }
        }

        static string Truncate(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text)) return "";
            if (text.Length <= maxChars) return text;
            return text.Substring(0, maxChars);
        }

        void ClearShellReferences()
        {
            _root = null;
            _rootRt = null;
            _titleBarRt = null;
            _cachedCanvas = null;
            _cachedCamera = null;
            _titleLabel = null;
            _titleHintLabel = null;
            _pinBtn = null;
            _sizeSmallBtn = null;
            _sizeMediumBtn = null;
            _sizeLargeBtn = null;
            _tabHistoryBtn = null;
            _tabDangerBtn = null;
            _historyView = null;
            _noPlayersLabel = null;
            _summaryBarBg = null;
            _summaryLeftLabel = null;
            _summaryRightAlertLabel = null;
            _historyViewportRt = null;
            _historyContentRt = null;
            _emptyHistoryLabel = null;
            _dangerView = null;
            _searchInput = null;
            _suggestRoot = null;
            _dangerContentRt = null;
            _activePlayer = null;
            _activeRounds = null;
            _lastFirstRow = -1;
            _lastLastRow = -1;

            for (int i = 0; i < MaxPlayerSlots; i++) _playerSlots[i] = null;
            for (int i = 0; i < RowPoolSize; i++) _rowPool[i] = null;
        }

        public void Destroy()
        {
            ClearHoverState();
            _spritePool.CancelAllPending();
            _templateCache.Dispose();
            StopFrameLoop();
            _ui.DestroyAll();
            ClearShellReferences();
            _isOpen = false;
            _dragPressed = false;
            _dragMoved = false;
        }

        // ==================== 固定池子组件 ====================

        sealed class PlayerAvatarSlot
        {
            readonly SidebarPanel _owner;
            readonly UiKit _ui;
            readonly SidebarTheme _theme;
            readonly UiSpritePool _spritePool;
            readonly int _slotIndex;

            GameObject _root;
            RectTransform _rootRt;
            Image _borderImg;
            Image _bgImg;
            RectTransform _avFrameRt;
            CachedSpriteSlot _avatarSlot;
            GameObject _nextBadge;
            TextMeshProUGUI _nameLbl;
            TextMeshProUGUI _lifeLbl;
            string _boundUid = "";

            public PlayerAvatarSlot(SidebarPanel owner, UiKit ui, SidebarTheme theme, UiSpritePool spritePool, int slotIndex)
            {
                _owner = owner;
                _ui = ui;
                _theme = theme;
                _spritePool = spritePool;
                _slotIndex = slotIndex;
            }

            public string BoundUid { get { return _boundUid; } }

            public void Build(Transform parent)
            {
                _root = SidebarTheme.CreateTopLeftChild(parent, "Opp_" + CardIdMath.IntText(_slotIndex), 0f, -3f, 96f, 38f);
                _rootRt = _root.GetComponent<RectTransform>();

                _borderImg = _root.AddComponent<Image>();
                _borderImg.color = new Color(0.28f, 0.34f, 0.38f, 0.78f);
                _borderImg.raycastTarget = false;

                GameObject bgGo = SidebarTheme.CreateStretchChild(_root.transform, "Bg", 1.5f, 1.5f, -1.5f, -1.5f);
                _bgImg = bgGo.AddComponent<Image>();
                _bgImg.color = new Color(0.10f, 0.13f, 0.16f, 0.96f);
                _bgImg.raycastTarget = false;

                // 左侧 32x32 角色头像（严格限定在 x = 4..36）
                GameObject avFrame = SidebarTheme.CreateTopLeftChild(_root.transform, "AvFrame", 4f, -3f, 32f, 32f);
                _avFrameRt = avFrame.GetComponent<RectTransform>();
                Image avBg = avFrame.AddComponent<Image>();
                avBg.color = new Color(0.05f, 0.07f, 0.09f, 0.95f);
                avBg.raycastTarget = false;

                GameObject avGo = SidebarTheme.CreateStretchChild(avFrame.transform, "AvImg", 1f, 1f, -1f, -1f);
                Image avImg = avGo.AddComponent<Image>();
                avImg.preserveAspect = true;
                avImg.color = new Color(1f, 1f, 1f, 0f);
                avImg.raycastTarget = false;
                _avatarSlot = _spritePool.CreateSlot(avImg, Color.white, new Color(1f, 1f, 1f, 0f));

                // 头像左上角「下」角标
                _nextBadge = SidebarTheme.CreateTopLeftChild(avFrame.transform, "NextTag", -1f, 1f, 14f, 14f);
                Image nbImg = _nextBadge.AddComponent<Image>();
                nbImg.color = new Color(0.86f, 0.56f, 0.12f, 0.98f);
                nbImg.raycastTarget = false;
                TextMeshProUGUI nbLbl = _theme.CreateLabel(_nextBadge.transform, "Lbl", "下", 0f, 0f, 14f, 14f, 9f, Color.white, true, TextAlignmentOptions.Center);
                if (nbLbl != null)
                {
                    RectTransform lrt = nbLbl.rectTransform;
                    lrt.anchorMin = Vector2.zero;
                    lrt.anchorMax = Vector2.one;
                    lrt.offsetMin = Vector2.zero;
                    lrt.offsetMax = Vector2.zero;
                }
                _nextBadge.SetActive(false);

                // 右侧文字严格从 x = 40 起步（单层左上锚点 TMP，绝不与头像重叠）
                _nameLbl = _theme.CreateLabel(_root.transform, "Name", "", 40f, -3f, 52f, 17f, 11f, SidebarTheme.TextParchment, true, TextAlignmentOptions.MidlineLeft);
                _lifeLbl = _theme.CreateLabel(_root.transform, "Life", "", 40f, -20f, 52f, 15f, 10.5f, SidebarTheme.TextStatCyan, false, TextAlignmentOptions.MidlineLeft);

                UiButton btn = _ui.TextButton(_root.transform, "Click", "", Vector2.zero, new Vector2(96f, 38f), OnClicked);
                if (btn != null && btn.GameObject != null)
                {
                    RectTransform crt = btn.GameObject.GetComponent<RectTransform>();
                    if (crt != null)
                    {
                        crt.anchorMin = Vector2.zero;
                        crt.anchorMax = Vector2.one;
                        crt.offsetMin = Vector2.zero;
                        crt.offsetMax = Vector2.zero;
                    }
                    Image cImg = btn.GameObject.GetComponent<Image>();
                    if (cImg != null) cImg.color = new Color(1f, 1f, 1f, 0f);
                    Button uBtn = btn.GameObject.GetComponent<Button>();
                    if (uBtn != null)
                    {
                        ColorBlock cb = uBtn.colors;
                        cb.normalColor = new Color(1f, 1f, 1f, 0f);
                        cb.highlightedColor = new Color(1f, 0.94f, 0.76f, 0.12f);
                        cb.pressedColor = new Color(1f, 0.88f, 0.62f, 0.22f);
                        cb.fadeDuration = 0.04f;
                        uBtn.colors = cb;
                    }
                }

                _root.SetActive(false);
            }

            public void Bind(PlayerHistory ph, float x, float width, bool isNext, bool isSelected)
            {
                if (_root == null || ph == null) return;
                _boundUid = ph.Uid ?? "";
                if (!_root.activeSelf) _root.SetActive(true);

                _rootRt.anchoredPosition = new Vector2(x, -3f);
                _rootRt.sizeDelta = new Vector2(width, 38f);

                float avSize = width < 88f ? 28f : 32f;
                float avY = -((38f - avSize) * 0.5f);
                if (_avFrameRt != null)
                {
                    _avFrameRt.anchoredPosition = new Vector2(4f, avY);
                    _avFrameRt.sizeDelta = new Vector2(avSize, avSize);
                }

                float textX = 4f + avSize + 4f;
                float textW = width - textX - 4f;
                if (textW < 24f) textW = 24f;

                if (_nameLbl != null)
                {
                    _nameLbl.rectTransform.anchoredPosition = new Vector2(textX, -3f);
                    _nameLbl.rectTransform.sizeDelta = new Vector2(textW, 17f);
                    int maxChars = textW >= 68f ? 6 : (textW >= 48f ? 4 : 3);
                    _nameLbl.text = Truncate(ph.DisplayName, maxChars);
                    _nameLbl.color = ph.IsEliminated
                        ? SidebarTheme.TextMuted
                        : (isSelected ? SidebarTheme.AntiqueGold : SidebarTheme.TextParchment);
                }
                if (_lifeLbl != null)
                {
                    _lifeLbl.rectTransform.anchoredPosition = new Vector2(textX, -20f);
                    _lifeLbl.rectTransform.sizeDelta = new Vector2(textW, 15f);
                    _lifeLbl.text = ph.IsEliminated
                        ? "已淘汰"
                        : ("命 " + CardIdMath.IntText(ph.CurrentLife));
                    _lifeLbl.color = ph.IsEliminated
                        ? new Color(0.55f, 0.58f, 0.62f, 0.90f)
                        : (isNext ? SidebarTheme.AntiqueGold : SidebarTheme.TextStatCyan);
                }

                if (_nextBadge != null) _nextBadge.SetActive(isNext);

                if (_borderImg != null)
                {
                    if (isNext) _borderImg.color = new Color(0.95f, 0.72f, 0.24f, 0.98f);
                    else if (isSelected) _borderImg.color = new Color(0.52f, 0.84f, 0.72f, 0.95f);
                    else _borderImg.color = new Color(0.24f, 0.30f, 0.35f, 0.76f);
                }
                if (_bgImg != null)
                {
                    if (isSelected) _bgImg.color = new Color(0.18f, 0.25f, 0.23f, 0.98f);
                    else if (isNext) _bgImg.color = new Color(0.20f, 0.16f, 0.10f, 0.96f);
                    else if (ph.IsEliminated) _bgImg.color = new Color(0.07f, 0.08f, 0.09f, 0.75f);
                    else _bgImg.color = new Color(0.10f, 0.13f, 0.16f, 0.95f);
                }

                _avatarSlot.Bind(SafeAvatarSprite(ph.CharacterId, ph.SkinNumber));
            }

            public void Hide()
            {
                _boundUid = "";
                if (_root != null && _root.activeSelf) _root.SetActive(false);
            }

            void OnClicked()
            {
                _owner.OnPlayerSlotClicked(_slotIndex);
            }
        }

        sealed class RoundRowView
        {
            readonly SidebarPanel _owner;
            readonly ModContext _ctx;
            readonly UiKit _ui;
            readonly SidebarTheme _theme;
            readonly UiSpritePool _spritePool;
            readonly NativeCardTemplateCache _templateCache;
            readonly Transform _templateOwner;
            readonly StrippedCardSlot[] _cards = new StrippedCardSlot[8];

            GameObject _root;
            RectTransform _rootRt;
            TextMeshProUGUI _roundLbl;
            TextMeshProUGUI _lifeLbl;
            TextMeshProUGUI _expLbl;
            TextMeshProUGUI _hpLbl;
            GameObject _noCardsGo;

            int _boundDataIdx = -1;
            bool _visible;

            public RoundRowView(
                SidebarPanel owner,
                ModContext ctx,
                UiKit ui,
                SidebarTheme theme,
                UiSpritePool spritePool,
                NativeCardTemplateCache templateCache,
                Transform templateOwner)
            {
                _owner = owner;
                _ctx = ctx;
                _ui = ui;
                _theme = theme;
                _spritePool = spritePool;
                _templateCache = templateCache;
                _templateOwner = templateOwner;
            }

            public bool IsVisible { get { return _visible; } }

            public void Build(Transform parent, string name, float rowW, float rowH, float cardW, float cardH, float cardGap, float trayPadX)
            {
                _root = _ui.Row(parent, name, new Vector2(2f, 0f), new Vector2(rowW, rowH), SidebarTheme.SectionBg);
                _rootRt = _root.GetComponent<RectTransform>();

                // 图三同款 24px 暗墨轮次标题条：第X轮·境界 + 命元 + 修为(+Δ) + 血限(+Δ)
                GameObject bar = _ui.Row(_root.transform, "RoundBar", Vector2.zero, new Vector2(rowW, RoundBarH), SidebarTheme.RoundBarBg);
                _theme.AddHorizontalDivider(bar.transform, "TopRule", 0f, 0f, rowW);

                _roundLbl = _theme.CreateLabel(bar.transform, "RoundLbl", "", 8f, -2f, 108f, 20f, 12f, SidebarTheme.AntiqueGold, true, TextAlignmentOptions.MidlineLeft);
                _lifeLbl = _theme.CreateLabel(bar.transform, "LifeLbl", "", 122f, -2f, 78f, 20f, 12f, SidebarTheme.TextParchment, false, TextAlignmentOptions.MidlineLeft);
                _expLbl = _theme.CreateLabel(bar.transform, "ExpLbl", "", 206f, -2f, 148f, 20f, 12f, SidebarTheme.TextStatCyan, false, TextAlignmentOptions.MidlineLeft);
                float hpW = rowW - 366f;
                if (hpW < 110f) hpW = 110f;
                _hpLbl = _theme.CreateLabel(bar.transform, "HpLbl", "", 360f, -2f, hpW, 20f, 12f, SidebarTheme.TextParchment, false, TextAlignmentOptions.MidlineLeft);

                // 8 卡原版完整卡面托盘
                float trayH = cardH + TrayPadY * 2f;
                GameObject tray = _ui.Row(_root.transform, "CardTray", new Vector2(0f, -RoundBarH), new Vector2(rowW, trayH), SidebarTheme.TrayBg);

                TextMeshProUGUI noCards = _theme.CreateLabel(tray.transform, "NoCards", "（本轮无上场牌）", 10f, -14f, rowW - 20f, 22f, 12f, SidebarTheme.TextMuted, false, TextAlignmentOptions.MidlineLeft);
                _noCardsGo = noCards != null ? noCards.gameObject : null;
                if (_noCardsGo != null) _noCardsGo.SetActive(false);

                for (int c = 0; c < 8; c++)
                {
                    float cx = trayPadX + c * (cardW + cardGap);
                    var slot = new StrippedCardSlot(_ctx, _ui, _theme, _spritePool, _templateCache, _templateOwner, _root.transform, _owner.OnCardSlotLeftClicked);
                    slot.Build(tray.transform, "C_" + CardIdMath.IntText(c), cx, -TrayPadY, cardW, cardH);
                    _cards[c] = slot;
                }

                _root.SetActive(false);
                _visible = false;
            }

            public void SetVisible(bool visible)
            {
                if (_root == null) return;
                if (_visible == visible && _root.activeSelf == visible) return;
                _visible = visible;
                _root.SetActive(visible);
                if (!visible)
                {
                    _boundDataIdx = -1;
                    ResetHoverImmediate();
                }
            }

            public void Bind(int dataIdx, float yPos, RoundSnapshot snap, RoundSnapshot prevSnap, bool forceRebind)
            {
                if (_root == null || snap == null) return;
                if (!_visible)
                {
                    _visible = true;
                    _root.SetActive(true);
                }

                _rootRt.anchoredPosition = new Vector2(2f, yPos);

                if (!forceRebind && _boundDataIdx == dataIdx)
                {
                    return;
                }
                _boundDataIdx = dataIdx;

                if (_roundLbl != null) _roundLbl.text = RoundStatFormatter.FormatRoundBadge(snap);
                if (_lifeLbl != null) _lifeLbl.text = RoundStatFormatter.FormatLife(snap.Life);
                if (_expLbl != null) _expLbl.text = RoundStatFormatter.FormatSnapshotExp(snap, prevSnap);
                if (_hpLbl != null) _hpLbl.text = RoundStatFormatter.FormatSnapshotMaxHp(snap, prevSnap);

                int cardCount = snap.CardIds != null ? snap.CardIds.Length : 0;
                int shown = cardCount > 8 ? 8 : cardCount;

                if (shown == 0)
                {
                    if (_noCardsGo != null) _noCardsGo.SetActive(true);
                    for (int c = 0; c < 8; c++)
                    {
                        if (_cards[c] != null) _cards[c].SetVisible(false);
                    }
                    return;
                }

                if (_noCardsGo != null) _noCardsGo.SetActive(false);

                for (int c = 0; c < 8; c++)
                {
                    StrippedCardSlot slot = _cards[c];
                    if (slot == null) continue;
                    if (c >= shown)
                    {
                        slot.SetVisible(false);
                        continue;
                    }

                    int cardId = snap.CardIds[c];
                    if (cardId <= 0)
                    {
                        slot.BindEmpty();
                        continue;
                    }

                    CardMeta meta = _owner._cardNames.GetMeta(cardId);
                    bool isDanger = meta != null && _owner._danger.IsDanger(meta.CardId, meta.BaseId, meta.Name);
                    slot.BindCard(meta, isDanger);
                }
            }

            public void RefreshDangerInPlace(DangerList danger)
            {
                if (!_visible || danger == null) return;
                for (int c = 0; c < 8; c++)
                {
                    StrippedCardSlot slot = _cards[c];
                    if (slot == null || !slot.IsVisible || slot.IsEmpty || slot.Meta == null) continue;
                    bool isDanger = danger.IsDanger(slot.CardId, slot.BaseId, slot.CardName);
                    slot.SetDanger(isDanger);
                }
            }

            public StrippedCardSlot HitTest(Vector2 mouseScreenPos, Camera cam)
            {
                if (!_visible) return null;
                for (int c = 7; c >= 0; c--)
                {
                    StrippedCardSlot slot = _cards[c];
                    if (slot == null || !slot.IsVisible || slot.IsEmpty || slot.HitRect == null) continue;
                    if (RectTransformUtility.RectangleContainsScreenPoint(slot.HitRect, mouseScreenPos, cam))
                    {
                        return slot;
                    }
                }
                return null;
            }

            public bool UpdateHover(StrippedCardSlot hovered, float dt)
            {
                bool anim = false;
                for (int c = 0; c < 8; c++)
                {
                    StrippedCardSlot slot = _cards[c];
                    if (slot == null || !slot.IsVisible) continue;
                    if (slot.UpdateHover(slot == hovered, dt))
                    {
                        anim = true;
                    }
                }
                return anim;
            }

            public void ResetHoverImmediate()
            {
                for (int c = 0; c < 8; c++)
                {
                    if (_cards[c] != null) _cards[c].ResetHoverImmediate();
                }
            }
        }

        sealed class SuggestClickBinder
        {
            readonly SidebarPanel _owner;
            readonly string _name;
            readonly int _baseId;
            public SuggestClickBinder(SidebarPanel owner, string name, int baseId) { _owner = owner; _name = name; _baseId = baseId; }
            public void Invoke() { _owner.OnSuggestClicked(_name, _baseId); }
        }

        sealed class DangerToggleBinder
        {
            readonly SidebarPanel _owner;
            readonly int _index;
            public DangerToggleBinder(SidebarPanel owner, int index) { _owner = owner; _index = index; }
            public void Invoke() { _owner.OnDangerToggle(_index); }
        }

        sealed class DangerRemoveBinder
        {
            readonly SidebarPanel _owner;
            readonly int _index;
            public DangerRemoveBinder(SidebarPanel owner, int index) { _owner = owner; _index = index; }
            public void Invoke() { _owner.OnDangerRemove(_index); }
        }
    }
}
#endif
