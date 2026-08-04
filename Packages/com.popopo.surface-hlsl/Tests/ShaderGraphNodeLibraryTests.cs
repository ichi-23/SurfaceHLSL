using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SurfaceHlsl.Editor;
using UnityEditor;
using UnityEngine;

namespace SurfaceHlsl.Tests
{
    public sealed class ShaderGraphNodeLibraryTests
    {
        [Test]
        public void EveryNodeGeneratesItsFunction()
        {
            var result = ShaderGraphNodeLibrary.Generate();

            Assert.IsEmpty(result.Failed,
                $"{result.Failed.Count} node(s) threw while generating:\n{string.Join("\n", result.Failed)}");

            Assert.Greater(result.NodesGenerated, 50,
                "Far fewer nodes generated than expected — the node discovery is probably broken.");

            Assert.IsNotEmpty(result.Text);
            StringAssert.Contains("Unity_", result.Text);
        }

        [Test]
        public void IncludeReachesAFileHoldingTheCalledFunctionAndItsHelpers()
        {
            const string body = "float n; Unity_SimpleNoise_Deterministic_float(uv, 12.0, n);";

            var include = ShaderGraphNodeLibrary.Include(body, null);

            var path = include.Split('"')[1];
            Assert.IsTrue(File.Exists(path), $"the include points at nothing: {include}");

            var text = File.ReadAllText(path);
            StringAssert.Contains("Unity_SimpleNoise_Deterministic_float", text);
            StringAssert.Contains("Unity_SimpleNoise_ValueNoise_Deterministic_float", text,
                "the helper the called function needs is not in the library");

            Assert.AreEqual(text.Count(c => c == '{'), text.Count(c => c == '}'),
                "unbalanced braces — a function was cut short");
        }

        [Test]
        public void TheLibraryCompilesAsAWhole()
        {
            var path = ShaderGraphNodeLibrary
                .Include("Unity_SimpleNoise_Deterministic_float(uv, 1.0, n);", null)
                .Split('"')[1];

            var source =
                "Shader \"Hidden/SurfaceHLSL/Tests/NodeLibrary\"\n{\n  SubShader\n  {\n    Pass\n    {\n" +
                "      HLSLPROGRAM\n      #pragma vertex vert\n      #pragma fragment frag\n" +
                $"      #include \"{path}\"\n" +
                "      float4 vert(float4 v : POSITION) : SV_POSITION { return v; }\n" +
                "      float4 frag() : SV_Target { return float4(0, 0, 0, 1); }\n" +
                "      ENDHLSL\n    }\n  }\n}\n";

            var shader = ShaderUtil.CreateShaderAsset(source, false);
            try
            {
                var messages = ShaderUtil.GetShaderMessages(shader)
                    .Take(8)
                    .Select(m => $"    L{m.line}: {m.message} {m.messageDetails}".TrimEnd());

                Assert.IsFalse(ShaderUtil.ShaderHasError(shader),
                    "the node library does not compile — a node needing a context URP does not have has " +
                    $"most likely been added to Shader Graph:\n{string.Join("\n", messages)}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shader);
            }
        }

        [Test]
        public void UnknownFunctionNameIsAnError()
        {
            var thrown = Assert.Throws<InvalidOperationException>(
                () => ShaderGraphNodeLibrary.Include("", new[] { "Unity_NoSuchNode_float" }));
            StringAssert.Contains("Unity_NoSuchNode_float", thrown.Message);
        }

        [Test]
        public void GeneratedLibraryDeclaresEachFunctionOnce()
        {
            var result = ShaderGraphNodeLibrary.Generate();

            var duplicates = result.Text
                .Split('\n')
                .Where(line => line.Contains("Unity_") && line.EndsWith(")"))
                .GroupBy(line => line.Trim())
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .ToArray();

            Assert.IsEmpty(duplicates, $"Duplicate function signatures:\n{string.Join("\n", duplicates)}");
        }
    }
}
