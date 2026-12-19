using System.Collections.Generic;
using System.Linq;
using EnemyBoard;
using EnemyBoard.Core;
using Xunit;
using Yx.ModSdk;
using Yx.ModSdk.Testing;
using Yx.Shared;

public class MatchHistoryTests
{
    const string ModId = "com.cuanbei.enemyboard";

    static MatchFrame MakeFrame(
        string matchKey,
        int round,
        string selfUid,
        string nextOppUid,
        params PlayerFrame[] players)
    {
        var frame = new MatchFrame
        {
            MatchKey = matchKey,
            Round = round,
            SelfUid = selfUid,
            NextOpponentUid = nextOppUid
        };
        for (int i = 0; i < players.Length; i++) frame.Players.Add(players[i]);
        return frame;
    }

    static PlayerFrame MakePlayer(
        string uid,
        string name,
        int life,
        int level,
        bool isSelf,
        string nextOpp,
        int[] lastUsedCards,
        int lastLevel = 0,
        int lastLife = 0)
    {
        return new PlayerFrame
        {
            Uid = uid,
            Name = name,
            CurrentLife = life,
            CurrentLevel = level,
            IsSelf = isSelf,
            NextOpponentUid = nextOpp ?? "",
            HasLastRound = lastUsedCards != null,
            LastRoundLevel = lastLevel > 0 ? lastLevel : level,
            LastRoundLife = lastLife > 0 ? lastLife : life,
            LastRoundUsedCards = lastUsedCards
        };
    }

    [Fact]
    public void Multi_round_ingestion_stores_descending_order_and_preserves_slot_order()
    {
        var history = new MatchHistory();

        // 第 2 轮收到第 1 轮摆牌
        IngestResult r2 = history.Ingest(MakeFrame(
            "ts_1001", 2, "u_self", "u_b",
            MakePlayer("u_self", "我", 100, 1, true, "u_b", new[] { 1000001, 1000002 }),
            MakePlayer("u_b", "对手乙", 96, 1, false, "u_self", new[] { 1000010, 1010020, 1000030 })));
        Assert.True(r2.Changed);
        Assert.True(r2.RoundAdvanced);

        // 第 3 轮收到第 2 轮摆牌
        IngestResult r3 = history.Ingest(MakeFrame(
            "ts_1001", 3, "u_self", "u_c",
            MakePlayer("u_self", "我", 92, 2, true, "u_c", new[] { 1000001, 1000002, 1000003 }),
            MakePlayer("u_b", "对手乙", 90, 2, false, "u_c", new[] { 1020055, 1000099, 1000010, 1000044 }),
            MakePlayer("u_c", "对手丙", 88, 2, false, "u_self", new[] { 1000077, 1000088 })));
        Assert.True(r3.Changed);
        Assert.Equal("u_c", history.NextOpponentUid);

        PlayerHistory oppB = history.GetPlayer("u_b");
        Assert.NotNull(oppB);
        Assert.Equal(2, oppB.RoundCount);
        // 倒序：第 2 轮在上，第 1 轮在下
        Assert.Equal(2, oppB.Rounds[0].Round);
        Assert.Equal(new[] { 1020055, 1000099, 1000010, 1000044 }, oppB.Rounds[0].CardIds);
        Assert.Equal(1, oppB.Rounds[1].Round);
        Assert.Equal(new[] { 1000010, 1010020, 1000030 }, oppB.Rounds[1].CardIds);

        // 顶部切换列表：下轮对手排首位且不包含自己
        List<PlayerHistory> selectable = history.GetSelectableOpponents();
        Assert.Equal(2, selectable.Count);
        Assert.Equal("u_c", selectable[0].Uid);
        Assert.Equal("u_b", selectable[1].Uid);
    }

    [Fact]
    public void Duplicate_packets_are_deduplicated_and_empty_does_not_overwrite_valid_round()
    {
        var history = new MatchHistory();
        MatchFrame f2 = MakeFrame(
            "ts_2001", 2, "u_self", "u_b",
            MakePlayer("u_b", "对手乙", 90, 1, false, "u_self", new[] { 1000011, 1000022 }));

        Assert.True(history.Ingest(f2).Changed);
        Assert.False(history.Ingest(f2).Changed);

        // 同一回合发来空摆牌不应覆盖已记录的有效牌
        MatchFrame emptyF2 = MakeFrame(
            "ts_2001", 2, "u_self", "u_b",
            MakePlayer("u_b", "对手乙", 90, 1, false, "u_self", new int[0]));
        history.Ingest(emptyF2);

        PlayerHistory oppB = history.GetPlayer("u_b");
        Assert.Equal(1, oppB.RoundCount);
        Assert.Equal(new[] { 1000011, 1000022 }, oppB.Rounds[0].CardIds);
    }

