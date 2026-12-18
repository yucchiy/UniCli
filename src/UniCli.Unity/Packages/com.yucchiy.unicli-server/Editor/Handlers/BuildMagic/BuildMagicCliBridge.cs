using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BuildMagicEditor;
using UnityEditor;
using UnityEngine;

namespace UniCli.Server.Editor.Handlers.BuildMagic
{
    /// <summary>
    /// Builds BuildMagic tasks the same way BuildMagicCLI does, including "-override KEY=VALUE".
    /// </summary>
    /// <remarks>
    /// BuildMagicCLI reads the process command line and exits the Editor, and the override
    /// resolution it relies on is internal. This class is the only place that reaches those
    /// internals by reflection, so a BuildMagic update that moves them breaks here and nowhere else.
    /// </remarks>
    internal sealed class BuildMagicCliBridge
    {
        private const string CommandlineAssembly = "BuildMagic.Commandline.Editor";
        private const BindingFlags Any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        private readonly Type _cliType;
        private readonly object _context;
        private readonly object _schemeTree;

        private BuildMagicCliBridge(Type cliType, object context, object schemeTree)
        {
            _cliType = cliType;
            _context = context;
            _schemeTree = schemeTree;
        }

        public static BuildMagicCliBridge Create(
            BuildScheme scheme, List<BuildScheme> allSchemes, string[] overrides, string output, bool strict)
        {
            var arguments = BuildArguments(overrides, output, strict);

            return Translate(() =>
            {
                var cliType = RequireType("BuildMagicCLI", CommandlineAssembly);
                var parserType = RequireType("BuildMagicEditor.Commandline.Internal.CommandLineParser", CommandlineAssembly);
                var resolverType = RequireType("BuildMagicEditor.Commandline.Internal.BuildPropertyResolver", CommandlineAssembly);
                var contextType = cliType.GetNestedType("Context", Any) ?? throw Missing("BuildMagicCLI.Context");

                var parser = RequireConstructor(parserType, 1).Invoke(new object[] { arguments });
                var aliases = RequireField(cliType, "OverrideAliases").GetValue(null);
                var overrideProperties = RequireMethod(cliType, "ParseOverrideProperties", 2)
                    .Invoke(null, new[] { parser, aliases });
                var resolver = RequireMethod(resolverType, "CreateDefault", 1)
                    .Invoke(null, new[] { overrideProperties });
                var schemeTree = RequireMethod(SchemeUtilityType(), "EnumerateSchemeTreeFromLeafToRoot", 2)
                    .Invoke(null, new object[] { scheme, allSchemes });

                var context = RequireConstructor(contextType, 6).Invoke(new[]
                {
                    parser, scheme, schemeTree, BuildTaskBuilderProvider.CreateDefault(), resolver, Debug.unityLogger
                });

                return new BuildMagicCliBridge(cliType, context, schemeTree);
            });
        }

        public List<IBuildTask<IPreBuildContext>> CreatePreBuildTasks()
        {
            return Translate(CreateSchemeTasks<IPreBuildContext>);
        }

        /// <summary>
        /// Call before <see cref="CreatePostBuildTasks"/>, as BuildMagicCLI.Build does: an override
        /// is reported as unknown only when no configuration consumed it up to that point.
        /// </summary>
        public BuildPlayerOptions CreateBuildPlayerOptions()
        {
            return Translate(() =>
            {
                var prepareTasks = RequireMethod(_cliType, "CreateInternalPrepareTasks", 1)
                    .Invoke(null, new[] { _context });
                var extensionType = RequireType("BuildMagicEditor.Extensions.BuildTaskExtension", BuildMagicAssemblyName());

                return (BuildPlayerOptions)RequireMethod(extensionType, "GenerateBuildPlayerOptions", 1)
                    .Invoke(null, new[] { prepareTasks });
            });
        }

        public List<IBuildTask<IPostBuildContext>> CreatePostBuildTasks()
        {
            return Translate(CreateSchemeTasks<IPostBuildContext>);
        }

