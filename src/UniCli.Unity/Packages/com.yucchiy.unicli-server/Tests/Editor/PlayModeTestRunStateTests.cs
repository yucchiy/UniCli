using NUnit.Framework;
using UniCli.Server.Editor.Handlers;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace UniCli.Server.Editor.Tests
{
    [TestFixture]
    public class PlayModeTestRunStateTests
    {
        [Test]
        public void BelongsTo_MatchesOnlyTheRequestThatBeganTheRun()
        {
            var state = new PlayModeTestRunState();
            state.Begin("abc", "failures", 0);

            Assert.That(state.BelongsTo("abc"), Is.True);
            Assert.That(state.BelongsTo("other"), Is.False);
        }

        [Test]
        public void BelongsTo_EmptyRequestId_NeverMatches()
        {
            var state = new PlayModeTestRunState();
            state.Begin("", "failures", 0);

            Assert.That(state.BelongsTo(""), Is.False);
            Assert.That(state.BelongsTo(null), Is.False);
        }

        [Test]
        public void BelongsTo_BeforeAnyRun_IsFalse()
        {
            Assert.That(new PlayModeTestRunState().BelongsTo("abc"), Is.False);
        }

        [Test]
        public void Finish_KeepsResultsForAResentRequest()
        {
            var state = new PlayModeTestRunState();
            state.Begin("abc", "failures", 0);
            state.RecordResult("A.Pass", TestStatus.Passed, 0.1, "", "");
            state.RecordResult("A.Fail", TestStatus.Failed, 0.2, "boom", "at A");
            state.RecordResult("A.Skip", TestStatus.Skipped, 0, "ignored", "");
            state.Finish();

            var response = state.ToResponse();

            Assert.That(state.Status, Is.EqualTo(PlayModeTestRunStatus.Finished));
            Assert.That(state.BelongsTo("abc"), Is.True);
            Assert.That(response.passed, Is.EqualTo(1));
            Assert.That(response.failed, Is.EqualTo(1));
            Assert.That(response.skipped, Is.EqualTo(1));
            Assert.That(response.total, Is.EqualTo(3));
            Assert.That(response.results, Has.Length.EqualTo(2), "the default filter leaves out passed tests");
        }

        [Test]
        public void Begin_ForAnotherRequest_ReplacesThePreviousRun()
        {
            var state = new PlayModeTestRunState();
            state.Begin("first", "all", 0);
            state.RecordResult("A.Pass", TestStatus.Passed, 0.1, "", "");
            state.Finish();

            state.Begin("second", "all", 0);

            Assert.That(state.BelongsTo("first"), Is.False);
            Assert.That(state.Status, Is.EqualTo(PlayModeTestRunStatus.Running));
            Assert.That(state.ToResponse().total, Is.EqualTo(0));
        }

        [Test]
        public void RecordResult_AfterFinish_IsIgnored()
        {
            var state = new PlayModeTestRunState();
            state.Begin("abc", "all", 0);
            state.Finish();

            state.RecordResult("Late", TestStatus.Failed, 0, "", "");

            Assert.That(state.ToResponse().total, Is.EqualTo(0));
        }

        [Test]
        public void Abort_KeepsTheMessage()
        {
            var state = new PlayModeTestRunState();
            state.Begin("abc", "failures", 0);

            state.Abort("compile error");

            Assert.That(state.Status, Is.EqualTo(PlayModeTestRunStatus.Aborted));
            Assert.That(state.AbortMessage, Is.EqualTo("compile error"));
        }

        [Test]
        public void State_SurvivesSerialization()
        {
            var state = new PlayModeTestRunState();
            state.Begin("abc", "all", 0);
            state.RecordResult("A.Fail", TestStatus.Failed, 0.2, "boom", "");
            state.Finish();

            var restored = JsonUtility.FromJson<PlayModeTestRunState>(JsonUtility.ToJson(state));

            Assert.That(restored.BelongsTo("abc"), Is.True);
            Assert.That(restored.Status, Is.EqualTo(PlayModeTestRunStatus.Finished));
            Assert.That(restored.ToResponse().failed, Is.EqualTo(1));
            Assert.That(restored.ToResponse().results[0].message, Is.EqualTo("boom"));
        }
    }
}
