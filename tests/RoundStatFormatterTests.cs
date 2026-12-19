using EnemyBoard.Core;
using Xunit;

namespace EnemyBoard.Tests
{
    public sealed class RoundStatFormatterTests
    {
        [Fact]
        public void FormatSnapshot_FirstRound_OmitsDelta()
        {
            var snap = new RoundSnapshot(1, 1, 100, 6, 0, 40, new int[] { 101 });

            Assert.Equal("第1轮·炼气", RoundStatFormatter.FormatRoundBadge(snap));
            Assert.Equal("命元 100", RoundStatFormatter.FormatLife(snap.Life));
            Assert.Equal("修为 6", RoundStatFormatter.FormatSnapshotExp(snap, null));
            Assert.Equal("血限 40", RoundStatFormatter.FormatSnapshotMaxHp(snap, null));
        }

        [Fact]
        public void FormatSnapshot_WithPreviousRound_ShowsSignedDelta()
        {
            var prev = new RoundSnapshot(4, 2, 95, 22, 6, 51, new int[] { 101, 102 });
            var cur = new RoundSnapshot(5, 3, 93, 26, 8, 60, new int[] { 101, 102, 103 });

            Assert.Equal("第5轮·金丹", RoundStatFormatter.FormatRoundBadge(cur));
            Assert.Equal("修为 26(+4)", RoundStatFormatter.FormatSnapshotExp(cur, prev));
            Assert.Equal("血限 60(+9)", RoundStatFormatter.FormatSnapshotMaxHp(cur, prev));
        }

        [Fact]
        public void FormatSnapshot_NegativeOrZeroDelta_FormatsAccurately()
        {
            var prev = new RoundSnapshot(6, 3, 88, 30, 10, 62, new int[0]);
            var cur = new RoundSnapshot(7, 3, 80, 30, 8, 60, new int[0]);

            Assert.Equal("修为 30(+0)", RoundStatFormatter.FormatSnapshotExp(cur, prev));
            Assert.Equal("血限 60(-2)", RoundStatFormatter.FormatSnapshotMaxHp(cur, prev));
        }

        [Fact]
        public void FormatPlayerLiveSummary_IncludesNextPrefixAndLiveDelta()
        {
            var ph = new PlayerHistory("u2", "傀儡-地狱");
            ph.CurrentLevel = 3;
            ph.CurrentLife = 93;
            ph.CurrentExp = 30;
            ph.CurrentTotalMaxHp = 64;
            ph.UpsertRound(new RoundSnapshot(6, 3, 93, 26, 10, 62, new int[] { 101 }));

            string summary = RoundStatFormatter.FormatPlayerLiveSummary(ph, true);
            Assert.Equal("下轮：傀儡-地狱 · 金丹 · 命元 93 · 修为 30(+4) · 血限 64(+2)", summary);

            string nonNext = RoundStatFormatter.FormatPlayerLiveSummary(ph, false);
            Assert.Equal("傀儡-地狱 · 金丹 · 命元 93 · 修为 30(+4) · 血限 64(+2)", nonNext);
        }
    }
}
