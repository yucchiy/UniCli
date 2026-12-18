using NUnit.Framework;
using UniCli.Server.Editor.Background;

namespace UniCli.Server.Editor.Tests
{
    [TestFixture]
    public class DelayCallFlusherTests
    {
        private long _now;
        private int _flushes;
        private DelayCallFlusher _flusher;

        [SetUp]
        public void SetUp()
        {
            _now = 1000;
            _flushes = 0;
            _flusher = new DelayCallFlusher(() => _flushes++, () => _now);
        }

        [Test]
        public void OnUpdate_Inactive_FlushesOnFirstCall()
        {
            _flusher.OnUpdate(applicationActive: false);

            Assert.That(_flushes, Is.EqualTo(1));
        }

        [Test]
        public void OnUpdate_Inactive_FlushesAtTheCadence()
        {
            _flusher.OnUpdate(applicationActive: false);
            _now += DelayCallFlusher.IntervalMs - 1;
            _flusher.OnUpdate(applicationActive: false);
            _now += 1;
            _flusher.OnUpdate(applicationActive: false);

            Assert.That(_flushes, Is.EqualTo(2));
        }

        [Test]
        public void OnUpdate_Active_NeverFlushes()
        {
            _flusher.OnUpdate(applicationActive: true);

            Assert.That(_flushes, Is.EqualTo(0));
        }
    }
}
