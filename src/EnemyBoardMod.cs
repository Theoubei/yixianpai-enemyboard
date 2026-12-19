using System;
using System.Collections.Generic;
using EnemyBoard.Core;
using Yx.ModSdk;
#if YX_GAME
using EnemyBoard.Game;
using Proto;
using Yx.ModSdk.Unity;
#endif

namespace EnemyBoard
{
    /// <summary>
    /// 「对手牌谱」Mod 入口（com.cuanbei.enemyboard）：
    ///   - 只读监听 Proto.GameStatus（不发包、不读手牌），按轮次累积全部对手历史摆牌。
    ///   - 原生秘籍式可拖拽窗口展示单排 8 张原生卡面，支持小/中/大三档缩放与位置记忆。
    ///   - 进入摆牌阶段时若下一轮对手历史命中危险牌，弹 Toast 并让右侧标签变红闪烁。
    ///   - 观战/回放模式下完全不工作；对局结束清空历史；中途重载通过 ctx.Data 恢复。
    /// </summary>
    public sealed class EnemyBoardMod : YxMod
    {
        public const string HotkeyId = "toggleSidebar";
        public const string DefaultHotkey = "Ctrl+Shift+H";

        readonly MatchHistory _history = new MatchHistory();
        readonly DangerList _danger = new DangerList();
        readonly UiPrefs _uiPrefs = new UiPrefs();

        ConfigEntry<bool> _enableToast;
        ConfigEntry<bool> _enableFlash;
        ConfigEntry<bool> _showTab;

        GameScene _currentScene = GameScene.Unknown;
        string _lastAlertKey = "";
        string _lastAlertMessage = "";
        int _alertCount;
        bool _loggedSampleThisMatch;

        // 供纯 Core 单元测试注入的模拟状态
        ICardNameResolver _testResolver;
        bool _forceObserverForTest;
        bool _sidebarToggleObserved;

#if YX_GAME
        CardNames _cardNames;
        SidebarTab _tab;
        SidebarPanel _panel;
#endif

        public MatchHistory History { get { return _history; } }
        public DangerList Danger { get { return _danger; } }
        public UiPrefs Prefs { get { return _uiPrefs; } }
        public string LastAlertMessage { get { return _lastAlertMessage; } }
        public int AlertCount { get { return _alertCount; } }
        public bool SidebarToggleObserved { get { return _sidebarToggleObserved; } }

        public void SetTestResolver(ICardNameResolver resolver) { _testResolver = resolver; }
        public void SetObserverForTest(bool isObserver) { _forceObserverForTest = isObserver; }

        public override void OnLoad(ModContext ctx)
        {
            HistoryStore.LoadDanger(ctx.Data, _danger);
            HistoryStore.LoadUiPrefs(ctx.Data, _uiPrefs);
            bool restoredMatch = HistoryStore.LoadMatch(ctx.Data, _history);

            _enableToast = ctx.Config.Bind("alerts", "enableToast", true, "进入摆牌阶段命中危险牌时弹 Toast 提示");
            _enableFlash = ctx.Config.Bind("alerts", "enableFlash", true, "命中危险牌时右侧贴边标签变红闪烁");
            _showTab = ctx.Config.Bind("ui", "showTab", true, "对局中显示屏幕右侧贴边标签");
            _showTab.OnChanged(OnShowTabChanged);

            if (!ctx.Input.RegisterHotkey(HotkeyId, DefaultHotkey, ToggleSidebar))
            {
                ctx.Log.Warn("热键 " + DefaultHotkey + " 已被其他 mod 占用，可在管理器里为「" + HotkeyId + "」改键");
            }

            ctx.Events.OnRoundStarted(OnRoundStarted);

#if YX_GAME
            _cardNames = new CardNames();
            _tab = new SidebarTab(ctx, ToggleSidebar);
            _panel = new SidebarPanel(ctx, _history, _danger, _cardNames, _uiPrefs, _tab, OnDangerListChanged, OnUiPrefsChanged, OnPanelVisibilityChanged);
            ctx.Events.OnNetIn<GameStatus>(OnGameStatusIn);
            ctx.MainThread.Post(SyncInMemoryStatusOnStart);
#endif

            if (restoredMatch)
            {
                ctx.Log.Info("对手牌谱已加载 v" + ctx.Version + "（已恢复对局第" + CardIdMath.IntText(_history.CurrentRound) + "轮记录）");
            }
            else
            {
                ctx.Log.Info("对手牌谱已加载 v" + ctx.Version + "（危险牌启用 " + CardIdMath.IntText(_danger.EnabledCount) + " 条）");
            }
        }

