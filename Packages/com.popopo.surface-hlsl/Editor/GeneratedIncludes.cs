using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SurfaceHlsl.Editor
{
    internal static class GeneratedIncludes
    {
        public const string Package = "com.popopo.surface-hlsl";

        private const string Root = "Library/" + Package;

        public const string Dependency = "SurfaceHlsl/GeneratedIncludes";

        public const string Banner = "// GENERATED — do not edit; safe to delete, it comes back on the next import.\n";

        public static string Version(string package) =>
            UnityEditor.PackageManager.PackageInfo.FindForPackageName(package)?.version ?? "unknown";

        public static string VersionKey =>
            Version(Package) + "_" +
            Version(ShaderPassTemplate.ShaderGraphPackage) + "_" +
            Version(ShaderPassTemplate.UniversalPackage);

        public static string Directory => Path.Combine(
            System.IO.Directory.GetParent(Application.dataPath)!.FullName,
            (Root + "/" + VersionKey).Replace('/', Path.DirectorySeparatorChar));

        public static bool Emptied() =>
            !System.IO.Directory.Exists(Directory) ||
            System.IO.Directory.GetFiles(Directory, "*.hlsl").Length == 0;

        private static string Materialize(string name, Func<string> produce)
        {
            var safe = Sanitize(name);
            var absolute = System.IO.Path.Combine(Directory, safe + ".hlsl");

            var included = absolute.Replace('\\', '/');

            try
            {
                if (!File.Exists(absolute))
                {
                    System.IO.Directory.CreateDirectory(Directory);
                    File.WriteAllText(absolute, Header(name) + produce());
                }
            }
            catch (Exception e)
            {
                throw new InvalidOperationException(
                    $"could not write the generated include {absolute} ({e.Message}); a shader cannot be " +
                    "built without it", e);
            }

            return included;
        }

        public static string Include(string name, Func<string> produce) =>
            "#include \"" + Materialize(name, produce) + "\"";

        public static string IncludeWithPragmas(string name, Func<string> produce) =>
            "#include_with_pragmas \"" + Materialize(name, produce) + "\"";

        private static string Sanitize(string name) =>
            new(name.Select(c => char.IsLetterOrDigit(c) || c == '.' || c == '_' ? c : '-').ToArray());

        private static string Header(string name) =>
            Banner +
            $"// SurfaceHLSL {Version(Package)} wrote {name} from the URP " +
            $"{Version(ShaderPassTemplate.UniversalPackage)} / Shader Graph " +
            $"{Version(ShaderPassTemplate.ShaderGraphPackage)} installed here.\n\n";
    }

    [InitializeOnLoad]
    internal static class GeneratedIncludesGuard
    {
        static GeneratedIncludesGuard()
        {
            AssetDatabase.RegisterCustomDependency(
                GeneratedIncludes.Dependency, Hash128.Compute(GeneratedIncludes.VersionKey));

            if (GeneratedIncludes.Emptied()) EditorApplication.delayCall += Rewrite;
        }

        private static void Rewrite()
        {
            if (!GeneratedIncludes.Emptied()) return;

            var paths = AssetDatabase.GetAllAssetPaths()
                .Where(p => p.EndsWith(".surfacehlsl", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (paths.Length == 0) return;

            Debug.Log(
                $"[SurfaceHLSL] The generated includes are missing, so {paths.Length} shader(s) are " +
                "being re-imported to write them again.");

            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (var path in paths) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }
    }
}
