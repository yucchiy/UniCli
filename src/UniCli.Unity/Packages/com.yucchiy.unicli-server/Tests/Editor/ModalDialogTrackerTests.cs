using System.Collections.Generic;
using NUnit.Framework;
using UniCli.Protocol;
using UniCli.Server.Editor.Dialogs;

namespace UniCli.Server.Editor.Tests
{
    [TestFixture]
    public class ModalDialogTrackerTests
    {
        private static OpenDialogInfo Dialog(int id, string title = "Title") => new()
        {
            id = id,
            title = title,
            message = "Are you sure?\nSecond line",
            buttons = new[] { "OK", "Cancel" }
        };

        [Test]
        public void TryGetBlocking_NoDialog_ReturnsFalse()
        {
            var tracker = new ModalDialogTracker();

            Assert.IsFalse(tracker.TryGetBlocking(out var dialogs, out var snapshot));
            Assert.IsEmpty(dialogs);
            Assert.IsNull(snapshot);
        }

        [Test]
        public void OnOpened_DialogOpen_BlocksWithDialogAndSnapshot()
        {
            var tracker = new ModalDialogTracker();
            var snapshot = new StatusSnapshot("{}", "text");

            tracker.OnOpened(Dialog(1), snapshot);

            Assert.IsTrue(tracker.TryGetBlocking(out var dialogs, out var actual));
            Assert.AreEqual(1, dialogs.Length);
            Assert.AreEqual(1, dialogs[0].id);
            Assert.AreSame(snapshot, actual);
        }

        [Test]
        public void OnClosed_LastDialog_UnblocksAndClearsSnapshot()
        {
            var tracker = new ModalDialogTracker();
            tracker.OnOpened(Dialog(1), new StatusSnapshot("{}", "text"));

            tracker.OnClosed(1);

            Assert.IsFalse(tracker.TryGetBlocking(out _, out var snapshot));
            Assert.IsNull(snapshot);
        }

        [Test]
        public void OnClosed_OneOfTwoDialogs_KeepsBlocking()
        {
            var tracker = new ModalDialogTracker();
            var first = new StatusSnapshot("{\"first\":true}", "first");
            tracker.OnOpened(Dialog(1, "Outer"), first);
            tracker.OnOpened(Dialog(2, "Inner"), new StatusSnapshot("{}", "second"));

            tracker.OnClosed(2);

            Assert.IsTrue(tracker.TryGetBlocking(out var dialogs, out var snapshot));
            Assert.AreEqual(new[] { "Outer" }, System.Array.ConvertAll(dialogs, d => d.title));
            Assert.AreEqual("second", snapshot.Text, "the latest snapshot reflects state just before the newest dialog");
        }

        [Test]
        public void OnClosed_UnknownId_IsIgnored()
        {
            var tracker = new ModalDialogTracker();
            tracker.OnOpened(Dialog(1), null);

            tracker.OnClosed(99);

            Assert.IsTrue(tracker.TryGetBlocking(out var dialogs, out _));
            Assert.AreEqual(1, dialogs.Length);
        }

        [Test]
        public void OnOpened_RaisesDialogOpened()
        {
            var tracker = new ModalDialogTracker();
            var raised = new List<int>();
            tracker.DialogOpened += d => raised.Add(d.id);

            tracker.OnOpened(Dialog(7), null);

            Assert.AreEqual(new[] { 7 }, raised);
        }

        [Test]
        public void Describe_IncludesTitleFirstMessageLineAndButtons()
        {
            var text = ModalDialogTracker.Describe(Dialog(1, "Reimport"));

            Assert.AreEqual("\"Reimport\" — Are you sure? … [OK] [Cancel]", text);
        }

        [Test]
        public void OnceReply_SecondSend_IsDropped()
        {
            var received = new List<string>();
            var reply = new OnceReply(r => received.Add(r.message));

            Assert.IsTrue(reply.TrySend(new CommandResponse { message = "dialog" }));
            Assert.IsFalse(reply.TrySend(new CommandResponse { message = "result" }));

            Assert.AreEqual(new[] { "dialog" }, received);
            Assert.IsTrue(reply.IsSent);
        }
    }
}
