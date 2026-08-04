#nullable enable

using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace SurfaceHlsl.Editor
{
    [CustomEditor(typeof(SurfaceShaderImporter))]
    internal sealed class SurfaceShaderImporterEditor : ScriptedImporterEditor
    {
        private string? m_Description;

        public override void OnEnable()
        {
            base.OnEnable();
            m_Description = ReadDescription(((AssetImporter)target).assetPath);
        }

        public override void OnInspectorGUI()
        {
            if (!string.IsNullOrEmpty(m_Description))
            {
                EditorGUILayout.LabelField("Description", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(m_Description, MessageType.Info);
                EditorGUILayout.Space();
            }

            using (new EditorGUI.DisabledScope(targets.Length != 1))
            {
                if (GUILayout.Button("Open Generated Shader"))
                {
                    GeneratedShaderView.Open(((AssetImporter)target).assetPath);
                }
            }

            EditorGUILayout.Space();
            base.OnInspectorGUI();
        }

        private static string? ReadDescription(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath)) return null;

            var sb = new StringBuilder();
            var inSpec = false;
            var inDesc = false;

            foreach (var raw in File.ReadLines(assetPath))
            {
                var line = raw.TrimStart();
                if (!inSpec)
                {
                    if (line.StartsWith("/*")) inSpec = true;
                    continue;
                }
                if (line.Contains("*/")) break;

                if (line.StartsWith("@DESCRIPTION"))
                {
                    inDesc = true;
                    var rest = line.Substring("@DESCRIPTION".Length).Trim();
                    if (rest.Length > 0) sb.AppendLine(rest);
                    continue;
                }
                if (line.StartsWith("@"))
                {
                    inDesc = false;
                    continue;
                }
                if (inDesc) sb.AppendLine(line.Trim());
            }

            return sb.ToString().Trim();
        }
    }
}
