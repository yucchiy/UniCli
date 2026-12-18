#if UNITY_6000_7_OR_NEWER
using System;
using UniCli.Server.Editor.Handlers;
using UnityEditor;

namespace UniCli.Server.Editor.Dialogs
{
    /// <summary>
    /// Feeds <see cref="ModalDialogTracker.Shared"/> from EditorDialogEvents, which Unity added in 6000.7.
    /// Older Editors have no hook that fires before a modal dialog blocks the main thread.
    /// </summary>
    [InitializeOnLoad]
    internal static class EditorDialogEventsBridge
    {
        static EditorDialogEventsBridge()
        {
            EditorDialogEvents.dialogWillShow -= OnDialogWillShow;
            EditorDialogEvents.dialogWillShow += OnDialogWillShow;
            EditorDialogEvents.dialogDismissed -= OnDialogDismissed;
            EditorDialogEvents.dialogDismissed += OnDialogDismissed;
        }

        private static void OnDialogWillShow(DialogEventInfo info)
        {
            var labels = info.ButtonLabels;
            var buttons = new string[labels?.Count ?? 0];
            for (var i = 0; i < buttons.Length; i++)
                buttons[i] = labels[i];

            var dialog = new OpenDialogInfo
            {
                id = info.Id,
                title = info.Title ?? "",
                message = info.Message ?? "",
                buttons = buttons
            };

            // Still on the main thread: this is the last chance to read live Editor state
            // before the dialog blocks it.
            var tracker = ModalDialogTracker.Shared;
            var openDialogs = tracker.GetOpenDialogs();
            Array.Resize(ref openDialogs, openDialogs.Length + 1);
            openDialogs[openDialogs.Length - 1] = dialog;

            StatusSnapshot snapshot = null;
            try
            {
                snapshot = EditorStatusHandler.CreateSnapshot(openDialogs);
            }
            catch (Exception ex)
            {
                UniCliEditorLog.LogError($"[UniCli] Failed to capture Editor.Status for dialog: {ex.Message}");
            }

            tracker.OnOpened(dialog, snapshot);
        }

        private static void OnDialogDismissed(DialogEventInfo info)
        {
            ModalDialogTracker.Shared.OnClosed(info.Id);
        }
    }
}
#endif
