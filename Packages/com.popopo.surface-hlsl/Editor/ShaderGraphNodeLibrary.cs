using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SurfaceHlsl.Editor
{
    internal static class ShaderGraphNodeLibrary
    {
        private static string LibraryPath => Path.Combine(GeneratedIncludes.Directory, "NodeLibrary.hlsl");

        private static readonly HashSet<string> ContextDependentNodes = new(StringComparer.Ordinal)
        {
            "ComputeDeformNode",
            "LinearBlendSkinningNode",
        };

        private static Type UitkMarker => Reflect.ShaderGraph.GetType("UnityEditor.ShaderGraph.IMayRequireUITK");

        public sealed class Result
        {
            public string Text;
            public int NodesGenerated;
            public List<string> Failed = new();
        }

        public static string Include(string body, IEnumerable<string> alsoWanted)
        {
            var names = new HashSet<string>(FunctionNames(LibraryText()), StringComparer.Ordinal);
            var wanted = (alsoWanted ?? Enumerable.Empty<string>()).ToArray();

            var missing = wanted.Where(n => !names.Contains(n)).ToArray();
            if (missing.Length > 0)
            {
                throw new InvalidOperationException($"no such node function: {string.Join(", ", missing)}");
            }

            if (wanted.Length == 0 && !names.Any(n => body.Contains(n, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("the body calls none of Shader Graph's node functions");
            }

            return "#include \"" + LibraryPath.Replace('\\', '/') + "\"";
        }

        public static string LibraryText()
        {
            var path = LibraryPath;
            try
            {
                if (File.Exists(path)) return File.ReadAllText(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SurfaceHLSL] Could not read the generated node library ({e.Message}); rebuilding.");
            }

            var text = Generate().Text;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
            return text;
        }

        private static IEnumerable<string> FunctionNames(string library)
        {
            string name = null;
            var depth = 0;
            var opened = false;

            foreach (var raw in library.Split('\n'))
            {
                var line = raw.TrimEnd('\r');

                if (name == null)
                {
                    name = SignatureName(line);
                    if (name == null) continue;
                    yield return name;
                    opened = false;
                    depth = 0;
                }

                var open = line.Count(c => c == '{');
                depth += open - line.Count(c => c == '}');
                if (open > 0) opened = true;

                if (!opened || depth > 0) continue;
                name = null;
            }
        }

        private static string SignatureName(string line)
        {
            var parenthesis = line.IndexOf('(');
            if (parenthesis <= 0 || line.StartsWith("//", StringComparison.Ordinal)) return null;

            var before = line.Substring(0, parenthesis).TrimEnd();
            var space = before.LastIndexOfAny(new[] { ' ', '\t' });
            if (space < 0) return null;

            var candidate = before.Substring(space + 1);
            if (candidate.Length == 0 || (!char.IsLetter(candidate[0]) && candidate[0] != '_')) return null;
            return candidate.All(c => char.IsLetterOrDigit(c) || c == '_') ? candidate : null;
        }

        public static Result Generate()
        {
            var generatesFunction = Reflect.SgType("IGeneratesFunction");
            var materialNode = Reflect.SgType("AbstractMaterialNode");
            var builderType = Reflect.SgType("ShaderStringBuilder");
            var graphType = Reflect.SgType("GraphData");
            var modeType = Reflect.SgType("GenerationMode");

            var builder = Activator.CreateInstance(builderType, new object[] { 0, 8192, true });
            var includes = Activator.CreateInstance(Reflect.SgType("IncludeCollection"), true);
            var registry = Activator.CreateInstance(
                Reflect.SgType("FunctionRegistry"), new object[] { builder, includes, false });

            var graph = Activator.CreateInstance(graphType, true);
            var addNode = Reflect.Method(graphType, "AddNode");
            var currentNode = Reflect.Property(builderType, "currentNode");
            var forReals = Enum.Parse(modeType, "ForReals");

            var result = new Result();
            var lengthBefore = 0;

            var nodeTypes = Reflect.ShaderGraph.GetTypes()
                .Where(t => !t.IsAbstract && generatesFunction.IsAssignableFrom(t) && materialNode.IsAssignableFrom(t))
                .OrderBy(t => t.Name, StringComparer.Ordinal);

            var uitk = UitkMarker;

            foreach (var nodeType in nodeTypes)
            {
                if (ContextDependentNodes.Contains(nodeType.Name)) continue;
                if (uitk != null && uitk.IsAssignableFrom(nodeType)) continue;

                try
                {
                    var node = Activator.CreateInstance(nodeType, true);
                    Reflect.Call(addNode, graph, node);
                    nodeType.GetMethod("UpdateNodeAfterDeserialization", Reflect.Any)?.Invoke(node, null);
                    currentNode.SetValue(builder, node);

                    var generate = Reflect.InterfaceMethod(nodeType, generatesFunction, "GenerateNodeFunction");

                    void Emit()
                    {
                        try { generate.Invoke(node, new[] { registry, forReals }); }
                        catch {  }
                    }

                    Emit();
                    SweepVariants(node, nodeType, Emit);

                    var length = builder.ToString().Length;
                    if (length > lengthBefore) result.NodesGenerated++;
                    lengthBefore = length;
                }
                catch (Exception e)
                {
                    result.Failed.Add($"{nodeType.Name} ({(e.InnerException ?? e).GetType().Name})");
                }
            }

            if (result.NodesGenerated == 0)
            {
                throw new InvalidOperationException(
                    "No node produced a function. Shader Graph's internals have most likely moved; " +
                    $"first failure: {result.Failed.FirstOrDefault() ?? "none reported"}");
            }

            result.Text = Header() + IncludeLines(includes) + "\n" + builder.ToString();
            return result;
        }

        private static void SweepVariants(object node, Type nodeType, Action emit)
        {
            var slotType = Reflect.SgType("MaterialSlot");
            var valueType = Reflect.SgType("ConcreteSlotValueType");

            var getSlots = nodeType.GetMethod("GetSlots", BindingFlags.Public | BindingFlags.Instance)
                ?.MakeGenericMethod(slotType);
            if (getSlots == null) return;

            var listType = typeof(List<>).MakeGenericType(slotType);
            var slots = (IList)Activator.CreateInstance(listType);
            getSlots.Invoke(node, new object[] { slots });

            var dynamic = slots.Cast<object>()
                .Select(s => new { Slot = s, Setter = s.GetType().GetMethod("SetConcreteType", new[] { valueType }) })
                .Where(s => s.Setter != null)
                .ToArray();

            var matrixFamily = dynamic.Length > 0 && DefaultTypeName(dynamic[0].Slot).StartsWith("Matrix", StringComparison.Ordinal);
            var widths = (matrixFamily
                    ? new[] { "Matrix2", "Matrix3", "Matrix4" }
                    : new[] { "Vector1", "Vector2", "Vector3", "Vector4" })
                .Where(name => Enum.IsDefined(valueType, name))
                .Select(name => Enum.Parse(valueType, name))
                .ToArray();

            void SweepWidths()
            {
                if (dynamic.Length == 0) { emit(); return; }
                foreach (var width in widths)
                {
                    try
                    {
                        foreach (var slot in dynamic) slot.Setter.Invoke(slot.Slot, new[] { width });
                    }
                    catch { continue; }
                    emit();
                }
            }

            SweepWidths();

            var enums = nodeType
                .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(p => p.PropertyType.IsEnum && p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0)
                .ToArray();

            foreach (var property in enums)
            {
                object original;
                try { original = property.GetValue(node); }
                catch { continue; }

                foreach (var value in Enum.GetValues(property.PropertyType))
                {
                    if (Equals(value, original)) continue;
                    try { property.SetValue(node, value); }
                    catch { continue; }
                    SweepWidths();
                }

                try { property.SetValue(node, original); } catch {  }
            }
        }

        private static string DefaultTypeName(object slot)
        {
            var property = slot.GetType().GetProperty("concreteValueType",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return property?.GetValue(slot)?.ToString() ?? "";
        }

        private static string IncludeLines(object includes)
        {
            var paths = new List<string>();
            foreach (var include in (IEnumerable)includes)
            {
                if (include == null) continue;
                var path = include.GetType().GetProperty("path", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    ?.GetValue(include) as string;
                if (!string.IsNullOrEmpty(path) && !paths.Contains(path)) paths.Add(path);
            }

            if (paths.Count == 0) return "";

            var builder = new StringBuilder("// Includes the functions below need.\n");
            foreach (var path in paths) builder.Append("#include \"").Append(path).Append("\"\n");
            return builder.ToString();
        }

        private static string Header()
        {
            var version = GeneratedIncludes.Version(ShaderPassTemplate.ShaderGraphPackage);

            return
                GeneratedIncludes.Banner +
                $"// com.unity.shadergraph {version}'s own generators wrote these node functions, so the code\n" +
                "// below is Unity Technologies'; SurfaceHLSL itself ships none of it.\n" +
                "// One function per usage, not per node: Unity_Add_float … _float4, Unity_Blend_Overlay_float, …\n" +
                $"// Absent because they need a graph: {string.Join(", ", ContextDependentNodes)}.\n\n";
        }
    }
}
