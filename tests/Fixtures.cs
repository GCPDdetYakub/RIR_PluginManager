using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace RIR_PluginManager.Tests
{
    /// Тестовые плагины и объекты создаются кодом: чужих файлов в репозитории нет.
    static class Fixtures
    {
        /// Минимальный Grasshopper: только то, по чему надстройка узнаёт компоненты и сведения о плагине.
        const string GrasshopperSource = @"
namespace Grasshopper
{
    public static class Instances { public static object DocumentEditor { get; set; } }
}
namespace Grasshopper.Kernel
{
    public abstract class GH_AssemblyInfo { public virtual string Name => """"; public virtual string Version => """"; }
    public abstract class GH_Component { protected GH_Component(string name, string nickname, string description, string category, string subCategory) { } }
    public enum GH_ParamAccess { item, list, tree }
    public abstract class GH_Param<T> { protected GH_Param(string name, string nickname, string description, string category, string subCategory, GH_ParamAccess access) { } }
}";

        static MetadataReference _grasshopper;
        static List<MetadataReference> _system;

        static IEnumerable<MetadataReference> SystemReferences()
        {
            if (_system != null) return _system;
#if NETFRAMEWORK
            var files = new[] { typeof(object), typeof(Uri), typeof(Enumerable) }.Select(t => t.Assembly.Location);
#else
            var files = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
                .Where(f => Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(f))) == "Microsoft.NETCore.App");
#endif
            return _system = files.Select(f => (MetadataReference)MetadataReference.CreateFromFile(f)).ToList();
        }

        /// Собрать сборку. tfm — значение TargetFrameworkAttribute; signed — со строгим именем (открытый ключ).
        public static byte[] Compile(string assemblyName, string source, string version = "1.0.0.0", bool signed = false,
                                     bool grasshopper = true, string tfm = ".NETFramework,Version=v4.8",
                                     string keyFile = null, IEnumerable<byte[]> references = null)
        {
            var refs = SystemReferences().ToList();
            if (grasshopper)
                refs.Add(_grasshopper ??= MetadataReference.CreateFromImage(Compile("Grasshopper", GrasshopperSource, "8.36.0.0", grasshopper: false)));
            if (references != null) refs.AddRange(references.Select(r => MetadataReference.CreateFromImage(r)));
            var head = $"[assembly: System.Reflection.AssemblyVersion(\"{version}\")]\n" +
                       $"[assembly: System.Runtime.Versioning.TargetFramework(\"{tfm}\")]\n";
            var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release);
            if (signed)      // годится любой открытый ключ: сборка не загружается, читаются только метаданные
                options = options.WithPublicSign(true).WithCryptoPublicKey(typeof(CSharpCompilation).Assembly.GetName().GetPublicKey().ToImmutableArray());
            if (keyFile != null)        // настоящая подпись: такие сборки разных версий уживаются в одном процессе
                options = options.WithStrongNameProvider(new DesktopStrongNameProvider()).WithCryptoKeyFile(keyFile);
            var compilation = CSharpCompilation.Create(assemblyName,
                new[] { CSharpSyntaxTree.ParseText(head), CSharpSyntaxTree.ParseText(source) }, refs, options);
            using (var ms = new MemoryStream())
            {
                var result = compilation.Emit(ms);
                if (!result.Success)
                    throw new InvalidOperationException(assemblyName + ": " + string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
                return ms.ToArray();
            }
        }

        public static void Assembly(string path, string assemblyName, string source, string version = "1.0.0.0", bool signed = false, bool grasshopper = true)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Compile(assemblyName, source, version, signed, grasshopper));
        }

        public static string GrasshopperDll()
        {
            var path = Path.Combine(Sandbox.Host, "Grasshopper.dll");
            Assembly(path, "Grasshopper", GrasshopperSource, "8.36.0.0", grasshopper: false);
            return path;
        }

        /// Плагин с одним компонентом на вкладке tab (литерал в вызове базового конструктора).
        public static void Plugin(string path, string assemblyName, string tab, string version = "1.0.0.0") =>
            Assembly(path, assemblyName, Component(tab), version);

        public static string Component(string tab) =>
            $"public class C : Grasshopper.Kernel.GH_Component {{ public C() : base(\"Name\", \"Nick\", \"Description\", \"{tab}\", \"Sub\") {{ }} }}";

        /// .ghuser с вкладкой: raw deflate, строение — docs\TESTING.md.
        public static void GhUser(string path, string tab)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var name = Encoding.UTF8.GetBytes(tab);
            var data = new List<byte> { 0x0A };
            data.AddRange(Encoding.ASCII.GetBytes("UserObject"));
            data.AddRange(new byte[40]);
            data.Add(0x08);
            data.AddRange(Encoding.ASCII.GetBytes("Category"));
            data.AddRange(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x0A, 0, 0, 0, (byte)name.Length });
            data.AddRange(name);
            data.AddRange(new byte[100]);
            using (var fs = File.Create(path))
            using (var deflate = new DeflateStream(fs, CompressionMode.Compress))
                deflate.Write(data.ToArray(), 0, data.Count);
        }
    }
}
