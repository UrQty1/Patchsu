//Created for Patchsu. Not affiliated with ppy Pty Ltd

// Patchsu patch 3b test (not part of the patch): parsing and matching of the "playdoneby" search keyword.

using NUnit.Framework;
using osu.Game.Screens.Select;

namespace osu.Game.Tests.NonVisual.Filtering
{
    [TestFixture]
    public class ScoreUserFilterTest
    {
        private static FilterCriteria parse(string query, out string remaining)
        {
            var criteria = new FilterCriteria();
            FilterQueryParser.ApplyQueries(criteria, query);
            remaining = criteria.SearchText;
            return criteria;
        }

        [Test]
        public void TestNoKeyword()
        {
            var criteria = parse("artist=foo played=true", out _);
            Assert.That(criteria.ScoreUser, Is.Null);
            Assert.That(criteria.HasLocalScoreFilter, Is.False);
        }

        [Test]
        public void TestPlayedByIsNotRecognised()
        {
            var criteria = parse("playedby=mrekk", out string remaining);
            Assert.That(criteria.ScoreUser, Is.Null);
            Assert.That(remaining, Is.EqualTo("playedby=mrekk"));
        }

        [Test]
        public void TestKeywordRemovedFromSearchText()
        {
            var criteria = parse("camellia playdoneby=other stars>5", out string remaining);
            Assert.That(remaining.Trim(), Is.EqualTo("camellia"));
            Assert.That(criteria.StarDifficulty.Min, Is.EqualTo(5).Within(0.01));
            Assert.That(criteria.HasLocalScoreFilter, Is.True);
        }

        [TestCase("playdoneby=other")]
        [TestCase("playsdoneby=others")]
        [TestCase("scoredoneby=OTHER")]
        [TestCase("scoresdoneby:others")]
        [TestCase("playdoneby!=me")]
        [TestCase("playsdoneby!:self")]
        public void TestOtherOnlineAccount(string query)
        {
            var criteria = parse(query, out string remaining);
            Assert.That(remaining.Trim(), Is.Empty);
            Assert.That(criteria.ScoreUser, Is.Not.Null);

            var matcher = criteria.ScoreUser!.CreateMatcher(1001, "user1");

            // own online play
            Assert.That(matcher(1001, "user1"), Is.False);
            // own offline/guest plays
            Assert.That(matcher(0, "Guest"), Is.False);
            Assert.That(matcher(1, "Guest"), Is.False);
            Assert.That(matcher(1, ""), Is.False);
            Assert.That(matcher(1, "user1"), Is.False);
            // another online player
            Assert.That(matcher(1337, "mrekk"), Is.True);
            // offline-imported .osr of another player (OnlineID left as 1)
            Assert.That(matcher(1, "Cookiezi"), Is.True);
            // another local profile (negative ID)
            Assert.That(matcher(-1, "AltProfile"), Is.True);
        }

        [Test]
        public void TestOtherLocalProfile()
        {
            var criteria = parse("playdoneby=other", out _);
            var matcher = criteria.ScoreUser!.CreateMatcher(-1, "MainProfile");

            Assert.That(matcher(-1, "MainProfile"), Is.False);
            Assert.That(matcher(-2, "AltProfile"), Is.True);
            Assert.That(matcher(0, "Guest"), Is.True);
            Assert.That(matcher(1, "MainProfile"), Is.True);
            Assert.That(matcher(1337, "mrekk"), Is.True);
        }

        [Test]
        public void TestOtherWhenGuest()
        {
            var criteria = parse("playdoneby=other", out _);
            var matcher = criteria.ScoreUser!.CreateMatcher(0, "Guest");

            Assert.That(matcher(0, "Guest"), Is.False);
            Assert.That(matcher(1, "Guest"), Is.False);
            Assert.That(matcher(1, ""), Is.False);
            Assert.That(matcher(1, "mrekk"), Is.True);
            Assert.That(matcher(7562902, "mrekk"), Is.True);
            Assert.That(matcher(-1, "Local"), Is.True);
        }

