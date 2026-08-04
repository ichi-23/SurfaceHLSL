using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;

namespace SurfaceHlsl.Editor
{
    internal static class ShaderGraphStructs
    {
        public static (string Structs, string Interpolators) Generate(ISet<string> activeFields)
        {
            var generationUtils = Reflect.SgType("GenerationUtils");
            var structsType = Reflect.SgType("Structs");
            var attributes = Reflect.StaticField(structsType, "Attributes");
            var varyings = Reflect.StaticField(Reflect.UrpType("UniversalStructs"), "Varyings");
            var vertexInputs = Reflect.StaticField(structsType, "VertexDescriptionInputs");

            var activeFieldsType = Reflect.SgType("UnityEditor.ShaderGraph.Internal.ActiveFields");
            var active = Activator.CreateInstance(activeFieldsType, true);
            var baseInstance = Reflect.Property(activeFieldsType, "baseInstance").GetValue(active);
            var add = baseInstance.GetType().GetMethods(Reflect.Any)
                .First(m => m.Name == "Add" && m.GetParameters().Length == 1);

            var matched = 0;
            var wantsVertexInputs = false;
            foreach (var descriptor in new[] { attributes, varyings, vertexInputs })
            {
                foreach (var field in Fields(descriptor).Where(f => activeFields.Contains(FieldName(f))))
                {
                    add.Invoke(baseInstance, new[] { field });
                    matched++;
                    wantsVertexInputs |= ReferenceEquals(descriptor, vertexInputs);
                }
            }

            if (matched == 0) throw new InvalidOperationException("no requested field exists in URP's struct descriptors");

            var generateStruct = Reflect.Method(generationUtils, "GenerateShaderStruct");
            var packed = new[] { varyings, active, null };
            Reflect.Method(generationUtils, "GeneratePackedStruct").Invoke(null, packed);

            var descriptors = new List<object> { attributes, varyings, packed[2] };
            if (wantsVertexInputs) descriptors.Add(vertexInputs);
            var structs = Resolve(string.Join("\n",
                descriptors.Select(d => Struct(generateStruct, d, active))));

            var interpolatorArgs = new[] { varyings, baseInstance, (object)true, null };
            Reflect.Method(generationUtils, "GenerateInterpolatorFunctions").Invoke(null, interpolatorArgs);
            var interpolators = Resolve(interpolatorArgs[3].ToString());

            return (structs, interpolators);
        }

        public static string VertexDescriptionInclude() =>
            GeneratedIncludes.Include("VertexDescription", VertexDescription);

        private static string VertexDescription()
        {
            var vector3Slot = Reflect.SgType("Vector3MaterialSlot");
            var slotKind = Reflect.SgType("UnityEditor.Graphing.SlotType");
            var anyNode = Reflect.SgType("NoiseNode");

            var graphType = Reflect.SgType("GraphData");
            var node = Activator.CreateInstance(anyNode, true);
            Reflect.Call(Reflect.Method(graphType, "AddNode"), Activator.CreateInstance(graphType, true), node);

            var constructor = vector3Slot.GetConstructors(Reflect.Any).First(c => c.GetParameters().Length >= 5);
            var addSlot = Reflect.Method(anyNode, "AddSlot");
            var slots = (IList)Activator.CreateInstance(
                typeof(List<>).MakeGenericType(Reflect.SgType("MaterialSlot")));

            var names = new[] { "Position", "Normal", "Tangent" };
            for (var i = 0; i < names.Length; i++)
            {
                var parameters = constructor.GetParameters();
                var arguments = new object[parameters.Length];
                arguments[0] = i;
                arguments[1] = names[i];
                arguments[2] = names[i];
                arguments[3] = Enum.Parse(slotKind, "Input");
                arguments[4] = UnityEngine.Vector3.zero;
                for (var k = 5; k < parameters.Length; k++)
                {
                    arguments[k] = parameters[k].HasDefaultValue ? parameters[k].DefaultValue : null;
                }

                var slot = constructor.Invoke(arguments);
                Reflect.Call(addSlot, node, slot);
                slots.Add(slot);
            }

            var builder = Activator.CreateInstance(
                Reflect.SgType("ShaderStringBuilder"), new object[] { 0, 8192, true });
            Reflect.Method(Reflect.SgType("GenerationUtils"), "GenerateVertexDescriptionStruct")
                .Invoke(null, new[] { builder, slots, "VertexDescription", null });

            return Resolve(builder.ToString()) + "\n";
        }

        private static string Struct(MethodInfo generateStruct, object descriptor, object active)
        {
            var args = new[] { descriptor, active, (object)true, null };
            generateStruct.Invoke(null, args);
            return args[3].ToString();
        }

        private static string Resolve(string text) =>
            text.Replace("$precision", "float").Replace("\n     ", "\n    ").TrimEnd('\n');

        private static IEnumerable<object> Fields(object descriptor) =>
            Reflect.Read(descriptor, "fields") is IEnumerable fields
                ? fields.Cast<object>()
                : Enumerable.Empty<object>();

        private static string FieldName(object field) =>
            $"{Reflect.ReadProperty(field, "tag")}.{Reflect.ReadProperty(field, "name")}";
    }
}
