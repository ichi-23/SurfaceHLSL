using System.Collections.Generic;

namespace SurfaceHlsl.Editor
{
    internal sealed class SurfacePass
    {
        public string Name;
        public string LightMode;
        public string ShaderPass;
        public string[] RenderState;
        public string PragmaCollection;
        public ShaderGraphIncludes.KeywordSource? Keywords;
        public string[] ExtraKeywordDescriptors = System.Array.Empty<string>();
        public string[] ExtraDefines = System.Array.Empty<string>();
        public string[] Predicates;
        public string[] PreGraphIncludes;
        public string PassInclude;
        public bool AppliesForwardDefines;
    }

    internal static class SurfaceShaderPasses
    {
        private const string Urp = "Packages/com.unity.render-pipelines.universal";
        private const string UrpGraph = Urp + "/Editor/ShaderGraph/Includes";

        public const string CorePregraph = "$CorePregraph";

        private static readonly string[] CommonHead =
        {
            "#include_with_pragmas \"" + Urp + "/ShaderLibrary/DOTS.hlsl\"",
        };

        private static readonly string[] CommonTail =
        {
            CorePregraph,
            "#include \"" + Urp + "/ShaderLibrary/ShaderGraphFunctions.hlsl\"",
            "#include \"" + UrpGraph + "/ShaderPass.hlsl\"",
        };

        private static readonly string[] VertexPredicates =
        {
            "Attributes.positionOS",
            "Attributes.normalOS",
            "Attributes.tangentOS",
            "Varyings.positionCS",
            "VertexDescription.Normal",
            "VertexDescription.Tangent",
            "features.graphVertex",
        };

        private static readonly string[] UnlitPredicates = Join(VertexPredicates, new[]
        {
            "Attributes.uv0",
            "Varyings.positionWS",
            "Varyings.normalWS",
            "Varyings.texCoord0",
        });

        private static readonly string[] LightmapPredicates =
        {
            "Varyings.staticLightmapUV",
            "Varyings.dynamicLightmapUV",
            "Varyings.sh",
            "Varyings.probeOcclusion",
        };

        public static IEnumerable<SurfacePass> Lit(string cull, string forwardBlend, string forwardZWrite)
        {
            var shared = Join(Join(VertexPredicates, LightmapPredicates), new[]
            {
                "Normal",
                "Attributes.uv0",
                "Attributes.uv1",
                "Attributes.uv2",
                "Varyings.positionWS",
                "Varyings.normalWS",
                "Varyings.tangentWS",
                "Varyings.texCoord0",
                "Varyings.fogFactorAndVertexLight",
                "Varyings.shadowCoord",
            });

            yield return new SurfacePass
            {
                Name = "Universal Forward",
                LightMode = "UniversalForward",
                ShaderPass = "SHADERPASS_FORWARD",
                RenderState = new[] { "Cull " + cull, forwardBlend, "ZTest LEqual", forwardZWrite },
                PragmaCollection = "Forward",
                Keywords = ShaderGraphIncludes.KeywordSource.LitForward,
                ExtraDefines = new[] { "#define _FOG_FRAGMENT 1" },
                Predicates = shared,
                PreGraphIncludes = Join(CommonHead, new[]
                {
                    "#include_with_pragmas \"" + Urp + "/ShaderLibrary/RenderingLayers.hlsl\"",
                    "#include_with_pragmas \"" + Urp + "/ShaderLibrary/ProbeVolumeVariants.hlsl\"",
                    CorePregraph,
                    "#include \"" + Urp + "/ShaderLibrary/Shadows.hlsl\"",
                    "#include \"" + Urp + "/ShaderLibrary/ShaderGraphFunctions.hlsl\"",
                    "#include \"" + Urp + "/ShaderLibrary/DBuffer.hlsl\"",
                    "#include \"" + UrpGraph + "/ShaderPass.hlsl\"",
                }),
                PassInclude = UrpGraph + "/PBRForwardPass.hlsl",
                AppliesForwardDefines = true,
            };

            foreach (var pass in ShadowAndDepth(cull, shared)) yield return pass;

            yield return new SurfacePass
            {
                Name = "DepthNormals",
                LightMode = "DepthNormals",
                ShaderPass = "SHADERPASS_DEPTHNORMALS",
                RenderState = new[] { "Cull " + cull, "ZTest LEqual", "ZWrite On" },
                PragmaCollection = "Instanced",
                Predicates = shared,
                PreGraphIncludes = Join(CommonHead, new[]
                {
                    "#include_with_pragmas \"" + Urp + "/ShaderLibrary/RenderingLayers.hlsl\"",
                    CorePregraph,
                    "#include \"" + Urp + "/ShaderLibrary/ShaderGraphFunctions.hlsl\"",
                    "#include \"" + UrpGraph + "/ShaderPass.hlsl\"",
                }),
                PassInclude = UrpGraph + "/DepthNormalsOnlyPass.hlsl",
            };

            yield return new SurfacePass
            {
                Name = "Meta",
                LightMode = "Meta",
                ShaderPass = "SHADERPASS_META",
                RenderState = new[] { "Cull Off" },
                PragmaCollection = "Default",
                ExtraKeywordDescriptors = new[] { "EditorVisualization" },
                Predicates = Join(shared, new[] { "Varyings.texCoord1", "Varyings.texCoord2" }),
                PreGraphIncludes = Join(CommonHead, new[]
                {
                    CorePregraph,
                    "#include \"" + Urp + "/ShaderLibrary/ShaderGraphFunctions.hlsl\"",
                    "#include \"" + Urp + "/ShaderLibrary/MetaInput.hlsl\"",
                    "#include \"" + UrpGraph + "/ShaderPass.hlsl\"",
                }),
                PassInclude = UrpGraph + "/LightingMetaPass.hlsl",
            };
        }

