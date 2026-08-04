using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace SurfaceHlsl.Editor
{
    internal static class ShaderGraphIncludes
    {
        public readonly struct KeywordSource
        {
            public readonly string TypeName;
            public readonly string FieldName;

            private KeywordSource(string typeName, string fieldName)
            {
                TypeName = typeName;
                FieldName = fieldName;
            }

            public static readonly KeywordSource LitForward = new("UniversalLitSubTarget+LitKeywords", "Forward");
            public static readonly KeywordSource UnlitForward = new("UniversalUnlitSubTarget+UnlitKeywords", "Forward");
            public static readonly KeywordSource ShadowCaster = new("CoreKeywords", "ShadowCaster");
        }

        public static string CorePregraph() => GeneratedIncludes.Include(
            "CorePregraph",
            () => Text("CoreIncludes", "CorePregraph", item => One(Reflect.ReadProperty(item, "value"))));

        public static string Pragmas(string collection) => GeneratedIncludes.IncludeWithPragmas(
            "Pragmas-" + collection,
            () => Text("CorePragmas", collection, item => One(Reflect.ReadProperty(item, "value"))));

        public static string Keywords(KeywordSource source) => GeneratedIncludes.IncludeWithPragmas(
            "Keywords-" + source.TypeName + "." + source.FieldName,
            () => Text(source.TypeName, source.FieldName,
                item => RenderKeyword(Reflect.ReadProperty(item, "descriptor"))));

        public static string Keyword(string descriptorName) => GeneratedIncludes.IncludeWithPragmas(
            "Keyword-" + descriptorName,
            () =>
            {
                var lines = RenderKeyword(
                    Reflect.StaticField(Reflect.UrpType("CoreKeywordDescriptors"), descriptorName)).ToArray();
                if (lines.Length == 0) throw new InvalidOperationException($"{descriptorName} rendered no pragma");
                return string.Join("\n", lines) + "\n";
            });

        private static string Text(string typeName, string fieldName, Func<object, IEnumerable<string>> render)
        {
            if (Reflect.StaticField(Reflect.UrpType(typeName), fieldName) is not IEnumerable collection)
            {
                throw new InvalidOperationException($"{typeName}.{fieldName} is not enumerable");
            }

            var lines = collection.Cast<object>().Where(item => item != null)
                .SelectMany(render).Where(line => !string.IsNullOrEmpty(line)).Distinct().ToArray();
            if (lines.Length == 0) throw new InvalidOperationException($"{typeName}.{fieldName} produced nothing");

            return string.Join("\n", lines) + "\n";
        }

        private static IEnumerable<string> RenderKeyword(object descriptor)
        {
            if (descriptor == null) return Array.Empty<string>();

            var isEnum = Reflect.Read(descriptor, "type")?.ToString() == "Enum";
            var rendered = new List<string>();
            Action<string> collect = rendered.Add;

            var arguments = new List<object>
            {
                Reflect.Read(descriptor, "referenceName"),
                Reflect.Read(descriptor, "definition"),
                Reflect.Read(descriptor, "scope"),
                Reflect.Read(descriptor, "stages"),
            };
            if (isEnum) arguments.Add(Reflect.Read(descriptor, "entries"));
            arguments.Add(collect);

            Reflect.Method(Reflect.SgType("KeywordUtil"),
                    isEnum ? "GenerateEnumKeywordPragmaStrings" : "GenerateBooleanKeywordPragmaStrings")
                .Invoke(null, arguments.ToArray());
            return rendered;
        }

        private static IEnumerable<string> One(object value) =>
            value is string line ? new[] { line } : Array.Empty<string>();
    }
}