    [Fact]
    public void New_match_key_or_match_end_clears_previous_history()
    {
        var history = new MatchHistory();
        history.Ingest(MakeFrame(
            "ts_old", 3, "u_self", "u_b",
            MakePlayer("u_b", "旧对手", 80, 2, false, "u_self", new[] { 1000011 })));
        Assert.Equal(1, history.PlayerCount);

        // 换局：matchKey 变化
        IngestResult reset = history.Ingest(MakeFrame(
            "ts_new", 1, "u_self", "u_x",
            MakePlayer("u_x", "新对手", 100, 1, false, "u_self", null)));
        Assert.True(reset.MatchReset);
        Assert.Null(history.GetPlayer("u_b"));
        Assert.NotNull(history.GetPlayer("u_x"));

        // 结束对局：清空
        IngestResult ended = history.Ingest(new MatchFrame { MatchKey = "ts_new", Round = 8, IsEnded = true });
        Assert.True(ended.MatchEnded);
        Assert.False(history.HasData);
        Assert.Equal(0, history.PlayerCount);
    }

    [Fact]
    public void Reload_mid_match_restores_history_from_ctx_data_including_json_double_numbers()
    {
        using (TestHost host = TestHost.Start())
        {
            EnemyBoardMod mod = host.Load<EnemyBoardMod>(ModId, "0.3.0");
            Assert.NotNull(mod);
            Assert.Equal(ModStates.Running, host.Find(ModId).State);

            var pSelf2 = MakePlayer("u_self", "我", 100, 1, true, "u_b", new[] { 1000001 });
            var pB2 = MakePlayer("u_b", "对手乙", 95, 1, false, "u_self", new[] { 1000100, 1010200 });
            pB2.CurrentExp = 7;
            pB2.CurrentExtraMaxHp = 2;
            pB2.CurrentTotalMaxHp = 42;
            pB2.LastRoundExp = 4;
            pB2.LastRoundExtraMaxHp = 0;
            pB2.LastRoundTotalMaxHp = 40;
            mod.IngestFrame(MakeFrame("ts_reload", 2, "u_self", "u_b", pSelf2, pB2));

            var pSelf3 = MakePlayer("u_self", "我", 90, 2, true, "u_b", new[] { 1000002 });
            var pB3 = MakePlayer("u_b", "对手乙", 88, 2, false, "u_self", new[] { 1020300 });
            pB3.CurrentExp = 11;
            pB3.CurrentExtraMaxHp = 4;
            pB3.CurrentTotalMaxHp = 49;
            pB3.LastRoundExp = 7;
            pB3.LastRoundExtraMaxHp = 2;
            pB3.LastRoundTotalMaxHp = 42;
            mod.IngestFrame(MakeFrame("ts_reload", 3, "u_self", "u_b", pSelf3, pB3));

            // 模拟管理器把 JSON 落盘后以 double 数值重新下发给热重载的新实例
            Dictionary<string, object> savedMatch = mod.Context.Data.Get<Dictionary<string, object>>(HistoryStore.MatchDataKey, null);
            Assert.NotNull(savedMatch);
            object jsonized = ConvertIntsToDoubles(savedMatch);

            var reloadData = new Dictionary<string, object>
            {
                [HistoryStore.MatchDataKey] = jsonized
            };

            EnemyBoardMod reloaded = host.Reload<EnemyBoardMod>(ModId, "0.3.0", data: reloadData);
            Assert.NotNull(reloaded);
            Assert.Equal("ts_reload", reloaded.History.MatchKey);
            Assert.Equal(3, reloaded.History.CurrentRound);
            Assert.Equal("u_b", reloaded.History.NextOpponentUid);

            PlayerHistory restoredB = reloaded.History.GetPlayer("u_b");
            Assert.NotNull(restoredB);
            Assert.Equal(11, restoredB.CurrentExp);
            Assert.Equal(4, restoredB.CurrentExtraMaxHp);
            Assert.Equal(49, restoredB.CurrentTotalMaxHp);
            Assert.Equal(2, restoredB.RoundCount);
            Assert.Equal(2, restoredB.Rounds[0].Round);
            Assert.Equal(7, restoredB.Rounds[0].Exp);
            Assert.Equal(2, restoredB.Rounds[0].ExtraMaxHp);
            Assert.Equal(42, restoredB.Rounds[0].TotalMaxHp);
            Assert.Equal(new[] { 1020300 }, restoredB.Rounds[0].CardIds);
            Assert.Equal(1, restoredB.Rounds[1].Round);
            Assert.Equal(4, restoredB.Rounds[1].Exp);
            Assert.Equal(40, restoredB.Rounds[1].TotalMaxHp);
            Assert.Equal(new[] { 1000100, 1010200 }, restoredB.Rounds[1].CardIds);

            // 返回大厅后清空记录并移除持久化键
            host.SetScene(GameScene.Lobby);
            Assert.False(reloaded.History.HasData);
            Assert.False(reloaded.Context.Data.Has(HistoryStore.MatchDataKey));
        }
    }

