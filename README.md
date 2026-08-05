# SurfaceHLSL

Write a Unity URP **Lit**, **Unlit** or **Skybox** shader as one hand-written HLSL file.

SurfaceHLSL gives a Lit shader everything URP's own Lit has in a Forward or Forward+ renderer: shadows
cast and received, lightmaps, light probes and APV, fog, decals, the depth and depth-normals prepasses,
and the same keyword variants a graph compiles. It builds the passes that carry them — forward, shadow,
depth, depth-normals and meta — from URP's own template and includes, every time the file is imported.
Nothing is added to your `Assets` folder.

A whole Lit shader:

```hlsl
/*
@SHADER MyGame/Painted
@PROPERTIES
    [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
    _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
    _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5
@END
*/

CBUFFER_START(UnityPerMaterial)
half4 _BaseColor;
half _Metallic;
half _Smoothness;
CBUFFER_END

struct SurfaceDescriptionInputs { float4 uv0; };

struct SurfaceDescription
{
    half3 BaseColor;
    half3 NormalTS;
    half3 Emission;
    half Metallic;
    half Smoothness;
    half Occlusion;
    half Alpha;
    half AlphaClipThreshold;
};

SurfaceDescription SurfaceDescriptionFunction(SurfaceDescriptionInputs IN)
{
    SurfaceDescription surface = (SurfaceDescription)0;
    surface.BaseColor = _BaseColor.rgb;
    surface.NormalTS = half3(0.0, 0.0, 1.0);
    surface.Metallic = _Metallic;
    surface.Smoothness = _Smoothness;
    surface.Occlusion = half(1.0);
    surface.Alpha = half(1.0);
    return surface;
}

SurfaceDescriptionInputs BuildSurfaceDescriptionInputs(Varyings input)
{
    SurfaceDescriptionInputs output;
    ZERO_INITIALIZE(SurfaceDescriptionInputs, output);
    output.uv0 = input.texCoord0;
    return output;
}
```

Save it anywhere in your project as a `.surfacehlsl` file. Unity imports it as a real `Shader` asset,
called whatever `@SHADER` says — here, `MyGame/Painted` — and you assign it to a material like any other
shader. There is no `@LIGHTING` directive because `Lit` is the default.

![The Project window showing a folder of .surfacehlsl files, each imported as a Shader asset, with one expanded to reveal the Material that comes with it](Docs/ScreenShots/ProjectView.png)

![Twelve shaders written with SurfaceHLSL, standing on podiums in the sample scene](Docs/ScreenShots/ScreenShot.png)

## Why

ShaderGraph serves as an anti-corruption layer between your shader and URP's internals. Graphs keep working even though URP specifications (pass list, keyword sets, interpolator packing, paths included in a pass, etc.) keeps changing, because the shader is automatically regenerated against the currently installed URP. But if you write a custom URP shader by hand you will need to do all the maintenance work by yourself, along with writing severeal hundred lines of boilerplate per shader.

ShaderGraph also handles shaders as graphs (in JSON format). This works well in most occasions, but is less handy when checking diffs, managing pull requests, or grep-ing. Recently LLMs gave plain text formats a second wind, since coding agents can easily read files, suggest edits and compile them. LLMs **CAN** work on graph files, but not as well as plain text formats: same changes will be more costly.

SurfaceHLSL is an attempt to provide ShaderGraph-like anti-corruption layer functionality in a text-based world. Write the surface function in
HLSL, and the importer builds the passes from URP's own template and includes every time the file is
imported. The shader stays text, so anything that reads text can handle it.

## Requirements

- Unity 6000.0 (Unity 6) or later
- Universal Render Pipeline 17.0.4 or later
- A **Forward** or **Forward+** renderer

Deferred is not supported. URP's deferred renderer draws opaque geometry from a `UniversalGBuffer` pass
or a `UniversalForwardOnly` pass, and this package builds neither, so an opaque material is not drawn at
all — it does not fall back to forward. Transparent materials are unaffected, because URP renders those
forward in every rendering mode, and so is `@LIGHTING Skybox`.

The passes are built at import time by a `ScriptedImporter`, from URP's own `ShaderPass.template` and
pass includes. This package ships no copy of them. A URP upgrade therefore changes what your shaders
compile to, and re-imports every `.surfacehlsl`.

What it extracts is cached as `.hlsl` files under `Library/com.popopo.surface-hlsl`, keyed by the
package, URP and Shader Graph versions in use. Nothing is checked in, and deleting the cache costs
only a re-import — the next one writes it again.

These combinations are tested. Others will most likely work, but have not been checked.

| Editor | URP / Shader Graph |
| --- | --- |
| 6000.0.61f1 | 17.0.4 |
| 6000.3.20f1 | 17.3.0 |
| 6000.5.5f1 | 17.5.0 |

## Installation

Use Package Manager → **Install package from git URL**, or add the dependency yourself. `package.json`
is not at the repository root, so the URL needs a `path` parameter. Add `#<tag>` to pin a release.

```json
{
  "dependencies": {
    "com.popopo.surface-hlsl": "https://github.com/POPOPOinc/SurfaceHLSL.git?path=Packages/com.popopo.surface-hlsl"
  }
}
```

## The spec block

A `.surfacehlsl` file has two parts: a spec block, then HLSL.

The spec block is the leading `/* */` comment, and it ends at the first `*/`. The importer reads the `@`
directives in it and nothing else. Only `@SHADER` is required; everything else has a default, so a Lit
opaque shader needs nothing but a name.

Which directives exist, what each one accepts and what it falls back to are declared in
[`SurfaceShaderSpec.cs`](Packages/com.popopo.surface-hlsl/Editor/SurfaceShaderSpec.cs). That file is the
reference, and this page does not keep a second copy to fall out of step with it. Give a directive a
value the importer does not know and the error lists the ones it does.

## The body

Everything after the spec block is plain HLSL, and it goes into every pass. It declares the material's
CBUFFER, the structs a pass hands the surface function, and the surface function itself. The shader at
the top of this page is a complete one.

The samples in [`Assets/Samples/Shaders`](Assets/Samples/Shaders) are worth reading for reference: one
technique per file, from a few lines to a raymarcher.

![The Inspector for a .surfacehlsl file, showing the prose from @DESCRIPTION and an Open Generated Shader button, which writes out the ShaderLab the importer builds](Docs/ScreenShots/Inspector.png)

## VS Code

The contents are HLSL, but the extension is this package's own, so an editor has to be told what to do
with it. In VS Code that is a `files.associations` entry in `settings.json`:

```json
{
  "files.associations": {
    "*.surfacehlsl": "hlsl"
  }
}
```

## License

MIT — see [LICENSE](LICENSE).
