using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BuildMagicEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace UniCli.Server.Editor.Handlers.BuildMagic
{
    [Module("BuildMagic")]
    public sealed class BuildMagicBuildHandler : CommandHandler<BuildMagicBuildRequest, BuildMagicBuildResponse>
    {
        private const int MaxErrors = 50;

        private readonly EditorStateGuard _guard;

        public BuildMagicBuildHandler(EditorStateGuard guard)
        {
            _guard = guard;
        }

        public override string CommandName => "BuildMagic.Build";
        public override string Description => "Build the player with a BuildMagic build scheme (BuildPlayerOptions from the scheme, then PostBuild tasks). Supports overrides in the form KEY=VALUE";

        protected override bool TryWriteFormatted(BuildMagicBuildResponse response, bool success, IFormatWriter writer)
        {
            writer.WriteLine(success
                ? $"Build succeeded with scheme '{response.name}' for {response.target} → {response.outputPath}"
                : $"Build failed with scheme '{response.name}' ({response.totalErrorCount} errors, {response.totalWarningCount} warnings)");

            if (response.totalBuildTimeSec > 0)
                writer.WriteLine($"  Total time: {response.totalBuildTimeSec:F1}s");

            if (response.errors != null && response.errors.Length > 0)
            {
                writer.WriteLine("  Errors:");
                foreach (var error in response.errors)
                    writer.WriteLine($"    {error}");
            }

            return true;
        }

        protected override ValueTask<BuildMagicBuildResponse> ExecuteAsync(BuildMagicBuildRequest request, CancellationToken cancellationToken)
        {
            using var scope = _guard.BeginScope(CommandName, GuardCondition.NotPlayingOrCompiling);

            if (string.IsNullOrEmpty(request.name))
                throw new ArgumentException("name is required");

            var allSchemes = BuildSchemeLoader.LoadAll<BuildScheme>().ToList();
            var scheme = allSchemes.FirstOrDefault(s => s.Name == request.name);
            if (scheme == null)
                throw new CommandFailedException(
                    $"Build scheme '{request.name}' not found",
                    new BuildMagicBuildResponse { name = request.name });

            var bridge = BuildMagicCliBridge.Create(scheme, allSchemes, request.overrides, request.output, request.strict);
            var buildPlayerOptions = bridge.CreateBuildPlayerOptions();
            var postBuildTasks = bridge.CreatePostBuildTasks();

            // BuildPipeline.Build returns nothing and keeps the report private, so a task picks it up.
            var reportCapture = new ReportCaptureTask();
            var tasks = new List<IBuildTask<IPostBuildContext>>(postBuildTasks) { reportCapture };

            BuildFailedException failure = null;
            try
            {
                BuildMagicEditor.BuildPipeline.Build(buildPlayerOptions, tasks, request.strict);
            }
            catch (BuildFailedException e)
            {
                failure = e;
            }

            var response = MapResponse(scheme.Name, request.strict, postBuildTasks.Count, reportCapture.Report);
            if (failure != null)
                throw new CommandFailedException($"Build failed with scheme '{scheme.Name}': {response.result}", response);

            return new ValueTask<BuildMagicBuildResponse>(response);
        }

        private static BuildMagicBuildResponse MapResponse(string name, bool strict, int postBuildTaskCount, BuildReport report)
        {
            var response = new BuildMagicBuildResponse
            {
                name = name,
                strict = strict,
                postBuildTaskCount = postBuildTaskCount,
            };

            if (report == null)
                return response;

            var errors = report.steps
                .SelectMany(step => step.messages)
                .Where(message => message.type == LogType.Error || message.type == LogType.Exception)
                .Select(message => message.content)
                .ToList();

            response.result = report.summary.result.ToString();
            response.target = report.summary.platform.ToString();
            response.outputPath = report.summary.outputPath;
            response.totalErrorCount = report.summary.totalErrors;
            response.totalWarningCount = report.summary.totalWarnings;
            response.totalBuildTimeSec = report.summary.totalTime.TotalSeconds;
            response.totalSizeBytes = (long)report.summary.totalSize;
            response.errors = errors.Take(MaxErrors).ToArray();
            response.errorsTruncated = errors.Count > MaxErrors;

            return response;
        }

        private sealed class ReportCaptureTask : IBuildTask<IPostBuildContext>
        {
            public BuildReport Report { get; private set; }

            public void Run(IPostBuildContext context)
            {
                Report = context.BuildReport;
            }

            public void Run(IBuildContext context)
            {
                Run((IPostBuildContext)context);
            }
        }
    }

    [Serializable]
    public class BuildMagicBuildRequest
    {
        public string name;
        // Same as BuildMagicCLI's "-output": the location path of the built player.
        public string output;
        // Same form as BuildMagicCLI's "-override KEY=VALUE".
        public string[] overrides;
        // Same as BuildMagicCLI's "-strict": a succeeded build that logged errors fails.
        public bool strict;
    }

    [Serializable]
    public class BuildMagicBuildResponse
    {
        public string name = "";
        public string result = "";
        public string target = "";
        public string outputPath = "";
        public bool strict;
        public int postBuildTaskCount;
        public int totalErrorCount;
        public int totalWarningCount;
        public double totalBuildTimeSec;
        public long totalSizeBytes;
        public string[] errors = Array.Empty<string>();
        public bool errorsTruncated;
    }
}
