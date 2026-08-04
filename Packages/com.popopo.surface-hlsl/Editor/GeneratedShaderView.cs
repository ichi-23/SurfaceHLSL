#nullable enable

using System;
using System.IO;
using UnityEditorInternal;
using UnityEngine;

namespace SurfaceHlsl.Editor
{
    internal static class GeneratedShaderView
    {
        public static void Open(string assetPath)
        {
            string text;
            try
            {
                text = SurfaceShaderImporter.GeneratedShaderText(assetPath);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SurfaceHLSL] Could not build the shader for {assetPath}: {e.Message}");
                return;
            }

            var outPath = Path.GetFullPath(Path.Combine(
                "Temp", $"Generated-{Path.GetFileNameWithoutExtension(assetPath)}.shader"));

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
                File.WriteAllText(outPath, text);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SurfaceHLSL] Could not write {outPath} ({e.Message}).");
                return;
            }

            Debug.Log(
                $"[SurfaceHLSL] {Path.GetFileName(assetPath)} generates {text.Length:N0} chars of " +
                $"ShaderLab:\n{outPath}");

            InternalEditorUtility.OpenFileAtLineExternal(outPath, 1);
        }
    }
}
