using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class SurfaceHlslIconBuilder
{
    private const int OutSize = 128;
    private const int Supersample = 8;
    private const string IconShaderPath = "Assets/Editor/SurfaceHlslIcon.surfacehlsl";
    private const string DiskPath = "Packages/com.popopo.surface-hlsl/Editor/Icons/SurfaceShader.png";
    private const string AssetPath = "Packages/com.popopo.surface-hlsl/Editor/Icons/SurfaceShader.png";
    private const string SampleScene = "Assets/Samples/SurfaceHlslSamples.unity";

    [MenuItem("Tools/Surface HLSL/Rebuild Package Icon")]
    public static void Rebuild()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        const int renderSize = OutSize * Supersample;

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.13f, 0.15f, 0.18f);

        var key = new GameObject("Key").AddComponent<Light>();
        key.type = LightType.Directional;
        key.intensity = 1.0f;
        key.transform.rotation = Quaternion.Euler(30f, -35f, 0f);

        var fill = new GameObject("Fill").AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.intensity = 0.22f;
        fill.color = new Color(0.75f, 0.85f, 1f);
        fill.transform.rotation = Quaternion.Euler(-12f, 150f, 0f);

        var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        var material = AssetDatabase.LoadAllAssetsAtPath(IconShaderPath).OfType<Material>().FirstOrDefault();
        if (material == null) throw new System.InvalidOperationException($"No sub-asset Material in {IconShaderPath}");
        sphere.GetComponent<MeshRenderer>().sharedMaterial = material;

        var cameraGo = new GameObject("IconCamera");
        var camera = cameraGo.AddComponent<Camera>();
        camera.transform.SetPositionAndRotation(new Vector3(0f, 0f, -3f), Quaternion.identity);
        camera.orthographic = true;
        camera.orthographicSize = 0.62f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        var cameraData = cameraGo.AddComponent<UniversalAdditionalCameraData>();
        cameraData.renderPostProcessing = false;
        cameraData.renderShadows = false;

        var rt = new RenderTexture(renderSize, renderSize, 24, RenderTextureFormat.ARGB32);
        camera.targetTexture = rt;
        camera.Render();
        var previous = RenderTexture.active;
        RenderTexture.active = rt;
        var big = new Texture2D(renderSize, renderSize, TextureFormat.RGBA32, false);
        big.ReadPixels(new Rect(0, 0, renderSize, renderSize), 0, 0);
        big.Apply();
        RenderTexture.active = previous;
        camera.targetTexture = null;

        var icon = Downsample(big.GetPixels(), renderSize);
        File.WriteAllBytes(DiskPath, icon.EncodeToPNG());

        Object.DestroyImmediate(icon);
        Object.DestroyImmediate(big);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(sphere);
        Object.DestroyImmediate(cameraGo);
        Object.DestroyImmediate(key.gameObject);
        Object.DestroyImmediate(fill.gameObject);

        AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(AssetPath) is TextureImporter importer)
        {
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
            importer.filterMode = FilterMode.Trilinear;
            importer.streamingMipmaps = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
        }

        Debug.Log($"[SurfaceHLSL] Rebuilt {DiskPath} ({OutSize}x{OutSize}, transparent background)");

        if (File.Exists(SampleScene)) EditorSceneManager.OpenScene(SampleScene);
    }

    private static Texture2D Downsample(Color[] source, int sourceSize)
    {
        var destination = new Color[OutSize * OutSize];

        for (var y = 0; y < OutSize; y++)
        {
            for (var x = 0; x < OutSize; x++)
            {
                float r = 0f, g = 0f, b = 0f, a = 0f;
                for (var sy = 0; sy < Supersample; sy++)
                {
                    for (var sx = 0; sx < Supersample; sx++)
                    {
                        var c = source[(y * Supersample + sy) * sourceSize + (x * Supersample + sx)];
                        r += c.r * c.a;
                        g += c.g * c.a;
                        b += c.b * c.a;
                        a += c.a;
                    }
                }

                destination[y * OutSize + x] = a > 0f
                    ? new Color(r / a, g / a, b / a, a / (Supersample * Supersample))
                    : new Color(0f, 0f, 0f, 0f);
            }
        }

        var texture = new Texture2D(OutSize, OutSize, TextureFormat.RGBA32, false);
        texture.SetPixels(destination);
        texture.Apply();
        return texture;
    }
}
