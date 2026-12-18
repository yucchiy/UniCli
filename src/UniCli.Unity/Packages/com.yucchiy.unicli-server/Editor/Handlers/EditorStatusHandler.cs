using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UniCli.Protocol;
using UniCli.Server.Editor.Background;
using UniCli.Server.Editor.Dialogs;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UniCli.Server.Editor.Handlers
{
    public sealed class EditorStatusHandler : CommandHandler<Unit, EditorStatusResponse>
    {
        public override string CommandName => "Editor.Status";
        public override string Description => "Get Unity Editor status via EditorApplication, EditorSceneManager, SceneManager, and PrefabStageUtility";

        protected override bool TryWriteFormatted(EditorStatusResponse response, bool success, IFormatWriter writer)
        {
            if (!success)
                return false;

            WriteText(response, writer);
            return true;
        }

        internal static void WriteText(EditorStatusResponse response, IFormatWriter writer)
        {
            if (response.openDialogs is { Length: > 0 })
            {
                writer.WriteLine("Blocked by modal dialog (status captured when it opened):");
                foreach (var dialog in response.openDialogs)
                    writer.WriteLine($"  {ModalDialogTracker.Describe(dialog)}");
            }

            writer.WriteLine($"Playing: {response.isPlaying}, Paused: {response.isPaused}, WillChangePlaymode: {response.willChangePlaymode}");
            writer.WriteLine($"Compiling: {response.isCompiling}, Updating: {response.isUpdating}");
            writer.WriteLine($"Dirty scenes: {(response.hasDirtyScenes ? "Yes" : "No")}, Untitled scene: {(response.hasUntitledScene ? "Yes" : "No")}");

            if (response.dirtyScenes != null)
            {
                foreach (var scene in response.dirtyScenes)
                {
                    var path = string.IsNullOrEmpty(scene.path) ? "(untitled)" : scene.path;
                    writer.WriteLine($"  {scene.name} ({path}) buildIndex={scene.buildIndex} rootCount={scene.rootCount}");
                }
            }

            if (response.prefabStageOpen)
                writer.WriteLine($"Prefab stage: {response.prefabStageAssetPath} dirty={response.prefabStageDirty}");
            else
                writer.WriteLine("Prefab stage: closed");

            writer.WriteLine($"Application active: {response.isApplicationActive}, Run in background: {response.runInBackground}");
            writer.WriteLine(response.autoTick
                ? $"Auto-tick: on ({response.autoTickIntervalMs} ms)"
                : "Auto-tick: off");
            writer.WriteLine(response.automated
                ? "Automated: yes"
                : "Automated: no (launch Unity with -automated so dialogs that support it answer themselves instead of blocking)");
        }

        protected override ValueTask<EditorStatusResponse> ExecuteAsync(Unit request, CancellationToken cancellationToken)
        {
            var response = Capture();
            response.openDialogs = ModalDialogTracker.Shared.GetOpenDialogs();
            return new ValueTask<EditorStatusResponse>(response);
        }

        /// <summary>
        /// Renders the status on the main thread so it can be served while a dialog blocks it.
        /// </summary>
        internal static StatusSnapshot CreateSnapshot(OpenDialogInfo[] openDialogs)
        {
            var response = Capture();
            response.openDialogs = openDialogs;

            var text = new StringBuilder();
            WriteText(response, new StringFormatWriter(text));
            return new StatusSnapshot(JsonUtility.ToJson(response), text.ToString());
        }

        internal static EditorStatusResponse Capture()
        {
            var dirtyScenes = new List<SceneInfo>();
            var hasUntitledScene = false;

            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (string.IsNullOrEmpty(scene.path))
                    hasUntitledScene = true;

                if (!scene.isDirty)
                    continue;

                dirtyScenes.Add(new SceneInfo
                {
                    name = scene.name,
                    path = scene.path,
                    buildIndex = scene.buildIndex,
                    isDirty = scene.isDirty,
                    isLoaded = scene.isLoaded,
                    rootCount = scene.rootCount
                });
            }

            var prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
            var prefabStageOpen = prefabStage != null;

            return new EditorStatusResponse
            {
                isPlaying = EditorApplication.isPlaying,
                isPaused = EditorApplication.isPaused,
                willChangePlaymode = EditorApplication.isPlayingOrWillChangePlaymode,
                isCompiling = EditorApplication.isCompiling,
                isUpdating = EditorApplication.isUpdating,
                hasDirtyScenes = dirtyScenes.Count > 0,
                hasUntitledScene = hasUntitledScene,
                dirtyScenes = dirtyScenes.ToArray(),
                prefabStageOpen = prefabStageOpen,
                prefabStageAssetPath = prefabStageOpen ? prefabStage.assetPath ?? "" : "",
                prefabStageDirty = prefabStageOpen && prefabStage.scene.isDirty,
                isApplicationActive = InternalEditorUtility.isApplicationActive,
                runInBackground = Application.runInBackground,
                autoTick = AutoTick.IsTicking,
                autoTickIntervalMs = AutoTick.IsTicking ? AutoTick.EffectiveIntervalMs : 0,
                automated = !InternalEditorUtility.isHumanControllingUs,
                openDialogs = Array.Empty<OpenDialogInfo>()
            };
        }
    }

    [Serializable]
    public class EditorStatusResponse
    {
        public bool isPlaying;
        public bool isPaused;
        public bool willChangePlaymode;
        public bool isCompiling;
        public bool isUpdating;
        public bool hasDirtyScenes;
        public bool hasUntitledScene;
        public SceneInfo[] dirtyScenes;
        public bool prefabStageOpen;
        public string prefabStageAssetPath;
        public bool prefabStageDirty;
        public bool isApplicationActive;
        public bool runInBackground;
        public bool autoTick;
        public int autoTickIntervalMs;
        public bool automated;
        public OpenDialogInfo[] openDialogs;
    }
}
