using System;
using System.Threading;
using System.Threading.Tasks;
using UniCli.Server.Editor.Background;

namespace UniCli.Server.Editor.Handlers
{
    public sealed class EditorSetAutoTickHandler : CommandHandler<EditorSetAutoTickRequest, EditorSetAutoTickResponse>
    {
        public override string CommandName => "Editor.SetAutoTick";
        public override string Description => "Keep the Editor ticking while unfocused by signalling EditorApplication ticks at a fixed interval (opt-in, kept until the Editor quits). Test runs keep ticking regardless";

        protected override bool TryWriteFormatted(EditorSetAutoTickResponse response, bool success, IFormatWriter writer)
        {
            if (!success)
                return false;

            writer.WriteLine(response.enabled
                ? $"Auto-tick: on ({response.intervalMs} ms)"
                : "Auto-tick: off");
            return true;
        }

        protected override ValueTask<EditorSetAutoTickResponse> ExecuteAsync(EditorSetAutoTickRequest request, CancellationToken cancellationToken)
        {
            if (!AutoTick.IsSupported)
                throw new CommandFailedException("Auto-tick is not supported: EditorApplication.SignalTick was not found in this Unity version", new EditorSetAutoTickResponse());
            if (request.intervalMs < 0)
                throw new ArgumentException("intervalMs must be 0 or greater (0 signals every update)");

            AutoTick.Set(request.enabled, request.intervalMs);
            return new ValueTask<EditorSetAutoTickResponse>(new EditorSetAutoTickResponse
            {
                enabled = AutoTick.IsEnabled,
                intervalMs = AutoTick.IntervalMs
            });
        }
    }

    [Serializable]
    public class EditorSetAutoTickRequest
    {
        public bool enabled = true;
        public int intervalMs = AutoTick.DefaultIntervalMs;
    }

    [Serializable]
    public class EditorSetAutoTickResponse
    {
        public bool enabled;
        public int intervalMs;
    }
}