        public static IEnumerable<SurfacePass> Unlit(string cull, string forwardBlend, string forwardZWrite)
        {
            yield return UnlitForward("Universal Forward", "UniversalForward",
                new[] { "Cull " + cull, forwardBlend, "ZTest LEqual", forwardZWrite });

            foreach (var pass in ShadowAndDepth(cull, UnlitPredicates)) yield return pass;

            yield return new SurfacePass
            {
                Name = "DepthNormalsOnly",
                LightMode = "DepthNormalsOnly",
                ShaderPass = "SHADERPASS_DEPTHNORMALSONLY",
                RenderState = new[] { "Cull " + cull, "ZTest LEqual", "ZWrite On" },
                PragmaCollection = "Instanced",
                ExtraKeywordDescriptors = new[] { "GBufferNormalsOct" },
                Predicates = UnlitPredicates,
                PreGraphIncludes = Join(CommonHead, CommonTail),
                PassInclude = UrpGraph + "/DepthNormalsOnlyPass.hlsl",
            };
        }

        private static IEnumerable<SurfacePass> ShadowAndDepth(string cull, string[] predicates)
        {
            yield return new SurfacePass
            {
                Name = "ShadowCaster",
                LightMode = "ShadowCaster",
                ShaderPass = "SHADERPASS_SHADOWCASTER",
                RenderState = new[] { "Cull " + cull, "ZTest LEqual", "ZWrite On", "ColorMask 0" },
                PragmaCollection = "Instanced",
                Keywords = ShaderGraphIncludes.KeywordSource.ShadowCaster,
                Predicates = predicates,
                PreGraphIncludes = Join(CommonHead, CommonTail),
                PassInclude = UrpGraph + "/ShadowCasterPass.hlsl",
            };

            yield return new SurfacePass
            {
                Name = "DepthOnly",
                LightMode = "DepthOnly",
                ShaderPass = "SHADERPASS_DEPTHONLY",
                RenderState = new[] { "Cull " + cull, "ZTest LEqual", "ZWrite On", "ColorMask R" },
                PragmaCollection = "Instanced",
                Predicates = predicates,
                PreGraphIncludes = Join(CommonHead, CommonTail),
                PassInclude = UrpGraph + "/DepthOnlyPass.hlsl",
            };
        }

        public static IEnumerable<SurfacePass> Skybox()
        {
            yield return UnlitForward("Skybox", null, new[] { "Cull Off", "ZWrite Off", "ZTest LEqual" });
        }

        private static SurfacePass UnlitForward(string name, string lightMode, string[] renderState)
        {
            return new SurfacePass
            {
                Name = name,
                LightMode = lightMode,
                ShaderPass = "SHADERPASS_UNLIT",
                RenderState = renderState,
                PragmaCollection = "Forward",
                Keywords = ShaderGraphIncludes.KeywordSource.UnlitForward,
                ExtraDefines = new[] { "#define _FOG_FRAGMENT 1" },
                Predicates = UnlitPredicates,
                PreGraphIncludes = Join(CommonHead, new[]
                {
                    "#include_with_pragmas \"" + Urp + "/ShaderLibrary/RenderingLayers.hlsl\"",
                    CorePregraph,
                    "#include \"" + Urp + "/ShaderLibrary/ShaderGraphFunctions.hlsl\"",
                    "#include \"" + Urp + "/ShaderLibrary/DBuffer.hlsl\"",
                    "#include \"" + UrpGraph + "/ShaderPass.hlsl\"",
                }),
                PassInclude = UrpGraph + "/UnlitPass.hlsl",
                AppliesForwardDefines = true,
            };
        }

        private static string[] Join(string[] a, string[] b)
        {
            var result = new string[a.Length + b.Length];
            a.CopyTo(result, 0);
            b.CopyTo(result, a.Length);
            return result;
        }
    }
}