    [Fact]
    public void Observer_mode_completely_disables_recording_alerts_and_hotkey()
    {
        using (TestHost host = TestHost.Start())
        {
            EnemyBoardMod mod = host.Load<EnemyBoardMod>(ModId, "0.2.0");
            mod.SetObserverForTest(true);
            host.SetScene(GameScene.Placement);

            mod.IngestFrame(MakeFrame(
                "ts_obs", 2, "u_self", "u_b",
                MakePlayer("u_b", "对手乙", 90, 1, false, "u_self", new[] { 1000100 })));

            Assert.False(mod.History.HasData);
            Assert.Equal(0, mod.AlertCount);

            Assert.Equal(1, host.PressHotkey("Ctrl+Shift+H"));
            Assert.False(mod.SidebarToggleObserved);
            Assert.DoesNotContain(host.Logs(ModId), l => l.Lvl == "error");
        }
    }

    [Fact]
    public void Hotkey_ctrl_shift_h_toggles_sidebar_in_normal_play()
    {
        using (TestHost host = TestHost.Start())
        {
            EnemyBoardMod mod = host.Load<EnemyBoardMod>(ModId, "0.2.0");
            Assert.Equal(1, host.PressHotkey("ctrl+shift+h"));
            Assert.True(mod.SidebarToggleObserved);
            Assert.DoesNotContain(host.Logs(ModId), l => l.Lvl == "error");
        }
    }

    [Fact]
    public void UiPrefs_size_tier_and_drag_position_persist_across_reload()
    {
        using (TestHost host = TestHost.Start())
        {
            EnemyBoardMod mod = host.Load<EnemyBoardMod>(ModId, "0.2.0");
            Assert.Equal(UiPrefs.TierMedium, mod.Prefs.SizeTier);
            Assert.False(mod.Prefs.HasPosition);

            mod.Prefs.SizeTier = UiPrefs.TierLarge;
            mod.Prefs.HasPosition = true;
            mod.Prefs.PosX = -185.5f;
            mod.Prefs.PosY = 72.25f;
            mod.OnUiPrefsChanged();

            Dictionary<string, object> saved = mod.Context.Data.Get<Dictionary<string, object>>(HistoryStore.UiPrefsDataKey, null);
            Assert.NotNull(saved);
            object jsonized = ConvertIntsToDoubles(saved);

            EnemyBoardMod reloaded = host.Reload<EnemyBoardMod>(
                ModId,
                "0.2.0",
                data: new Dictionary<string, object> { [HistoryStore.UiPrefsDataKey] = jsonized });

            Assert.NotNull(reloaded);
            Assert.Equal(UiPrefs.TierLarge, reloaded.Prefs.SizeTier);
            Assert.True(reloaded.Prefs.HasPosition);
            Assert.Equal(-185.5f, reloaded.Prefs.PosX, 2);
            Assert.Equal(72.25f, reloaded.Prefs.PosY, 2);
            Assert.DoesNotContain(host.Logs(ModId), l => l.Lvl == "error");
        }
    }

    static object ConvertIntsToDoubles(object node)
    {
        if (node is int i) return (double)i;
        if (node is Dictionary<string, object> dict)
        {
            var copy = new Dictionary<string, object>();
            foreach (var kv in dict) copy[kv.Key] = ConvertIntsToDoubles(kv.Value);
            return copy;
        }
        if (node is List<object> list)
        {
            return list.Select(ConvertIntsToDoubles).ToList();
        }
        return node;
    }
}