        public override void OnGameReady()
        {
#if YX_GAME
            if (_cardNames != null)
            {
                _cardNames.ResolveDangerIds(_danger);
            }
#endif
        }

        public override void OnSceneChanged(GameScene scene)
        {
            _currentScene = scene;

            if (IsObserverMode())
            {
                HideUi();
                return;
            }

            if (scene == GameScene.Lobby || scene == GameScene.Home)
            {
                HideUi();
                if (_history.HasData)
                {
                    ClearCurrentMatch("返回大厅/主界面");
                }
                return;
            }

            if (scene == GameScene.Placement)
            {
#if YX_GAME
                if (_cardNames != null) _cardNames.ResolveDangerIds(_danger);
#endif
                SyncTabVisibility();
                EvaluatePlacementAlert();
            }
            else if (scene == GameScene.Battle)
            {
                SyncTabVisibility();
#if YX_GAME
                if (_tab != null) _tab.SetAlert(false, 0, false);
#endif
            }
        }

        public override void OnDisable()
        {
#if YX_GAME
            if (_panel != null) _panel.Destroy();
            if (_tab != null) _tab.Destroy();
#endif
        }

        /// <summary>
        /// 摄入提取后的只读协议帧（游戏内由 StatusReader 调用，测试中由 TestHost 直接调用）。
        /// </summary>
        public IngestResult IngestFrame(MatchFrame frame)
        {
            if (IsObserverMode())
            {
                HideUi();
                return new IngestResult();
            }

            IngestResult res = _history.Ingest(frame);

            if (res.MatchEnded)
            {
                _lastAlertKey = "";
                _loggedSampleThisMatch = false;
                HistoryStore.ClearMatch(Context.Data);
#if YX_GAME
                if (_panel != null) _panel.MarkDataDirty();
#endif
                HideUi();
                Context.Log.Info("对局结束，已清空对手牌谱记录");
                return res;
            }

            if (res.MatchReset)
            {
                _lastAlertKey = "";
                _loggedSampleThisMatch = false;
#if YX_GAME
                if (_panel != null) _panel.MarkDataDirty();
#endif
            }

            if (res.Changed)
            {
                HistoryStore.SaveMatch(Context.Data, _history);
            }

            LogFirstSampleIfNeeded();

#if YX_GAME
            if (_cardNames != null) _cardNames.ResolveDangerIds(_danger);
            if (res.RoundAdvanced && _panel != null)
            {
                _panel.OnNewRoundFocusNextOpponent();
            }
            else if (res.Changed && _panel != null)
            {
                _panel.OnDataUpdated();
            }
#endif

            if (_currentScene == GameScene.Placement)
            {
                SyncTabVisibility();
                EvaluatePlacementAlert();
            }

            return res;
        }

        public void OnDangerListChanged()
        {
            HistoryStore.SaveDanger(Context.Data, _danger);
            if (_currentScene == GameScene.Placement)
            {
                _lastAlertKey = "";
                EvaluatePlacementAlert();
            }
        }

        public void OnUiPrefsChanged()
        {
            HistoryStore.SaveUiPrefs(Context.Data, _uiPrefs);
        }

        void OnRoundStarted(int round)
        {
            if (IsObserverMode()) return;

#if YX_GAME
            if (_panel != null) _panel.OnNewRoundFocusNextOpponent();
#endif
            if (_currentScene == GameScene.Placement)
            {
                EvaluatePlacementAlert();
            }
        }

        void OnShowTabChanged(bool show)
        {
            SyncTabVisibility();
        }

        void ToggleSidebar()
        {
            if (IsObserverMode())
            {
                Context.Log.Debug("观战/回放模式下对手牌谱已禁用");
                return;
            }

            _sidebarToggleObserved = true;
#if YX_GAME
            if (_panel == null) return;
            if (_panel.IsOpen)
            {
                _panel.Close();
            }
            else
            {
                if (_cardNames != null) _cardNames.ResolveDangerIds(_danger);
                _panel.Open();
                if (_tab != null) _tab.AcknowledgeFlash();
            }
#else
            Context.Log.Info("切换对手牌谱窗口（纯 Core 模式）");
#endif
        }

