using System.Collections.Generic;
using EnemyBoard;
using EnemyBoard.Core;
using Xunit;
using Yx.ModSdk;
using Yx.ModSdk.Testing;

public class DangerListTests
{
    const string ModId = "com.cuanbei.enemyboard";

    sealed class FakeCardResolver : ICardNameResolver
    {
        readonly Dictionary<int, string> _names = new Dictionary<int, string>
        {
            [1000101] = "冰灵护体丹",
            [1000102] = "天音困仙曲",
            [1000103] = "弱体符",
            [1000104] = "万邪入体咒",
            [1000105] = "幽绪乱心曲",
            [1000201] = "云剑·探云",
            [1000305] = "游龙"
        };

        public int GetBaseId(int cardId)
        {
            return CardIdMath.GetBaseCardId(cardId);
        }

        public string GetName(int cardId)
        {
            int baseId = GetBaseId(cardId);
            string name;
            if (_names.TryGetValue(baseId, out name)) return name;
            return "#" + CardIdMath.IntText(cardId);
        }
    }

    [Fact]
    public void Preset_danger_list_contains_exact_15_official_cards_and_supports_aliases()
    {
        var danger = new DangerList();
        Assert.Equal(15, danger.Entries.Count);
        Assert.Equal(15, danger.EnabledCount);

        string[] expected = new[]
        {
            "星弈·虎", "星弈·断", "万法归灵剑", "冰灵护体丹",
            "弱体符", "扰心符", "万邪入体咒", "镇魂封元符",
            "幽绪乱心曲", "天音困仙曲", "九煞破灵曲",
            "噬仙古藤", "缚仙古藤", "冰封雪莲", "冰封血莲"
        };
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.NotNull(danger.FindEntry(expected[i], 0));
        }

        // 旧占位牌已移除
        Assert.Null(danger.FindEntry("断肠曲", 0));
        Assert.Null(danger.FindEntry("五雷轰顶", 0));

        // 别名兼容：「万邪入体符」与「万邪入体咒」、「幽虚乱心曲」与「幽绪乱心曲」均可匹配并绑定基础 ID
        Assert.True(danger.IsDanger(1010104, 1000104, "万邪入体符"));
        Assert.True(danger.IsDanger(1020105, 1000105, "幽虚乱心曲"));

