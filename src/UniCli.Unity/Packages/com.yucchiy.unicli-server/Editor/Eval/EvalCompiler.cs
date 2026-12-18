using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UniCli.Server.Editor.Handlers;
using UnityEngine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace UniCli.Server.Editor.Eval
{
    /// <summary>
    /// Compiles eval source in memory with the bundled Roslyn and loads the result.
    /// </summary>
    /// <remarks>
    /// AssemblyBuilder is unavailable once Unity compiles through MSBuild (Unity 7000), so eval
    /// carries its own compiler. The bundled assemblies are renamed to "UniCli.*" and are left out
    /// of the references, so eval code sees only the editor's own System.Collections.Immutable etc.
    /// </remarks>
    internal static class EvalCompiler
    {
        private const string BundledAssemblyPrefix = "UniCli.Microsoft.CodeAnalysis";
        private const string BundledSystemPrefix = "UniCli.System.";

        private static readonly Dictionary<string, MetadataReference> ReferenceCache =
            new Dictionary<string, MetadataReference>(StringComparer.OrdinalIgnoreCase);

        public static Assembly Compile(string assemblyName, string source)
        {
            var syntaxTree = CSharpSyntaxTree.ParseText(source, path: assemblyName + ".cs", encoding: Encoding.UTF8);
            // Unity's loader (6000.5+) returns the already loaded assembly when the name repeats,
            // which would silently run older code. A unique name per compilation rules that out.
            var compilation = CSharpCompilation.Create(
                $"{assemblyName}_{Guid.NewGuid():N}",
                new[] { syntaxTree },
                CollectReferences(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

            using var peStream = new MemoryStream();
            var result = compilation.Emit(peStream);
            if (!result.Success)
                throw CompileError(result.Diagnostics);

            return LoadFromBytes(peStream.ToArray());
        }

        private static CommandFailedException CompileError(IEnumerable<Diagnostic> diagnostics)
        {
            var errors = new List<string>();
            foreach (var diagnostic in diagnostics)
            {
                if (diagnostic.Severity == DiagnosticSeverity.Error)
                    errors.Add(diagnostic.ToString());
            }

            return new CommandFailedException(
                $"Compilation failed with {errors.Count} error(s)",
                EvalResponse.FromError(string.Join("\n", errors), "CompileError"));
        }

        private static List<MetadataReference> CollectReferences()
        {
            var references = new List<MetadataReference>();
            var seenIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var assembly in GetLoadedAssemblies())
            {
                if (assembly.IsDynamic || IsBundledCompiler(assembly))
                    continue;

                string path;
                try
                {
                    path = GetLoadedAssemblyPath(assembly);
                }
                catch
                {
                    continue;
                }

                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    continue;

                // The same identity loaded from two paths makes Roslyn fail with CS1703.
                if (!seenIdentities.Add(assembly.FullName))
                    continue;

                if (!ReferenceCache.TryGetValue(path, out var reference))
                {
                    try
                    {
                        reference = MetadataReference.CreateFromFile(path);
                    }
                    catch
                    {
                        continue;
                    }

                    ReferenceCache[path] = reference;
                }

                references.Add(reference);
            }

            return references;
        }

        private static bool IsBundledCompiler(Assembly assembly)
        {
            // Not GetName(): on Windows it throws for an assembly loaded from bytes when the working
            // directory is not valid UTF-8 in the ANSI code page, and every eval loads one.
            var name = new AssemblyName(assembly.FullName).Name;
            return name.StartsWith(BundledAssemblyPrefix, StringComparison.Ordinal)
                || name.StartsWith(BundledSystemPrefix, StringComparison.Ordinal);
        }

        private static IReadOnlyList<Assembly> GetLoadedAssemblies()
        {
#if UNITY_6000_5_OR_NEWER
            return UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies();
#else
            return AppDomain.CurrentDomain.GetAssemblies();
#endif
        }

        private static string GetLoadedAssemblyPath(Assembly assembly)
        {
#if UNITY_6000_5_OR_NEWER
            return assembly.GetLoadedAssemblyPath();
#else
            return assembly.Location;
#endif
        }

        private static Assembly LoadFromBytes(byte[] image)
        {
#if UNITY_6000_5_OR_NEWER
            try
            {
                return UnityEngine.Assemblies.CurrentAssemblies.LoadFromBytes(image, null);
            }
#pragma warning disable CS0618, UAC0020 // Mono throws this obsolete type; Assembly.Load is the only other loader.
            catch (ExecutionEngineException e) when (e.Message.StartsWith("String conversion error", StringComparison.Ordinal))
            {
                // Unity's loader calls GetName() on every loaded assembly (see IsBundledCompiler).
                return Assembly.Load(image);
            }
#pragma warning restore CS0618, UAC0020
#else
            return Assembly.Load(image);
#endif
        }
    }
}
