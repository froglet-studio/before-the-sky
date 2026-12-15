using System.Collections.Immutable;
using System.Diagnostics;
using System.Xml.Linq;
using Koto.Runtime;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace Koto.Editor.Scripts;

/// <summary>One compiler message.</summary>
/// <param name="Severity"><c>error</c> or <c>warning</c>.</param>
/// <param name="Id">The compiler's id (CS0103...).</param>
/// <param name="File">The file, relative to the scripts folder, or empty.</param>
/// <param name="Line">1-based, or 0.</param>
/// <param name="Column">1-based, or 0.</param>
/// <param name="Message">What it says.</param>
public sealed record ScriptDiagnostic(string Severity, string Id, string File, int Line, int Column, string Message)
{
    /// <inheritdoc/>
    public override string ToString() => $"{File}({Line},{Column}): {Severity} {Id}: {Message}";
}

/// <summary>What a compile of the game's scripts gave.</summary>
/// <param name="Image">The assembly, or null when it failed.</param>
/// <param name="Pdb">Its debug symbols, or null.</param>
/// <param name="Diagnostics">Errors and warnings.</param>
/// <param name="ModuleType">The module named by <see cref="KotoGameModuleAttribute"/> (fully qualified, <c>global::</c>), or null.</param>
/// <param name="Files">How many source files.</param>
/// <param name="Took">How long it took.</param>
public sealed record ScriptBuild(byte[]? Image, byte[]? Pdb, IReadOnlyList<ScriptDiagnostic> Diagnostics, string? ModuleType, int Files, TimeSpan Took)
{
    /// <summary>Whether it compiled.</summary>
    public bool Ok => Image is not null;

    /// <summary>The errors.</summary>
    public IEnumerable<ScriptDiagnostic> Errors => Diagnostics.Where(static d => d.Severity == "error");
}

/// <summary>
/// Compiles a game's scripts with Roslyn, in the editor's process, the way <c>dotnet build</c> would: every <c>.cs</c>
/// under the scripts project's folder (bin and obj left out), C# 14, nullable on, the SDK's implicit usings, against
/// the .NET base library and the engine assemblies a game may use (Koto.Math, Koto.Sim, Koto.Physics, Koto.Core, Koto.Runtime).
/// </summary>
public static class ScriptCompiler
{
    private static readonly string ImplicitUsings = """
        global using global::System;
        global using global::System.Collections.Generic;
        global using global::System.IO;
        global using global::System.Linq;
        global using global::System.Net.Http;
        global using global::System.Threading;
        global using global::System.Threading.Tasks;
        """;

    private static ImmutableArray<MetadataReference>? references;

    /// <summary>The assemblies scripts compile against: the base library and the runtime's engine assemblies.</summary>
    public static ImmutableArray<MetadataReference> References => references ??= MakeReferences();