        var fresh = new DangerList();
        Assert.Equal(1, fresh.BindBaseId("万邪入体符", 1000104));
        Assert.True(fresh.IsDanger(1020104, 0, ""));
        Assert.NotNull(fresh.FindEntry("万邪入体咒", 0));
    }

    [Fact]
    public void Matches_by_base_card_id_regardless_of_star_level()
    {
        var danger = new DangerList();
        Assert.True(danger.AddManual("游龙", 1010305));

        Assert.True(danger.IsDanger(1000305, 0, ""));
        Assert.True(danger.IsDanger(1010305, 0, ""));
        Assert.True(danger.IsDanger(1020305, 0, ""));
        Assert.False(danger.IsDanger(1000201, 0, "云剑·探云"));
    }

    [Fact]
    public void Builtin_cards_can_be_disabled_individually_and_manual_cards_can_be_removed()
    {
        var danger = new DangerList();
        Assert.Equal(15, danger.Entries.Count);

        Assert.True(danger.IsDanger(1010101, 1000101, "冰灵护体丹"));
        Assert.False(danger.RemoveManual("冰灵护体丹", 1000101));
        Assert.True(danger.SetBuiltinEnabled("冰灵护体丹", false));
        Assert.False(danger.IsDanger(1010101, 1000101, "冰灵护体丹"));

        Assert.True(danger.AddManual("游龙", 1000305));
        Assert.True(danger.IsDanger(1020305, 1000305, "游龙"));
        Assert.True(danger.RemoveManual("游龙", 1000305));
        Assert.False(danger.IsDanger(1020305, 1000305, "游龙"));
    }

    [Fact]
    public void CancelDanger_removes_manual_card_and_disables_builtin_card()
    {
        var danger = new DangerList();
        int builtinCount = danger.Entries.Count;
        danger.BindBaseId("天音困仙曲", 1000102);
        Assert.True(danger.AddManual("游龙", 1000305));
        Assert.Equal(builtinCount + 1, danger.Entries.Count);

        Assert.True(danger.CancelDanger("游龙", 1020305));
        Assert.False(danger.IsDanger(1000305, 1000305, "游龙"));
        Assert.Equal(builtinCount, danger.Entries.Count);

        Assert.True(danger.CancelDanger("天音困仙曲", 1010102));
        Assert.False(danger.IsDanger(1000102, 1000102, "天音困仙曲"));
        Assert.Equal(builtinCount, danger.Entries.Count);
        Assert.False(danger.FindEntry("天音困仙曲", 1000102).Enabled);
    }

    [Fact]
    public void FindHits_catches_earlier_round_danger_cards_and_deduplicates_across_rounds()
    {
        var resolver = new FakeCardResolver();
        var danger = new DangerList();
        danger.BindBaseId("冰灵护体丹", 1000101);
        danger.BindBaseId("天音困仙曲", 1000102);

        var player = new PlayerHistory("u_opp", "琴慕虎");
        player.UpsertRound(new RoundSnapshot(1, 1, 95, new[] { 1000201, 1000102, 1000101 }));
        player.UpsertRound(new RoundSnapshot(2, 2, 90, new[] { 1000201, 1000201 }));
        player.UpsertRound(new RoundSnapshot(3, 3, 85, new[] { 1020101, 1000201 }));

        List<DangerHit> hits = danger.FindHits(player, resolver);
        Assert.Equal(2, hits.Count);

        Assert.Equal("冰灵护体丹", hits[0].CardName);
        Assert.Equal(3, hits[0].LatestRound);
        Assert.Equal(2, hits[0].SeenRounds);

        Assert.Equal("天音困仙曲", hits[1].CardName);
        Assert.Equal(1, hits[1].LatestRound);
        Assert.Equal(1, hits[1].SeenRounds);

        string msg = DangerList.FormatAlertMessage("琴慕虎", hits);
        Assert.Contains("琴慕虎", msg);
        Assert.Contains("冰灵护体丹(R3)", msg);
        Assert.Contains("天音困仙曲(R1)", msg);
    }

    [Fact]
    public void Danger_config_persists_through_ctx_data_roundtrip_and_triggers_placement_alert()
    {
        using (TestHost host = TestHost.Start())
        {
            EnemyBoardMod mod = host.Load<EnemyBoardMod>(ModId, "0.3.0");
            var resolver = new FakeCardResolver();
            mod.SetTestResolver(resolver);

            Assert.True(mod.Danger.SetBuiltinEnabled("弱体符", false));
            Assert.True(mod.Danger.AddManual("游龙", 1000305));
            mod.OnDangerListChanged();

            Dictionary<string, object> savedDanger = mod.Context.Data.Get<Dictionary<string, object>>(HistoryStore.DangerDataKey, null);
            Assert.NotNull(savedDanger);
            EnemyBoardMod reloaded = host.Reload<EnemyBoardMod>(
                ModId,
                "0.3.0",
                data: new Dictionary<string, object> { [HistoryStore.DangerDataKey] = savedDanger });
            reloaded.SetTestResolver(resolver);

            Assert.False(reloaded.Danger.IsDanger(1000103, 1000103, "弱体符"));
            Assert.True(reloaded.Danger.IsDanger(1020305, 1000305, "游龙"));

            host.SetScene(GameScene.Battle);
            var frame2 = new MatchFrame { MatchKey = "ts_alert", Round = 2, SelfUid = "u_self", NextOpponentUid = "u_b" };
            frame2.Players.Add(new PlayerFrame
            {
                Uid = "u_b",
                Name = "剑宗大佬",
                CurrentLife = 92,
                CurrentLevel = 2,
                HasLastRound = true,
                LastRoundLevel = 1,
                LastRoundLife = 96,
                LastRoundUsedCards = new[] { 1010305, 1000201 }
            });
            reloaded.IngestFrame(frame2);
            Assert.Equal(0, reloaded.AlertCount);

            host.SetScene(GameScene.Placement);
            Assert.Equal(1, reloaded.AlertCount);
            Assert.Contains("剑宗大佬", reloaded.LastAlertMessage);
            Assert.Contains("游龙(R1)", reloaded.LastAlertMessage);

            reloaded.IngestFrame(frame2);
            Assert.Equal(1, reloaded.AlertCount);

            host.SetScene(GameScene.Battle);
            var frame3 = new MatchFrame { MatchKey = "ts_alert", Round = 3, SelfUid = "u_self", NextOpponentUid = "u_b" };
            frame3.Players.Add(new PlayerFrame
            {
                Uid = "u_b",
                Name = "剑宗大佬",
                CurrentLife = 86,
                CurrentLevel = 3,
                HasLastRound = true,
                LastRoundLevel = 2,
                LastRoundLife = 92,
                LastRoundUsedCards = new[] { 1000201, 1000201 }
            });
            reloaded.IngestFrame(frame3);
            host.SetScene(GameScene.Placement);

            Assert.Equal(2, reloaded.AlertCount);
            Assert.Contains("游龙(R1)", reloaded.LastAlertMessage);
            Assert.DoesNotContain(host.Logs(ModId), l => l.Lvl == "error");
        }
    }
}
