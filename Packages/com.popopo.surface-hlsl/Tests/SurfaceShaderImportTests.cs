using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace SurfaceHlsl.Tests
{
    public sealed class SurfaceShaderImportTests
    {
        [Test]
        public void EverySurfaceShaderImportsWithoutError()
        {
            var paths = AssetDatabase.GetAllAssetPaths()
                .Where(p => p.EndsWith(".surfacehlsl", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray();

            if (paths.Length == 0)
            {
                Assert.Ignore("This project contains no .surfacehlsl assets.");
            }

            var failures = new List<string>();

            foreach (var path in paths)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (shader == null)
                {
                    failures.Add($"{path}: could not load a Shader from the asset");
                    continue;
                }

                if (shader.name.StartsWith("Hidden/SurfaceHLSL/Invalid/", StringComparison.Ordinal))
                {
                    failures.Add($"{path}: the import failed — see the asset's import log");
                    continue;
                }

                if (AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().FirstOrDefault() == null)
                {
                    failures.Add($"{path}: imported without its Material sub-asset");
                    continue;
                }

                if (!ShaderUtil.ShaderHasError(shader))
                {
                    continue;
                }

                var messages = ShaderUtil.GetShaderMessages(shader)
                    .Take(8)
                    .Select(m => $"    L{m.line}: {m.message} {m.messageDetails}".TrimEnd());
                failures.Add($"{path} ({shader.name}):\n{string.Join("\n", messages)}");
            }

            Assert.IsEmpty(failures, $"{failures.Count} of {paths.Length} shaders have errors:\n{string.Join("\n", failures)}");
        }
    }
}
