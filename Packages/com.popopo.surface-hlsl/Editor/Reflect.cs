using System;
using System.Linq;
using System.Reflection;

namespace SurfaceHlsl.Editor
{
    internal static class Reflect
    {
        public const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic |
                                        BindingFlags.Static | BindingFlags.Instance;

        private const string ShaderGraphNamespace = "UnityEditor.ShaderGraph.";
        private const string UniversalNamespace = "UnityEditor.Rendering.Universal.ShaderGraph.";

        public static Assembly ShaderGraph => Load("Unity.ShaderGraph.Editor");
        public static Assembly Universal => Load("Unity.RenderPipelines.Universal.Editor");

        public static Type SgType(string name) => Find(ShaderGraph, Qualify(name, ShaderGraphNamespace));
        public static Type UrpType(string name) => Find(Universal, Qualify(name, UniversalNamespace));

        public static object StaticField(Type type, string name) =>
            (type.GetField(name, Any) ?? throw new InvalidOperationException($"{type.Name}.{name} not found"))
            .GetValue(null);

        public static MethodInfo Method(Type type, string name) =>
            type.GetMethods(Any).FirstOrDefault(m => m.Name == name)
            ?? throw new InvalidOperationException($"{type.Name}.{name} not found");

        public static PropertyInfo Property(Type type, string name) =>
            type.GetProperty(name, Any) ?? throw new InvalidOperationException($"{type.Name}.{name} not found");

        public static MethodInfo InterfaceMethod(Type type, Type @interface, string name) =>
            type.GetInterfaceMap(@interface).TargetMethods.First(m => m.Name.EndsWith(name, StringComparison.Ordinal));

        public static object Call(MethodInfo method, object instance, params object[] arguments)
        {
            var parameters = method.GetParameters();
            if (arguments.Length == parameters.Length) return method.Invoke(instance, arguments);

            if (arguments.Length > parameters.Length)
            {
                throw new InvalidOperationException(
                    $"{method.DeclaringType?.Name}.{method.Name} takes {parameters.Length} parameter(s), " +
                    $"not the {arguments.Length} given");
            }

            var padded = new object[parameters.Length];
            Array.Copy(arguments, padded, arguments.Length);
            for (var i = arguments.Length; i < parameters.Length; i++)
            {
                if (!parameters[i].HasDefaultValue)
                {
                    throw new InvalidOperationException(
                        $"{method.DeclaringType?.Name}.{method.Name} gained a required parameter " +
                        $"'{parameters[i].Name}' — Shader Graph's internals have moved");
                }

                padded[i] = parameters[i].DefaultValue;
            }

            return method.Invoke(instance, padded);
        }

        public static object Read(object instance, string field) =>
            instance.GetType().GetField(field, Any)?.GetValue(instance);

        public static object ReadProperty(object instance, string property) =>
            instance.GetType().GetProperty(property, Any)?.GetValue(instance);

        private static Assembly Load(string name) =>
            AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name)
            ?? throw new InvalidOperationException($"assembly {name} is not loaded");

        private static Type Find(Assembly assembly, string fullName) =>
            assembly.GetType(fullName)
            ?? throw new InvalidOperationException($"type {fullName} not found in {assembly.GetName().Name}");

        private static string Qualify(string name, string @namespace) =>
            name.Contains('.') ? name : @namespace + name;
    }
}