        [TestCase("playdoneby=me")]
        [TestCase("scoredoneby=self")]
        [TestCase("playsdoneby!=other")]
        public void TestSelf(string query)
        {
            var criteria = parse(query, out _);
            var matcher = criteria.ScoreUser!.CreateMatcher(1001, "user1");

            Assert.That(matcher(1001, "user1"), Is.True);
            Assert.That(matcher(0, "Guest"), Is.True);
            Assert.That(matcher(1, "mrekk"), Is.False);
            Assert.That(matcher(1337, "mrekk"), Is.False);
        }

        [Test]
        public void TestSubstringCaseInsensitive()
        {
            var criteria = parse("playdoneby=rek", out _);
            var matcher = criteria.ScoreUser!.CreateMatcher(1001, "user1");

            Assert.That(matcher(7562902, "mrekk"), Is.True);
            Assert.That(matcher(7562902, "MREKK_ALT"), Is.True);
            Assert.That(matcher(1337, "chocomint"), Is.False);
        }

        [Test]
        public void TestQuotedNamesAndLiteralKeywords()
        {
            var spaced = parse("playdoneby='white cat'", out string remaining);
            Assert.That(remaining.Trim(), Is.Empty);
            var spacedMatcher = spaced.ScoreUser!.CreateMatcher(1001, "user1");
            Assert.That(spacedMatcher(1337, "White Cat"), Is.True);
            Assert.That(spacedMatcher(1337, "WhiteCat"), Is.False);

            // unclosed quote while typing
            var typing = parse("scoredoneby=\"white ca", out remaining);
            Assert.That(remaining.Trim(), Is.Empty);
            Assert.That(typing.ScoreUser!.CreateMatcher(1001, "user1")(1337, "White Cat"), Is.True);

            // quoted 'other' matches literal username substring, not the "other" keyword
            var literalOther = parse("playdoneby='other'", out _);
            var literalMatcher = literalOther.ScoreUser!.CreateMatcher(1001, "user1");
            Assert.That(literalMatcher(1337, "AnotherPlayer"), Is.True);
            Assert.That(literalMatcher(1337, "mrekk"), Is.False);
            Assert.That(literalOther.ScoreUser.Key, Is.Not.EqualTo(parse("playdoneby=other", out _).ScoreUser!.Key));
        }

        [Test]
        public void TestApostropheInUnquotedUsername()
        {
            var criteria = parse("playdoneby=O'Brien", out string remaining);
            Assert.That(remaining.Trim(), Is.Empty);
            Assert.That(criteria.ScoreUser!.CreateMatcher(1001, "user1")(1337, "o'brien"), Is.True);
        }

        [Test]
        public void TestMultipleConditions()
        {
            var criteria = parse("playdoneby=other scoresdoneby!=mrekk", out string remaining);
            Assert.That(remaining.Trim(), Is.Empty);
            var matcher = criteria.ScoreUser!.CreateMatcher(1001, "user1");

            Assert.That(matcher(1001, "user1"), Is.False);
            Assert.That(matcher(7562902, "mrekk"), Is.False);
            Assert.That(matcher(1337, "chocomint"), Is.True);
        }

        [TestCase("playdoneby=")]
        [TestCase("playdoneby=''")]
        [TestCase("playdoneby=\"  \"")]
        public void TestEmptyValueStaysInSearchText(string query)
        {
            var criteria = parse(query, out string remaining);
            Assert.That(criteria.ScoreUser, Is.Null);
            Assert.That(remaining, Is.EqualTo(query));
        }

        [Test]
        public void TestCombinesWithOtherLocalScoreFilters()
        {
            var criteria = parse("playdoneby=other scorewithmod=DT playdate<30d", out string remaining);
            Assert.That(criteria.ScoreUser, Is.Not.Null);
            Assert.That(criteria.ScoreWithMods, Is.Not.Null);
            Assert.That(criteria.ScoreDate, Is.Not.Null);
            Assert.That(remaining.Trim(), Is.Empty);
        }
    }
}
