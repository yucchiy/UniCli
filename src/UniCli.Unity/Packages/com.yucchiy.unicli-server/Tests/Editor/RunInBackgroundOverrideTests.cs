using NUnit.Framework;
using UniCli.Server.Editor.Background;

namespace UniCli.Server.Editor.Tests
{
    [TestFixture]
    public class RunInBackgroundOverrideTests
    {
        private sealed class MemoryStore : RunInBackgroundOverride.IStore
        {
            public bool Overridden { get; set; }
            public bool Original { get; set; }
            public bool SessionRequested { get; set; }
            public bool TemporarilyRestored { get; set; }
        }

        private bool _value;
        private MemoryStore _store;
        private RunInBackgroundOverride _override;

        [SetUp]
        public void SetUp()
        {
            _value = false;
            _store = new MemoryStore();
            _override = new RunInBackgroundOverride(() => _value, v => _value = v, _store);
        }

        [Test]
        public void BeginPlaySession_ProjectValueOff_TurnsItOnAndRecordsOriginal()
        {
            Assert.That(_override.BeginPlaySession(), Is.True);

            Assert.That(_value, Is.True);
            Assert.That(_store.Overridden, Is.True);
            Assert.That(_store.Original, Is.False);
        }

        [Test]
        public void BeginPlaySession_ProjectValueOn_RecordsNothing()
        {
            _value = true;

            Assert.That(_override.BeginPlaySession(), Is.False);

            Assert.That(_value, Is.True);
            Assert.That(_store.Overridden, Is.False);
            Assert.That(_store.SessionRequested, Is.False);
        }

        [Test]
        public void EndPlaySession_RestoresProjectValue()
        {
            _override.BeginPlaySession();

            _override.EndPlaySession();

            Assert.That(_value, Is.False);
            Assert.That(_store.Overridden, Is.False);
        }

        [Test]
        public void Reconcile_WithoutSession_LeavesValueAlone()
        {
            _override.Reconcile(playing: true);

            Assert.That(_value, Is.False);
            Assert.That(_store.Overridden, Is.False);
        }

        [Test]
        public void Reconcile_AfterReloadDuringSession_KeepsOverride()
        {
            _override.BeginPlaySession();

            _override.Reconcile(playing: true);

            Assert.That(_value, Is.True);
            Assert.That(_store.Overridden, Is.True);
        }

        [Test]
        public void Reconcile_UserTurnedValueOffDuringOverride_AdoptsUserValue()
        {
            _override.BeginPlaySession();
            _value = false;

            _override.Reconcile(playing: true);

            Assert.That(_value, Is.False);
            Assert.That(_store.Overridden, Is.False);
            Assert.That(_store.SessionRequested, Is.False);
        }

        [Test]
        public void RestoreProjectValue_DuringOverride_PutsOriginalBackUntilNextReconcile()
        {
            _override.BeginPlaySession();

            Assert.That(_override.RestoreProjectValue(), Is.True);
            Assert.That(_value, Is.False);

            _override.Reconcile(playing: true);
            Assert.That(_value, Is.True);
            Assert.That(_store.Overridden, Is.True);
            Assert.That(_store.TemporarilyRestored, Is.False);
        }

        [Test]
        public void RestoreProjectValue_WithoutOverride_DoesNothing()
        {
            _value = true;

            Assert.That(_override.RestoreProjectValue(), Is.False);
            Assert.That(_value, Is.True);
        }

        [Test]
        public void RestoreProjectValue_ThenSessionEnds_LeavesProjectValue()
        {
            _override.BeginPlaySession();
            _override.RestoreProjectValue();

            _override.EndPlaySession();

            Assert.That(_value, Is.False);
            Assert.That(_store.Overridden, Is.False);
            Assert.That(_store.TemporarilyRestored, Is.False);
        }
    }
}