        void EvaluatePlacementAlert()
        {
            if (IsObserverMode()) return;
            if (_currentScene != GameScene.Placement) return;

            PlayerHistory nextOpp = _history.GetNextOpponent();
            if (nextOpp == null || nextOpp.RoundCount == 0)
            {
#if YX_GAME
                if (_tab != null) _tab.SetAlert(false, 0, false);
#endif
                return;
            }

            ICardNameResolver resolver = GetResolver();
            List<DangerHit> hits = _danger.FindHits(nextOpp, resolver);
            if (hits.Count == 0)
            {
#if YX_GAME
                if (_tab != null) _tab.SetAlert(false, 0, false);
#endif
                return;
            }

            string alertKey = _history.MatchKey + ":" + CardIdMath.IntText(_history.CurrentRound) + ":" + nextOpp.Uid;
            if (string.Equals(alertKey, _lastAlertKey, StringComparison.Ordinal))
            {
                return;
            }

            _lastAlertKey = alertKey;
            _alertCount++;
            _lastAlertMessage = DangerList.FormatAlertMessage(nextOpp.DisplayName, hits);
            Context.Log.Info(_lastAlertMessage);

#if YX_GAME
            bool shouldFlash = _enableFlash != null && _enableFlash.Value;
            if (_tab != null)
            {
                _tab.SetAlert(true, hits.Count, shouldFlash);
            }
            if (_enableToast != null && _enableToast.Value)
            {
                Ui.Toast(_lastAlertMessage);
            }
#endif
        }

        void ClearCurrentMatch(string reason)
        {
            _history.Clear();
            _lastAlertKey = "";
            _loggedSampleThisMatch = false;
            HistoryStore.ClearMatch(Context.Data);
#if YX_GAME
            if (_panel != null) _panel.MarkDataDirty();
#endif
            Context.Log.Debug("已清空当前对局历史：" + reason);
        }

        void SyncTabVisibility()
        {
#if YX_GAME
            if (_tab == null) return;
            bool inMatch = _currentScene == GameScene.Placement || _currentScene == GameScene.Battle;
            bool allow = inMatch && !IsObserverMode() && (_showTab == null || _showTab.Value);
            _tab.SetVisible(allow);
#endif
        }

        void HideUi()
        {
#if YX_GAME
            if (_panel != null) _panel.HideImmediate();
            if (_tab != null)
            {
                _tab.SetAlert(false, 0, false);
                _tab.SetVisible(false);
            }
#endif
        }

        bool IsObserverMode()
        {
            if (_forceObserverForTest) return true;
#if YX_GAME
            return StatusReader.IsObserverOrReplay();
#else
            return false;
#endif
        }

        ICardNameResolver GetResolver()
        {
            if (_testResolver != null) return _testResolver;
#if YX_GAME
            return _cardNames;
#else
            return null;
#endif
        }

        void LogFirstSampleIfNeeded()
        {
            if (_loggedSampleThisMatch) return;
            PlayerHistory nextOpp = _history.GetNextOpponent();
            if (nextOpp == null || nextOpp.RoundCount == 0) return;
            RoundSnapshot latest = nextOpp.Rounds[0];
            if (latest == null || latest.CardIds == null || latest.CardIds.Length == 0) return;

            _loggedSampleThisMatch = true;
            Context.Log.Debug(
                "首次采样校验：self=" + _history.SelfUid
                + " nextOpp=" + nextOpp.Uid
                + " round=" + CardIdMath.IntText(latest.Round)
                + " usedCards=" + CardIdMath.IntText(latest.CardIds.Length));
        }

#if YX_GAME
        void OnGameStatusIn(GameStatus status)
        {
            if (status == null) return;
            MatchFrame frame = StatusReader.Extract(status);
            if (frame == null)
            {
                if (StatusReader.IsObserverOrReplay()) HideUi();
                return;
            }
            IngestFrame(frame);
        }

        void SyncInMemoryStatusOnStart()
        {
            if (StatusReader.IsObserverOrReplay())
            {
                HideUi();
                return;
            }
            if (_cardNames != null) _cardNames.ResolveDangerIds(_danger);

            GameStatus current = StatusReader.TryReadInMemoryStatus();
            if (current != null)
            {
                MatchFrame frame = StatusReader.Extract(current);
                if (frame != null) IngestFrame(frame);
            }
        }

        void OnPanelVisibilityChanged()
        {
            if (_tab == null || _panel == null) return;
            _tab.SetWindowOpen(_panel.IsOpen);
        }
#endif
    }
}
