using Mono.Cecil;

// Renames the bundled Roslyn assemblies to "UniCli.<name>" so they never collide with another
// copy of Roslyn or with the System.Collections.Immutable / System.Reflection.Metadata that the
// runtime (CoreCLR on Unity 7000) already ships. Namespaces are kept: UniCli's own code never
// names the types that would be ambiguous, and eval compilations do not reference these copies.
// The strong-name key is dropped because the renamed images no longer match their signatures.

if (args.Length != 3)
{
    Console.Error.WriteLine("usage: RoslynRenamer <input-dir> <output-dir> <prefix>");
    return 1;
}

var (inputDir, outputDir, prefix) = (args[0], args[1], args[2]);
Directory.CreateDirectory(outputDir);

var originals = Directory.GetFiles(inputDir, "*.dll")
    .Select(Path.GetFileNameWithoutExtension)
    .OfType<string>()
    .ToHashSet(StringComparer.Ordinal);

var resolver = new RenamingResolver(prefix);
resolver.AddSearchDirectory(inputDir);

// Read every assembly fully before renaming any, so writing one never has to resolve a
// reference by a name that only exists after the rename.
var assemblies = originals.Order(StringComparer.Ordinal)
    .Select(name => AssemblyDefinition.ReadAssembly(
        Path.Combine(inputDir, name + ".dll"),
        new ReaderParameters(ReadingMode.Immediate) { AssemblyResolver = resolver }))
    .ToList();

foreach (var assembly in assemblies)
{
    var name = assembly.Name.Name;
    var renamed = prefix + name;
    resolver.Register(assembly);
    assembly.Name.Name = renamed;
    assembly.Name.PublicKey = Array.Empty<byte>();
    assembly.Name.HasPublicKey = false;
    assembly.MainModule.Name = renamed + ".dll";
    assembly.MainModule.Attributes &= ~ModuleAttributes.StrongNameSigned;

    foreach (var reference in assembly.MainModule.AssemblyReferences.Where(r => originals.Contains(r.Name)))
    {
        reference.Name = prefix + reference.Name;
        reference.PublicKeyToken = Array.Empty<byte>();
    }

    RewriteInternalsVisibleTo(assembly, originals, prefix);
}

foreach (var assembly in assemblies)
{
    assembly.Write(Path.Combine(outputDir, assembly.Name.Name + ".dll"));
    Console.WriteLine(assembly.Name.Name);
}

return 0;

// InternalsVisibleTo grants name friends with their public key, which these unsigned copies no
// longer have. Grants to another bundled assembly are rewritten to its new name without a key
// (CoreCLR enforces them: CSharp overrides internal members of CodeAnalysis); the rest are dropped.
static void RewriteInternalsVisibleTo(AssemblyDefinition assembly, ISet<string> bundled, string prefix)
{
    var grants = assembly.CustomAttributes
        .Where(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.InternalsVisibleToAttribute")
        .ToList();
    foreach (var grant in grants)
    {
        var friend = ((string)grant.ConstructorArguments[0].Value).Split(',')[0].Trim();
        if (bundled.Contains(friend))
            grant.ConstructorArguments[0] = new CustomAttributeArgument(grant.ConstructorArguments[0].Type, prefix + friend);
        else
            assembly.CustomAttributes.Remove(grant);
    }
}

sealed class RenamingResolver(string prefix) : DefaultAssemblyResolver
{
    readonly Dictionary<string, AssemblyDefinition> _renamed = new(StringComparer.Ordinal);

    public void Register(AssemblyDefinition assembly) => _renamed[prefix + assembly.Name.Name] = assembly;

    public override AssemblyDefinition Resolve(AssemblyNameReference name) =>
        _renamed.TryGetValue(name.Name, out var assembly) ? assembly : base.Resolve(name);
}