    /// <summary>The script source files under a folder, sorted, with bin and obj left out.</summary>
    /// <param name="folder">The scripts folder.</param>
    public static IReadOnlyList<string> Sources(string folder) =>
        [.. Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Skipped(Path.GetRelativePath(folder, f)))
            .Order(StringComparer.Ordinal)];

    /// <summary>The assembly name a scripts project builds (its AssemblyName, or the file's name).</summary>
    /// <param name="csproj">The project file.</param>
    public static string AssemblyName(string csproj)
    {
        try
        {
            string? name = XDocument.Load(csproj).Descendants("AssemblyName").FirstOrDefault()?.Value;
            return string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(csproj) : name.Trim();
        }
        catch (System.Xml.XmlException)
        {
            return Path.GetFileNameWithoutExtension(csproj);
        }
    }

    /// <summary>Compile the scripts in a folder.</summary>
    /// <param name="folder">The scripts folder.</param>
    /// <param name="assemblyName">The assembly's name.</param>
    public static ScriptBuild Compile(string folder, string assemblyName)
    {
        var clock = Stopwatch.StartNew();
        var parse = new CSharpParseOptions(LanguageVersion.CSharp14, DocumentationMode.None);
        List<SyntaxTree> trees = [CSharpSyntaxTree.ParseText(ImplicitUsings, parse, path: "ImplicitUsings.g.cs", encoding: System.Text.Encoding.UTF8)];
        IReadOnlyList<string> files = Sources(folder);
        foreach (string f in files)
        {
            trees.Add(CSharpSyntaxTree.ParseText(File.ReadAllText(f), parse, path: f, encoding: System.Text.Encoding.UTF8));
        }

        var options = new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release,
            allowUnsafe: true,
            nullableContextOptions: NullableContextOptions.Enable,
            deterministic: true,
            concurrentBuild: true);
        var compilation = CSharpCompilation.Create(assemblyName, trees, References, options);
        using var image = new MemoryStream();
        using var pdb = new MemoryStream();
        EmitResult r = compilation.Emit(image, pdb, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
        var diags = r.Diagnostics
            .Where(static d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
            .OrderBy(static d => d.Severity == DiagnosticSeverity.Error ? 0 : 1)
            .Select(d =>
            {
                FileLinePositionSpan span = d.Location.GetLineSpan();
                string file = span.Path is { Length: > 0 } p && Path.IsPathRooted(p) ? Path.GetRelativePath(folder, p).Replace('\\', '/') : span.Path ?? "";
                return new ScriptDiagnostic(d.Severity == DiagnosticSeverity.Error ? "error" : "warning", d.Id, file,
                    span.IsValid ? span.StartLinePosition.Line + 1 : 0, span.IsValid ? span.StartLinePosition.Character + 1 : 0, d.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
            })
            .ToList();
        if (!r.Success)
        {
            return new ScriptBuild(null, null, diags, null, files.Count, clock.Elapsed);
        }

        string? module = compilation.Assembly.GetAttributes()
            .FirstOrDefault(static a => a.AttributeClass?.ToDisplayString() == typeof(KotoGameModuleAttribute).FullName)
            ?.ConstructorArguments.FirstOrDefault().Value is INamedTypeSymbol t ? t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) : null;
        return new ScriptBuild(image.ToArray(), pdb.ToArray(), diags, module, files.Count, clock.Elapsed);
    }

    private static bool Skipped(string relative)
    {
        string first = relative.Replace('\\', '/').Split('/')[0];
        return first is "bin" or "obj";
    }

    private static ImmutableArray<MetadataReference> MakeReferences()
    {
        // the base library: the shared framework's assemblies this editor runs on
        string framework = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var paths = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string dll in Directory.EnumerateFiles(framework, "*.dll"))
        {
            string name = Path.GetFileName(dll);
            if ((name.StartsWith("System.", StringComparison.Ordinal) || name is "mscorlib.dll" or "netstandard.dll") && !name.StartsWith("System.Private.", StringComparison.Ordinal))
            {
                paths.Add(dll);
            }
        }

        paths.Add(typeof(object).Assembly.Location); // System.Private.CoreLib: the facades forward to it

        // the engine a game may use (its multiplayer kit included); the editor, GPU and platform layers stay out of reach
        foreach (Type t in (Type[])[typeof(Koto.Math.KMath), typeof(Koto.Sim.SimLayer), typeof(Koto.Physics.PhysicsWorld), typeof(Koto.Core.Ecs.World), typeof(GameRuntime),
            typeof(Koto.Net.NetConfig), typeof(Koto.NetTest.Bots.BotBrain), typeof(Koto.NetPlay.NetMatch)])
        {
            paths.Add(t.Assembly.Location);
        }

        return [.. paths.Where(IsManaged).Select(static p => (MetadataReference)MetadataReference.CreateFromFile(p))];
    }

    private static bool IsManaged(string path)
    {
        try
        {
            using var s = File.OpenRead(path);
            using var pe = new System.Reflection.PortableExecutable.PEReader(s);
            return pe.HasMetadata;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }
}
