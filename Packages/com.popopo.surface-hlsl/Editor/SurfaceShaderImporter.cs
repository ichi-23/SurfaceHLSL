using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace SurfaceHlsl.Editor
{
    [ScriptedImporter(Version, "surfacehlsl")]
    internal sealed class SurfaceShaderImporter : ScriptedImporter
    {
        private const int Version = 10;

        private const string PackageRoot = "Packages/com.popopo.surface-hlsl";
        private const string IconPath = PackageRoot + "/Editor/Icons/SurfaceShader.png";
        private const string VaryingsInclude =
            "Packages/com.unity.render-pipelines.universal/Editor/ShaderGraph/Includes/Varyings.hlsl";

        private const string PassThroughVertexFunction =
            "VertexDescription VertexDescriptionFunction(VertexDescriptionInputs IN)\n" +
            "{\n" +
            "    VertexDescription description = (VertexDescription)0;\n" +
            "    description.Position = IN.ObjectSpacePosition;\n" +
            "    description.Normal = IN.ObjectSpaceNormal;\n" +
            "    description.Tangent = IN.ObjectSpaceTangent;\n" +
            "    return description;\n" +
            "}";

        private const string CustomInterpolatorStub =
            "Varyings CustomInterpolatorPassThroughFunc(inout Varyings output, VertexDescription input)\n" +
            "{\n" +
            "    return output;\n" +
            "}\n" +
            "#define CUSTOMINTERPOLATOR_VARYPASSTHROUGH_FUNC";

        public override void OnImportAsset(AssetImportContext ctx)
        {
            ctx.DependsOnSourceAsset(IconPath);
            ctx.DependsOnSourceAsset(ShaderPassTemplate.PassTemplateAssetPath);

            ctx.DependsOnCustomDependency(GeneratedIncludes.Dependency);

            try
            {
                var spec = SurfaceShaderSpec.Parse(File.ReadAllText(ctx.assetPath));

                Emit(ctx, spec.ShaderName, BuildShader(spec, ctx.assetPath));
            }
            catch (Exception e)
            {
                var name = (e as SpecException)?.ShaderName
                           ?? "Hidden/SurfaceHLSL/Invalid/" + Path.GetFileNameWithoutExtension(ctx.assetPath);
                ctx.LogImportError($"[SurfaceHLSL] {e.Message}: {ctx.assetPath}");
                Emit(ctx, name, $"Shader \"{name}\" {{ SubShader {{ Pass {{ }} }} " +
                                "FallBack \"Hidden/Universal Render Pipeline/FallbackError\" }", withMaterial: false);
            }
        }

        private static void Emit(AssetImportContext ctx, string name, string shaderText, bool withMaterial = true)
        {
            var shader = ShaderUtil.CreateShaderAsset(ctx, shaderText, false);
            ctx.AddObjectToAsset("MainAsset", shader, AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath));
            ctx.SetMainObject(shader);

            if (!withMaterial) return;
            ctx.AddObjectToAsset("Material", new Material(shader)
            {
                name = Path.GetFileNameWithoutExtension(ctx.assetPath),
                hideFlags = HideFlags.NotEditable,
            });
        }

        internal static string GeneratedShaderText(string assetPath) =>
            BuildShader(SurfaceShaderSpec.Parse(File.ReadAllText(assetPath)), assetPath);

        private static string BuildShader(SurfaceShaderSpec spec, string assetPath)
        {
            var template = ShaderPassTemplate.Create();
            template.BodyDeclaresVertexInputs = spec.CustomVertex;

            var nodeFunctions = spec.WantsNodes
                ? ShaderGraphNodeLibrary.Include(spec.Body, spec.Nodes)
                : "";

            var body = "#include \"" + assetPath + "\"";

            var shader = new StringBuilder();
            shader.Append("Shader \"").Append(spec.ShaderName).Append("\"\n{\n");
            shader.Append(Properties(spec));
            shader.Append(SubShaderTags(spec));

            foreach (var pass in spec.Passes())
            {
                shader.Append('\n')
                    .Append(Indent(ResolvePass(spec, template, pass, nodeFunctions, body)))
                    .Append('\n');
            }

            shader.Append("    }\n");
            shader.Append("    FallBack \"Hidden/Universal Render Pipeline/FallbackError\"\n");
            shader.Append("}\n");

            if (template.UnresolvedTokens.Count > 0)
            {
                throw new InvalidOperationException(
                    $"URP {ShaderPassTemplate.UniversalVersion}'s pass template uses tokens this version of " +
                    $"SurfaceHLSL does not fill: {string.Join(", ", template.UnresolvedTokens.Distinct())}");
            }

            return shader.ToString();
        }

        private static string Properties(SurfaceShaderSpec spec)
        {
            var lines = new List<string>
            {
                "[HideInInspector] _QueueOffset(\"_QueueOffset\", Float) = 0",
                "[HideInInspector] _QueueControl(\"_QueueControl\", Float) = -1",
            };

            if (spec.Model != LightingModel.Skybox)
            {
                lines.AddRange(new[] { "unity_Lightmaps", "unity_LightmapsInd", "unity_ShadowMasks" }
                    .Select(a => $"[HideInInspector][NoScaleOffset]{a}(\"{a}\", 2DArray) = \"\" {{}}"));
            }

            var declared = string.IsNullOrEmpty(spec.Properties) ? "" : spec.Properties + "\n";
            return "    Properties\n    {\n" + declared + "\n" +
                   string.Concat(lines.Select(l => "        " + l + "\n")) + "    }\n";
        }

        private static string SubShaderTags(SurfaceShaderSpec spec)
        {
            var tags = new List<string> { "\"RenderPipeline\" = \"UniversalPipeline\"" };

            if (spec.Model == LightingModel.Skybox)
            {
                tags.Add("\"Queue\" = \"Background\"");
                tags.Add("\"RenderType\" = \"Background\"");
                tags.Add("\"PreviewType\" = \"Skybox\"");
            }
            else
            {
                tags.Add($"\"RenderType\" = \"{(spec.Transparent ? "Transparent" : "Opaque")}\"");
                tags.Add($"\"UniversalMaterialType\" = \"{(spec.Model == LightingModel.Lit ? "Lit" : "Unlit")}\"");
                tags.Add($"\"Queue\" = \"{(spec.Transparent ? "Transparent" : "Geometry")}\"");
            }

            return "    SubShader\n    {\n        Tags\n        {\n" +
                   string.Concat(tags.Select(t => "            " + t + "\n")) + "        }\n";
        }

        private static string ResolvePass(SurfaceShaderSpec spec, ShaderPassTemplate template,
            SurfacePass pass, string nodeFunctions, string body)
        {
            var predicates = spec.PredicatesFor(pass);

            var (structs, interpolators) = ShaderGraphStructs.Generate(predicates);

            var keywords = new List<string>();
            if (pass.Keywords.HasValue) keywords.Add(ShaderGraphIncludes.Keywords(pass.Keywords.Value));
            keywords.AddRange(pass.ExtraKeywordDescriptors.Select(ShaderGraphIncludes.Keyword));

            var defines = new List<string> { "#define SHADERPASS " + pass.ShaderPass };
            defines.AddRange(pass.ExtraDefines);
            if (pass.AppliesForwardDefines) defines.AddRange(spec.ForwardDefines);
            defines.AddRange(spec.EveryPassDefines);

            var vertexStage = spec.CustomVertex
                ? ""
                : ShaderGraphStructs.VertexDescriptionInclude() + "\n\n" + PassThroughVertexFunction;

            var splices = new Dictionary<string, string>
            {
                ["PassName"] = $"Name \"{pass.Name}\"",
                ["LightMode"] = pass.LightMode == null ? "" : $"\"LightMode\" = \"{pass.LightMode}\"",
                ["RenderState"] = string.Join("\n", pass.RenderState),
                ["Debug"] = "",
                ["PassPragmas"] = ShaderGraphIncludes.Pragmas(pass.PragmaCollection),
                ["PassKeywords"] = string.Join("\n", keywords),
                ["GraphKeywords"] = "",
                ["PassInstancing"] = "",
                ["GraphDefines"] = string.Join("\n", defines),
                ["sgci_CustomInterpolatorPreInclude"] = "",
                ["PreGraphIncludes"] = string.Join("\n", pass.PreGraphIncludes.Select(line =>
                    line == SurfaceShaderPasses.CorePregraph
                        ? ShaderGraphIncludes.CorePregraph()
                        : line)),
                ["CustomInterpolatorPrePacking"] = "",
                ["PassStructs"] = structs,
                ["InterpolatorPack"] = interpolators,
                ["GraphProperties"] = "",
                ["GraphIncludes"] = "",
                ["GraphFunctions"] = nodeFunctions,
                ["CustomInterpolatorPreVertex"] = "",
                ["GraphVertex"] = "",
                ["CustomInterpolatorPreSurface"] = "",
                ["GraphPixel"] = body,
                ["PostGraphIncludes"] = string.Join("\n", new[]
                {
                    vertexStage,
                    CustomInterpolatorStub,
                    $"#include \"{VaryingsInclude}\"",
                    $"#include \"{pass.PassInclude}\"",
                }.Where(part => part.Length > 0)),
            };

            return template.Resolve(splices, predicates);
        }

        private static string Indent(string text) =>
            string.Join("\n", text.Split('\n').Select(line => line.Length > 0 ? "        " + line : line));
    }
}
