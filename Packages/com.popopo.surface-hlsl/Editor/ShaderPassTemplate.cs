using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor.PackageManager;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace SurfaceHlsl.Editor
{
    internal sealed class ShaderPassTemplate
    {
        public const string UniversalPackage = "com.unity.render-pipelines.universal";
        public const string ShaderGraphPackage = "com.unity.shadergraph";

        public const string PassTemplateAssetPath =
            "Packages/" + UniversalPackage + "/Editor/ShaderGraph/Templates/ShaderPass.template";

        private const string UniversalTemplateDir = "Editor/ShaderGraph/Templates";
        private const string ShaderGraphTemplateDir = "Editor/Generation/Templates";

        private const string SharedCodeInclude = "SharedCode.template.hlsl";

        private const string VertexInputsInclude = "BuildVertexDescriptionInputs.template.hlsl";

        public bool BodyDeclaresVertexInputs { get; set; }

        private readonly List<string> _searchDirectories = new();

        public List<string> UnresolvedTokens { get; } = new();

        private ShaderPassTemplate(string universalRoot, string shaderGraphRoot)
        {
            if (!string.IsNullOrEmpty(universalRoot))
                _searchDirectories.Add(Path.Combine(universalRoot, UniversalTemplateDir));
            if (!string.IsNullOrEmpty(shaderGraphRoot))
                _searchDirectories.Add(Path.Combine(shaderGraphRoot, ShaderGraphTemplateDir));
        }

        public static ShaderPassTemplate Create()
        {
            var template = new ShaderPassTemplate(Root(UniversalPackage), Root(ShaderGraphPackage));
            if (template.Find("ShaderPass.template") == null)
            {
                throw new InvalidOperationException(
                    $"{PassTemplateAssetPath} not found — this URP version may lay its templates out differently");
            }

            return template;
        }

        private static string Root(string package) =>
            PackageInfo.FindForPackageName(package)?.resolvedPath
            ?? throw new InvalidOperationException($"package {package} is not installed");

        public static string UniversalVersion => PackageInfo.FindForPackageName(UniversalPackage)?.version ?? "unknown";

        public string Resolve(IReadOnlyDictionary<string, string> splices, ISet<string> predicates)
        {
            var path = Find("ShaderPass.template");
            return Evaluate(ReadTemplate(path), splices, predicates, Path.GetFileName(path));
        }

        private static string ReadTemplate(string path) => File.ReadAllText(path);

        private string Find(string fileName)
        {
            foreach (var directory in _searchDirectories)
            {
                var candidate = Path.Combine(directory, fileName);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        private string Evaluate(string text, IReadOnlyDictionary<string, string> splices, ISet<string> predicates, string origin)
        {
            var output = new StringBuilder();

            using var reader = new StringReader(text);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                var trimmed = line.TrimStart();
                if (!trimmed.StartsWith("$", StringComparison.Ordinal))
                {
                    output.Append(line).Append('\n');
                    continue;
                }

                var indent = line.Substring(0, line.Length - trimmed.Length);

                var colon = IndexOfPredicateColon(trimmed);
                if (colon > 0)
                {
                    var predicate = trimmed.Substring(1, colon - 1).Trim();
                    if (!predicates.Contains(predicate)) continue;
                    trimmed = trimmed.Substring(colon + 1).TrimStart(' ', '\t');
                    if (trimmed.Length == 0) continue;
                    if (!trimmed.StartsWith("$", StringComparison.Ordinal))
                    {
                        output.Append(indent).Append(trimmed).Append('\n');
                        continue;
                    }
                }

                if (TryReadCall(trimmed, "$splice(", ')', out var token))
                {
                    if (!splices.TryGetValue(token, out var replacement))
                    {
                        UnresolvedTokens.Add($"$splice({token}) in {origin}");
                        continue;
                    }
                    AppendIndented(output, replacement, indent);
                    continue;
                }

                if (TryReadCall(trimmed, "$include(", ')', out var includeArg))
                {
                    var fileName = includeArg.Trim('"', '\'', ' ');
                    if (string.Equals(fileName, SharedCodeInclude, StringComparison.OrdinalIgnoreCase)) continue;
                    if (BodyDeclaresVertexInputs &&
                        string.Equals(fileName, VertexInputsInclude, StringComparison.OrdinalIgnoreCase)) continue;

                    var path = Find(fileName);
                    if (path == null)
                    {
                        UnresolvedTokens.Add($"$include(\"{fileName}\") in {origin}");
                        continue;
                    }
                    AppendIndented(output, Evaluate(ReadTemplate(path), splices, predicates, fileName), indent);
                    continue;
                }

                UnresolvedTokens.Add($"{FirstWord(trimmed)} in {origin}");
            }

            return output.ToString().TrimEnd('\n');
        }

        private static int IndexOfPredicateColon(string trimmed)
        {
            var parenthesis = trimmed.IndexOf('(');
            var colon = trimmed.IndexOf(':');
            if (colon < 0) return -1;
            if (parenthesis >= 0 && parenthesis < colon) return -1;
            return colon;
        }

        private static bool TryReadCall(string trimmed, string prefix, char close, out string argument)
        {
            argument = null;
            if (!trimmed.StartsWith(prefix, StringComparison.Ordinal)) return false;
            var end = trimmed.IndexOf(close, prefix.Length);
            if (end < 0) return false;
            argument = trimmed.Substring(prefix.Length, end - prefix.Length);
            return true;
        }

        private static void AppendIndented(StringBuilder output, string text, string indent)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (var part in text.Split('\n'))
            {
                if (part.Length == 0) output.Append('\n');
                else output.Append(indent).Append(part.TrimEnd('\r')).Append('\n');
            }
        }

        private static string FirstWord(string text)
        {
            var end = text.IndexOfAny(new[] { ' ', '\t', ':', '(' });
            return end < 0 ? text : text.Substring(0, end);
        }
    }
}
