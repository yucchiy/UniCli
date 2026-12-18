#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace UniCli.Server.Editor.Dialogs
{
    [Serializable]
    public sealed class OpenDialogInfo
    {
        public int id;
        public string title = "";
        public string message = "";
        public string[] buttons = Array.Empty<string>();
    }

    /// <summary>
    /// Thread-safe record of the modal dialogs the Editor has open.
    /// Fed on the main thread by <see cref="EditorDialogEventsBridge"/> (Unity 6000.7+) and read
    /// from pipe threads, which keep answering while a dialog blocks the main thread.
    /// </summary>
    public sealed class ModalDialogTracker
    {
        public static ModalDialogTracker Shared { get; } = new();

        private readonly object _lock = new();
        private readonly List<OpenDialogInfo> _open = new();
        private StatusSnapshot? _statusSnapshot;

        /// <summary>Raised on the main thread right before a dialog starts blocking it.</summary>
        public event Action<OpenDialogInfo>? DialogOpened;

        public void OnOpened(OpenDialogInfo info, StatusSnapshot? statusSnapshot)
        {
            if (info == null)
                throw new ArgumentNullException(nameof(info));

            lock (_lock)
            {
                _open.RemoveAll(d => d.id == info.id);
                _open.Add(info);
                if (statusSnapshot != null)
                    _statusSnapshot = statusSnapshot;
            }

            DialogOpened?.Invoke(info);
        }

        public void OnClosed(int id)
        {
            lock (_lock)
            {
                _open.RemoveAll(d => d.id == id);
                if (_open.Count == 0)
                    _statusSnapshot = null;
            }
        }

        public OpenDialogInfo[] GetOpenDialogs()
        {
            lock (_lock)
                return _open.ToArray();
        }

        public bool TryGetBlocking(out OpenDialogInfo[] dialogs, out StatusSnapshot? statusSnapshot)
        {
            lock (_lock)
            {
                dialogs = _open.ToArray();
                statusSnapshot = _statusSnapshot;
                return dialogs.Length > 0;
            }
        }

        public static string Describe(OpenDialogInfo dialog)
        {
            var title = string.IsNullOrEmpty(dialog.title) ? "(untitled)" : dialog.title;
            var buttons = dialog.buttons is { Length: > 0 }
                ? $" [{string.Join("] [", dialog.buttons)}]"
                : "";
            var message = string.IsNullOrEmpty(dialog.message) ? "" : $" — {FirstLine(dialog.message)}";
            return $"\"{title}\"{message}{buttons}";
        }

        public static string DescribeAll(IEnumerable<OpenDialogInfo> dialogs)
        {
            return string.Join("; ", dialogs.Select(Describe));
        }

        private static string FirstLine(string text)
        {
            var newline = text.IndexOfAny(new[] { '\r', '\n' });
            return newline < 0 ? text : text.Substring(0, newline) + " …";
        }
    }

    /// <summary>
    /// Editor.Status rendered on the main thread when a dialog opened, so the pipe thread can
    /// still answer Editor.Status while the main thread is blocked.
    /// </summary>
    public sealed class StatusSnapshot
    {
        public string Json { get; }
        public string Text { get; }

        public StatusSnapshot(string json, string text)
        {
            Json = json;
            Text = text;
        }
    }
}