        internal static string[] BuildArguments(string[] overrides, string output, bool strict)
        {
            var arguments = new List<string>();

            foreach (var entry in overrides ?? Array.Empty<string>())
            {
                // BuildMagic's parser drops a value that starts with "-" and only warns about a missing "=".
                if (string.IsNullOrEmpty(entry) || entry.StartsWith("-") || entry.IndexOf('=') <= 0)
                    throw new ArgumentException($"Invalid override '{entry}'. Use the form KEY=VALUE.");

                arguments.Add("-override");
                arguments.Add(entry);
            }

            if (!string.IsNullOrEmpty(output))
            {
                if (output.StartsWith("-"))
                    throw new ArgumentException($"Invalid output '{output}'. It must not start with '-'.");

                arguments.Add("-output");
                arguments.Add(output);
            }

            if (strict)
                arguments.Add("-strict");

            return arguments.ToArray();
        }

        private List<IBuildTask<TContext>> CreateSchemeTasks<TContext>() where TContext : IBuildContext
        {
            var configurations = (IEnumerable<IBuildConfiguration>)RequireMethod(
                    SchemeUtilityType(), "EnumerateComposedConfigurations", 1, generic: true)
                .MakeGenericMethod(typeof(TContext))
                .Invoke(null, new[] { _schemeTree });

            var createBuildTask = RequireMethod(_cliType, "CreateBuildTask", 2);
            var tasks = configurations
                .Select(configuration => createBuildTask.Invoke(null, new[] { configuration, _context }))
                .OfType<IBuildTask<TContext>>()
                .ToList();

            var unresolved = (IEnumerable<IBuildTask>)RequireMethod(_cliType, "GetUnresolvedOverrideProperties", 1)
                .Invoke(null, new[] { _context });
            tasks.AddRange(unresolved.OfType<IBuildTask<TContext>>());

            return tasks;
        }

        private static T Translate<T>(Func<T> action)
        {
            try
            {
                return action();
            }
            catch (Exception e)
            {
                var cause = e;
                while (cause is TargetInvocationException && cause.InnerException != null)
                    cause = cause.InnerException;

                // CommandLineArgumentException and BuildPropertyResolveException report a bad override.
                if (cause.GetType().Namespace == "BuildMagicEditor.Commandline.Error")
                    throw new ArgumentException(FlattenMessages(cause), cause);

                if (ReferenceEquals(cause, e))
                    throw;

                throw new InvalidOperationException(FlattenMessages(cause), cause);
            }
        }

        private static string FlattenMessages(Exception exception)
        {
            var messages = new List<string>();
            for (var e = exception; e != null; e = e.InnerException)
                if (!(e is TargetInvocationException))
                    messages.Add(e.Message);

            return string.Join(" ", messages);
        }

        private static Type SchemeUtilityType()
        {
            return RequireType("BuildMagicEditor.BuildSchemeUtility", BuildMagicAssemblyName());
        }

        private static string BuildMagicAssemblyName()
        {
            return typeof(BuildSchemeLoader).Assembly.GetName().Name;
        }

        private static Type RequireType(string typeName, string assemblyName)
        {
            return Type.GetType($"{typeName}, {assemblyName}") ?? throw Missing($"{typeName} ({assemblyName})");
        }

        private static MethodInfo RequireMethod(Type type, string name, int parameterCount, bool generic = false)
        {
            return type.GetMethods(Any).FirstOrDefault(m =>
                       m.Name == name && m.IsGenericMethodDefinition == generic &&
                       m.GetParameters().Length == parameterCount)
                   ?? throw Missing($"{type.Name}.{name}");
        }

        private static ConstructorInfo RequireConstructor(Type type, int parameterCount)
        {
            return type.GetConstructors(Any).FirstOrDefault(c => c.GetParameters().Length == parameterCount)
                   ?? throw Missing($"{type.Name} constructor");
        }

        private static FieldInfo RequireField(Type type, string name)
        {
            return type.GetField(name, Any) ?? throw Missing($"{type.Name}.{name}");
        }

        private static Exception Missing(string member)
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(BuildSchemeLoader).Assembly);
            var version = package != null ? package.version : "unknown";

            return new NotSupportedException(
                $"BuildMagic {version} is not supported by this UniCli version: '{member}' was not found.");
        }
    }
}
