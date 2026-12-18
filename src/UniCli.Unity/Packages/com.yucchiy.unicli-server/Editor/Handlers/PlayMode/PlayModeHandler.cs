using System;
using System.Threading;
using System.Threading.Tasks;
using UniCli.Protocol;
using UniCli.Server.Editor.Background;
using UnityEditor;
using UnityEngine;

namespace UniCli.Server.Editor.Handlers
{
    public sealed class PlayModeEnterHandler : CommandHandler<PlayModeEnterRequest, PlayModeEnterResponse>
    {
        private readonly EditorStateGuard _guard;

        public PlayModeEnterHandler(EditorStateGuard guard)
        {
            _guard = guard;
        }

        public override string CommandName => "PlayMode.Enter";
        public override string Description => "Enter play mode in Unity Editor. runInBackground (default true) turns Application.runInBackground on until play mode exits, so the game keeps running while the Editor is unfocused; the project's value is restored afterwards and never saved or built";

        protected override ValueTask<PlayModeEnterResponse> ExecuteAsync(PlayModeEnterRequest request, CancellationToken cancellationToken)
        {
            using var scope = _guard.BeginScope(CommandName, GuardCondition.NotCompiling);
            if (EditorUtility.scriptCompilationFailed)
                throw new CommandFailedException("Script compilation errors detected - fix them before entering play mode", new PlayModeEnterResponse());

            var overridden = request.runInBackground && EditorRunInBackground.BeginPlaySession();
            EditorApplication.EnterPlaymode();
            return new ValueTask<PlayModeEnterResponse>(new PlayModeEnterResponse
            {
                runInBackground = Application.runInBackground,
                runInBackgroundOverridden = overridden
            });
        }
    }

    [Serializable]
    public class PlayModeEnterRequest
    {
        public bool runInBackground = true;
    }

    [Serializable]
    public class PlayModeEnterResponse
    {
        public bool runInBackground;
        public bool runInBackgroundOverridden;
    }

    public sealed class PlayModeExitHandler : CommandHandler<Unit, Unit>
    {
        public override string CommandName => "PlayMode.Exit";
        public override string Description => "Exit play mode in Unity Editor";

        protected override ValueTask<Unit> ExecuteAsync(Unit request, CancellationToken cancellationToken)
        {
            EditorApplication.ExitPlaymode();
            return new ValueTask<Unit>(Unit.Value);
        }
    }

    public sealed class PlayModePauseHandler : CommandHandler<Unit, Unit>
    {
        public override string CommandName => "PlayMode.Pause";
        public override string Description => "Toggle pause state in play mode";

        protected override ValueTask<Unit> ExecuteAsync(Unit request, CancellationToken cancellationToken)
        {
            EditorApplication.isPaused = !EditorApplication.isPaused;
            return new ValueTask<Unit>(Unit.Value);
        }
    }

    public sealed class PlayModeStepHandler : CommandHandler<Unit, Unit>
    {
        public override string CommandName => "PlayMode.Step";
        public override string Description => "Advance one frame in play mode";

        protected override ValueTask<Unit> ExecuteAsync(Unit request, CancellationToken cancellationToken)
        {
            EditorApplication.Step();
            return new ValueTask<Unit>(Unit.Value);
        }
    }

    public sealed class PlayModeStatusHandler : CommandHandler<Unit, PlayModeStatusResponse>
    {
        public override string CommandName => "PlayMode.Status";
        public override string Description => "Get the current play mode state";

        protected override bool TryWriteFormatted(PlayModeStatusResponse response, bool success, IFormatWriter writer)
        {
            if (!success) return false;

            writer.WriteLine($"isPlaying: {response.isPlaying}");
            writer.WriteLine($"isPaused: {response.isPaused}");
            writer.WriteLine($"isCompiling: {response.isCompiling}");
            return true;
        }

        protected override ValueTask<PlayModeStatusResponse> ExecuteAsync(Unit request, CancellationToken cancellationToken)
        {
            return new ValueTask<PlayModeStatusResponse>(new PlayModeStatusResponse
            {
                isPlaying = EditorApplication.isPlaying,
                isPaused = EditorApplication.isPaused,
                isCompiling = EditorApplication.isCompiling,
            });
        }
    }

    [System.Serializable]
    public class PlayModeStatusResponse
    {
        public bool isPlaying;
        public bool isPaused;
        public bool isCompiling;
    }
}
