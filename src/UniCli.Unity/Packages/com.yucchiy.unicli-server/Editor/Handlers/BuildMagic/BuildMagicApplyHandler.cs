using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BuildMagicEditor;

namespace UniCli.Server.Editor.Handlers.BuildMagic
{
    [Module("BuildMagic")]
    public sealed class BuildMagicApplyHandler : CommandHandler<BuildMagicApplyRequest, BuildMagicApplyResponse>
    {
        public override string CommandName => "BuildMagic.Apply";
        public override string Description => "Apply a BuildMagic build scheme (run PreBuild tasks to configure project settings). Supports overrides in the form KEY=VALUE";

        protected override bool TryWriteFormatted(BuildMagicApplyResponse response, bool success, IFormatWriter writer)
        {
            writer.WriteLine(success
                ? $"Applied scheme '{response.name}' ({response.appliedTaskCount} task(s))"
                : $"Failed to apply scheme '{response.name}'");
            return true;
        }

        protected override ValueTask<BuildMagicApplyResponse> ExecuteAsync(BuildMagicApplyRequest request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(request.name))
                throw new ArgumentException("name is required");

            var allSchemes = BuildSchemeLoader.LoadAll<BuildScheme>().ToList();
            var scheme = allSchemes.FirstOrDefault(s => s.Name == request.name);

            if (scheme == null)
                throw new CommandFailedException(
                    $"Build scheme '{request.name}' not found",
                    new BuildMagicApplyResponse { name = request.name, appliedTaskCount = 0 });

            var bridge = BuildMagicCliBridge.Create(scheme, allSchemes, request.overrides, null, false);
            var preBuildTasks = bridge.CreatePreBuildTasks();
            BuildMagicEditor.BuildPipeline.PreBuild(preBuildTasks);

            return new ValueTask<BuildMagicApplyResponse>(new BuildMagicApplyResponse
            {
                name = scheme.Name,
                appliedTaskCount = preBuildTasks.Count,
            });
        }
    }

    [Serializable]
    public class BuildMagicApplyRequest
    {
        public string name;
        // Same form as BuildMagicCLI's "-override KEY=VALUE".
        public string[] overrides;
    }

    [Serializable]
    public class BuildMagicApplyResponse
    {
        public string name;
        public int appliedTaskCount;
    }
}
