using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SurfaceHlsl.Editor
{
    internal enum LightingModel { Lit, Unlit, Skybox }

    internal sealed class SpecException : Exception
    {
        public readonly string ShaderName;

        public SpecException(string shaderName, string message) : base(message) => ShaderName = shaderName;
    }

    internal sealed class SurfaceShaderSpec
    {
        public string ShaderName;
        public string Properties;
        public string Body;

        public LightingModel Model;
        public bool Transparent;
        public bool CustomVertex;
        public bool WantsNodes;
        public List<string> Nodes = new();

        public string Cull;
        public string ForwardBlend;
        public string ForwardZWrite;
        public string NormalField;

        public HashSet<string> FeaturePredicates = new();

        public List<string> EveryPassDefines = new();
        public List<string> ForwardDefines = new();

        private static readonly Dictionary<string, LightingModel> Models = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Lit"] = LightingModel.Lit, ["Unlit"] = LightingModel.Unlit, ["Skybox"] = LightingModel.Skybox,
        };

        private static readonly Dictionary<string, bool> Surfaces = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Opaque"] = false, ["Transparent"] = true,
        };

        private static readonly Dictionary<string, string> ZWrites = new(StringComparer.OrdinalIgnoreCase)
        {
            ["On"] = "ZWrite On", ["Off"] = "ZWrite Off",
        };

        private static readonly Dictionary<string, (string Blend, string Define)> Blends = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Premultiply"] = ("Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha", "#define _ALPHAPREMULTIPLY_ON 1"),
            ["Alpha"] = ("Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha", null),
            ["Additive"] = ("Blend One One, One One", null),
        };

        private static readonly Dictionary<string, string[]> FeatureFields = new(StringComparer.OrdinalIgnoreCase)
        {
            ["VertexColor"] = new[] { "Attributes.color", "Varyings.color" },
            ["FrontFace"] = new[] { "Varyings.cullFace" },
            ["TexCoord1"] = new[] { "Varyings.texCoord1" },
            ["TexCoord2"] = new[] { "Varyings.texCoord2" },
            ["AlphaClip"] = Array.Empty<string>(),
        };

        private static readonly Dictionary<string, string> FeatureDefine = new(StringComparer.OrdinalIgnoreCase)
        {
            ["AlphaClip"] = "#define _ALPHATEST_ON 1",
        };

        private static readonly Dictionary<string, string> Requirements = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Depth"] = "#define REQUIRE_DEPTH_TEXTURE",
            ["Opaque"] = "#define REQUIRE_OPAQUE_TEXTURE",
            ["Normals"] = "#define REQUIRE_NORMAL_TEXTURE",
        };

        private static readonly Dictionary<string, string> Culls = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Back"] = "Back", ["Front"] = "Front", ["Off"] = "Off",
        };

        private static readonly Dictionary<string, string> Normals = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Tangent"] = "NormalDropOffTS", ["World"] = "NormalDropOffWS", ["Object"] = "NormalDropOffOS",
        };

        private sealed class Directives
        {
            public string Lighting = "Lit";
            public string Surface = "Opaque";
            public string Blend = "Premultiply";
            public string Cull = "Back";
            public string Normal = "Tangent";
            public string ZWrite = "";
            public readonly List<string> Features = new();
            public readonly List<string> Requires = new();
        }

        private static readonly string[] DefaultVertexInputs =
        {
            "VertexDescriptionInputs.ObjectSpaceNormal",
            "VertexDescriptionInputs.ObjectSpaceTangent",
            "VertexDescriptionInputs.ObjectSpacePosition",
        };

        public static SurfaceShaderSpec Parse(string source)
        {
            var spec = new SurfaceShaderSpec { Body = source, CustomVertex = DeclaresCustomVertex(source) };
            spec.Resolve(spec.ReadDirectives(source));
            return spec;
        }

        public HashSet<string> PredicatesFor(SurfacePass pass)
        {
            var predicates = new HashSet<string>(pass.Predicates);
            predicates.UnionWith(FeaturePredicates);
            if (NormalField != null) predicates.Add(NormalField);
            if (!CustomVertex) predicates.UnionWith(DefaultVertexInputs);
            return predicates;
        }

        public IEnumerable<SurfacePass> Passes() => Model switch
        {
            LightingModel.Lit => SurfaceShaderPasses.Lit(Cull, ForwardBlend, ForwardZWrite),
            LightingModel.Unlit => SurfaceShaderPasses.Unlit(Cull, ForwardBlend, ForwardZWrite),
            _ => SurfaceShaderPasses.Skybox(),
        };

        private void Resolve(Directives directives)
        {
            if (string.IsNullOrEmpty(ShaderName)) throw new SpecException(null, "no @SHADER directive found");

            Model = Lookup(Models, "@LIGHTING", directives.Lighting);
            Transparent = Lookup(Surfaces, "@SURFACE", directives.Surface);
            Cull = Lookup(Culls, "@CULL", directives.Cull);

            ForwardZWrite = directives.ZWrite.Length == 0
                ? (Transparent ? "ZWrite Off" : "ZWrite On")
                : Lookup(ZWrites, "@ZWRITE", directives.ZWrite);

            ForwardBlend = "Blend One Zero";
            if (Transparent)
            {
                var (blend, define) = Lookup(Blends, "@BLEND", directives.Blend);
                ForwardBlend = blend;
                ForwardDefines.Add("#define _SURFACE_TYPE_TRANSPARENT 1");
                if (define != null) ForwardDefines.Add(define);
            }

            foreach (var feature in directives.Features)
            {
                FeaturePredicates.UnionWith(Lookup(FeatureFields, "@FEATURES", feature));
                if (FeatureDefine.TryGetValue(feature, out var define)) EveryPassDefines.Add(define);
            }

            foreach (var requirement in directives.Requires)
            {
                EveryPassDefines.Add(Lookup(Requirements, "@REQUIRES", requirement));
            }

            NormalField = Model == LightingModel.Lit ? Lookup(Normals, "@NORMAL", directives.Normal) : null;
        }

        private T Lookup<T>(Dictionary<string, T> table, string directive, string value) =>
            table.TryGetValue(value, out var found)
                ? found
                : throw new SpecException(ShaderName,
                    $"unknown {directive} '{value}'; expected one of {string.Join(", ", table.Keys)}");

        private enum Block { None, Description, Properties }

        private Directives ReadDirectives(string source)
        {
            var directives = new Directives();
            var properties = new StringBuilder();
            var block = Block.None;
            var inSpec = false;

            using var reader = new StringReader(source);
            string raw;
            while ((raw = reader.ReadLine()) != null)
            {
                var line = raw.TrimStart();
                if (!inSpec)
                {
                    if (line.StartsWith("/*")) inSpec = true;
                    continue;
                }
                if (line.Contains("*/")) break;

                if (line.StartsWith("@END")) { block = Block.None; continue; }
                if (line.StartsWith("@DESCRIPTION")) { block = Block.Description; continue; }
                if (line.StartsWith("@PROPERTIES")) { block = Block.Properties; continue; }

                if (block == Block.Description) continue;
                if (block == Block.Properties)
                {
                    if (line.Length > 0) properties.Append("        ").Append(line.TrimEnd()).Append('\n');
                    continue;
                }

                if (TryValue(line, "@SHADER", out var value)) ShaderName = value;
                else if (TryValue(line, "@LIGHTING", out value)) directives.Lighting = Or(value, directives.Lighting);
                else if (TryValue(line, "@SURFACE", out value)) directives.Surface = Or(value, directives.Surface);
                else if (TryValue(line, "@BLEND", out value)) directives.Blend = Or(value, directives.Blend);
                else if (TryValue(line, "@ZWRITE", out value)) directives.ZWrite = Or(value, directives.ZWrite);
                else if (TryValue(line, "@CULL", out value)) directives.Cull = Or(value, directives.Cull);
                else if (TryValue(line, "@NORMAL", out value)) directives.Normal = Or(value, directives.Normal);
                else if (TryValue(line, "@FEATURES", out value)) directives.Features.AddRange(Words(value));
                else if (TryValue(line, "@REQUIRES", out value)) directives.Requires.AddRange(Words(value));
                else if (TryValue(line, "@NODES", out value))
                {
                    WantsNodes = true;
                    Nodes.AddRange(Words(value));
                }
            }

            Properties = properties.ToString().TrimEnd('\n');
            return directives;
        }

        private static bool TryValue(string line, string directive, out string value)
        {
            value = null;
            if (!line.StartsWith(directive, StringComparison.Ordinal)) return false;
            value = line.Substring(directive.Length).Trim();
            return true;
        }

        private static string Or(string value, string fallback) => value.Length > 0 ? value : fallback;

        private static string[] Words(string value) =>
            value.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);

        private static bool DeclaresCustomVertex(string source) =>
            source.Split('\n')
                .Select(line => line.Split(new[] { "//" }, StringSplitOptions.None)[0])
                .Any(code => code.Contains("#define") && code.Contains("SURFACEHLSL_CUSTOM_VERTEX"));
    }
}
