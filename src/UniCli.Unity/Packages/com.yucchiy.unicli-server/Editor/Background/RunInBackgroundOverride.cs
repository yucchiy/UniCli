using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace UniCli.Server.Editor.Background
{
    /// <summary>
    /// Forces Run In Background on for a Play session that a client started, and puts the project's
    /// own value back when the session ends. The override is recorded, so the project's value never
    /// reaches ProjectSettings.asset or a build, and a value the user sets during the override wins.
    /// Mirrors how the Unity CLI (com.unity.pipeline) handles editor.playmode start.
    /// </summary>
    internal sealed class RunInBackgroundOverride
    {
        internal interface IStore
        {
            bool Overridden { get; set; }
            bool Original { get; set; }
            bool SessionRequested { get; set; }
            bool TemporarilyRestored { get; set; }
        }

        private readonly Func<bool> _get;
        private readonly Action<bool> _set;
        private readonly IStore _store;

        public RunInBackgroundOverride(Func<bool> get, Action<bool> set, IStore store)
        {
            _get = get;
            _set = set;
            _store = store;
        }

        public bool IsOverridden => _store.Overridden;

        /// <summary>
        /// Call before entering Play mode. Returns whether this turned Run In Background on; false
        /// when it was already on, in which case nothing is recorded.
        /// </summary>
        public bool BeginPlaySession()
        {
            if (_get())
                return false;

            _store.SessionRequested = true;
            Reconcile(playing: true);
            return _get();
        }

        /// <summary>Call when Play mode has ended, or when Unity refused to enter it.</summary>
        public void EndPlaySession()
        {
            _store.SessionRequested = false;
            Reconcile(playing: false);
        }

        /// <summary>
        /// Brings Run In Background in line with whether a client's Play session is running.
        /// </summary>
        public void Reconcile(bool playing)
        {
            if (_store.Overridden && !_get())
            {
                // The override never leaves the value off, so either a save or a build put the
                // project's value back, or the user turned it off themselves.
                if (!_store.TemporarilyRestored)
                {
                    AdoptUserValue();
                    return;
                }

                _set(true);
            }

            _store.TemporarilyRestored = false;

            var desired = playing && _store.SessionRequested;
            if (desired && !_store.Overridden)
            {
                _store.Original = _get();
                _store.Overridden = true;
                _set(true);
            }
            else if (!desired && _store.Overridden)
            {
                _set(_store.Original);
                _store.Overridden = false;
            }
        }

        /// <summary>
        /// Puts the project's value back for a save or a build. The next <see cref="Reconcile"/>
        /// re-applies the override. Returns whether anything changed.
        /// </summary>
        public bool RestoreProjectValue()
        {
            if (!_store.Overridden || _store.TemporarilyRestored)
                return false;

            _set(_store.Original);
            _store.TemporarilyRestored = true;
            return true;
        }

        private void AdoptUserValue()
        {
            _store.Overridden = false;
            _store.Original = _get();
            _store.SessionRequested = false;
            _store.TemporarilyRestored = false;
        }
    }

    /// <summary>The Editor's override, recorded in SessionState so it survives a domain reload.</summary>
    [InitializeOnLoad]
    internal static class EditorRunInBackground
    {
        private sealed class SessionStore : RunInBackgroundOverride.IStore
        {
            private const string Prefix = "UniCli.RunInBackground.";

            public bool Overridden
            {
                get => SessionState.GetBool(Prefix + "Overridden", false);
                set => SessionState.SetBool(Prefix + "Overridden", value);
            }

            public bool Original
            {
                get => SessionState.GetBool(Prefix + "Original", false);
                set => SessionState.SetBool(Prefix + "Original", value);
            }

            public bool SessionRequested
            {
                get => SessionState.GetBool(Prefix + "SessionRequested", false);
                set => SessionState.SetBool(Prefix + "SessionRequested", value);
            }

            public bool TemporarilyRestored
            {
                get => SessionState.GetBool(Prefix + "TemporarilyRestored", false);
                set => SessionState.SetBool(Prefix + "TemporarilyRestored", value);
            }
        }

        public static RunInBackgroundOverride Override { get; } = new(
            () => Application.runInBackground,
            value => Application.runInBackground = value,
            new SessionStore());

        static EditorRunInBackground()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            RunOnNextUpdate(ReconcileOnLoad);
        }

        /// <summary>
        /// Call on the main thread right before EditorApplication.EnterPlaymode. Returns whether
        /// Run In Background was turned on for the session.
        /// </summary>
        public static bool BeginPlaySession()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return false;

            var changed = Override.BeginPlaySession();
            if (changed)
            {
                // Unity may still refuse to enter Play mode, and then no exit event restores the value.
                RunOnNextUpdate(EndIfPlayModeRefused);
            }

            return changed;
        }

        /// <summary>Puts the project's value back for a save or a build, then re-applies the override.</summary>
        public static void RestoreProjectValueUntilNextUpdate()
        {
            if (Override.RestoreProjectValue())
                RunOnNextUpdate(() => Override.Reconcile(EditorApplication.isPlayingOrWillChangePlaymode));
        }

        private static void ReconcileOnLoad()
        {
            var playing = EditorApplication.isPlayingOrWillChangePlaymode;
            if (!playing)
                Override.EndPlaySession();
            else
                Override.Reconcile(playing: true);
        }

        private static void EndIfPlayModeRefused()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                Override.EndPlaySession();
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
                Override.Reconcile(playing: true);
            else if (state == PlayModeStateChange.EnteredEditMode)
                Override.EndPlaySession();
        }

        // EditorApplication.delayCall is held while the Editor is unfocused, so use update instead.
        private static void RunOnNextUpdate(Action action)
        {
            void Once()
            {
                EditorApplication.update -= Once;
                action();
            }

            EditorApplication.update += Once;
        }
    }

    internal sealed class RunInBackgroundSaveGuard : UnityEditor.AssetModificationProcessor
    {
        private const string ProjectSettingsAssetPath = "ProjectSettings/ProjectSettings.asset";

        private static string[] OnWillSaveAssets(string[] paths)
        {
            if (Array.Exists(paths, p => string.Equals(p, ProjectSettingsAssetPath, StringComparison.OrdinalIgnoreCase)))
                EditorRunInBackground.RestoreProjectValueUntilNextUpdate();

            return paths;
        }
    }

    internal sealed class RunInBackgroundBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => int.MinValue;

        // The override is re-applied on the next editor update, after the build has read the value.
        public void OnPreprocessBuild(BuildReport report) => EditorRunInBackground.RestoreProjectValueUntilNextUpdate();
    }
}
