using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class SurfaceHlslSampleSceneBuilder
{
    private const string SamplesDir = "Assets/Samples";
    private const string ShaderDir = SamplesDir + "/Shaders";
    private const string MeshDir = SamplesDir + "/Meshes";
    private const string GridMeshPath = MeshDir + "/SampleGrid.asset";
    private const string ColorCubeMeshPath = MeshDir + "/SampleColorCube.asset";
    private static readonly string[] RetiredMeshPaths =
    {
        MeshDir + "/SampleDataPanel.asset",
        MeshDir + "/SampleCrate.asset",
    };
    private const string PedestalMeshPath = MeshDir + "/SamplePedestal.asset";
    private const string PairPedestalMeshPath = MeshDir + "/SamplePedestalPair.asset";
    private const string ScenePath = SamplesDir + "/SurfaceHlslSamples.unity";
    private const string CaptionShaderPath = SamplesDir + "/Scene/CaptionText.surfacehlsl";
    private const string MarbleShaderPath = SamplesDir + "/Scene/Marble.surfacehlsl";
    private const string OutlineFillShaderPath = SamplesDir + "/Scene/OutlineFill.surfacehlsl";
    private const int GridDivisions = 64;

    private const float PodiumHeight = 0.8f;
    private static readonly Vector2 PodiumSize = new Vector2(0.9f, 0.9f);

    private const float CornerScale = 0.6f;

    [MenuItem("Tools/Surface HLSL/Rebuild Sample Scene")]
    public static void Rebuild()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        var grid = BuildGridMesh();
        var colorCube = BuildColorCubeMesh();
        foreach (var retired in RetiredMeshPaths) AssetDatabase.DeleteAsset(retired);
        var pedestalMesh = BuildPedestalMesh(PlateSize.x, PedestalMeshPath);
        var pairMesh = BuildPedestalMesh(PairPlateWidth, PairPedestalMeshPath);

        var gridFloor = SampleMaterial("LitGridSample");
        var noise = SampleMaterial("LitNoiseSample");
        var lit = SampleMaterial("LitSample");
        var foliage = SampleMaterial("LitFoliageSample");
        var ripple = SampleMaterial("LitRippleSample");
        var refraction = SampleMaterial("LitRefractionSample");
        var water = SampleMaterial("LitWaterSample");
        var baked = SampleMaterial("LitBakedSample");
        var mandelbox = SampleMaterial("LitMandelboxSample");
        var marble = SubAssetMaterial(MarbleShaderPath);
        var hologram = SampleMaterial("UnlitHologramSample");
        var vertexColor = SampleMaterial("UnlitVertexColorSample");
        var nodes = SampleMaterial("LitNodeLibrarySample");
        var outline = SampleMaterial("UnlitOutlineSample");
        var skybox = SampleMaterial("SkyboxSample");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        var placards = new List<(string Sample, string Also, GameObject Target, Vector3? At)>();
        void Placard(string sample, GameObject target, Vector3? at = null, string also = null) =>
            placards.Add((sample, also, target, at));

        var plane = Primitive(PrimitiveType.Plane, "Ground (Lit Grid)", gridFloor);
        plane.transform.localScale = new Vector3(2f, 1f, 2f);
        const float back = 2.2f;
        const float front = -1.6f;

        const float captionBack = 1.43f;
        const float captionFront = -2.35f;
        const float captionApron = -3.35f;
        const float col0 = -3.12f, col1 = -1.56f, col2 = 0f, col3 = 1.56f, col4 = 3.12f, col5 = 4.68f;
        Vector3 At(float x, float z) => new Vector3(x, 0.01f, z);

        Placard("LitGridSample", plane, At(col1, captionApron));

        const float fractalSize = 0.95f;
        const float fractalLift = 0.005f;
        var fractal = Primitive(PrimitiveType.Cube, "Lit Mandelbox", mandelbox);
        fractal.transform.position = new Vector3(col0, fractalLift + fractalSize * 0.5f, back);
        fractal.transform.localScale = Vector3.one * fractalSize;
        Placard("LitMandelboxSample", OnPodium(fractal, marble), At(col0, captionBack));

        var wanted = new HashSet<string>();
        var textured = TexturedMaterial(SampleMaterial("LitTexturedSample").shader, BuildTextures());
        wanted.Add(textured.name);

        var chart = BuildLitChart(lit.shader, wanted);
        chart.transform.position = new Vector3(col1, 0f, back);
        Placard("LitSample", OnPodium(chart, marble), At(col1, captionBack));

        var pane = Primitive(PrimitiveType.Quad, "Lit Node Library", nodes);
        pane.transform.position = new Vector3(col2, 0.475f, back);
        pane.transform.localScale = new Vector3(0.95f, 0.95f, 1f);
        Placard("LitNodeLibrarySample", OnPodium(pane, marble), At(col2, captionBack));

        var clump = new GameObject("Lit Foliage");
        clump.transform.position = new Vector3(col3, 0f, back);
        OnPodium(clump, marble);

        var unbatched = new HashSet<GameObject>();

        var plants = new (float X, float Z, float Scale, float Yaw)[]
        {
            (0.00f, 0.04f, 1.00f, 18f),
            (-0.27f, -0.19f, 0.74f, -37f),
            (0.28f, -0.15f, 0.68f, 63f),
            (-0.19f, 0.25f, 0.58f, 104f),
            (0.23f, 0.27f, 0.52f, -71f),
        };

        foreach (var (x, z, scale, yaw) in plants)
        {
            var plant = new GameObject("Plant");
            plant.transform.SetParent(clump.transform, false);
            plant.transform.localPosition = new Vector3(x, 0f, z);
            plant.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            plant.transform.localScale = Vector3.one * scale;

            for (var i = 0; i < 2; i++)
            {
                var card = Primitive(PrimitiveType.Quad, "Card" + i, foliage);
                card.transform.SetParent(plant.transform, false);
                card.transform.localPosition = new Vector3(0f, 0.58f, 0f);
                card.transform.localRotation = Quaternion.Euler(0f, 35f + i * 90f, 0f);
                card.transform.localScale = new Vector3(1.15f, 1.15f, 1f);
                card.GetComponent<MeshRenderer>().receiveShadows = false;
                unbatched.Add(card);
            }
        }
        Placard("LitFoliageSample", clump, At(col3, captionBack));

        var cornell = BuildCornellBox(baked,
            Tinted(baked, "Lit Baked (Red Wall)", new Color(0.60f, 0.09f, 0.08f)),
            Tinted(baked, "Lit Baked (Green Wall)", new Color(0.11f, 0.46f, 0.13f)));
        cornell.transform.position = new Vector3(col4, 0f, back);
        Placard("LitBakedSample", OnPodium(cornell, marble), At(col4, captionBack));

        var outlined = new GameObject("Unlit Outline");
        outlined.transform.position = new Vector3(col0, 0.5f + outline.GetFloat("_Width"), front);
        var shell = Primitive(PrimitiveType.Sphere, "Shell", outline);
        shell.transform.SetParent(outlined.transform, false);
        var inner = Primitive(PrimitiveType.Sphere, "Inner", SubAssetMaterial(OutlineFillShaderPath));
        inner.transform.SetParent(outlined.transform, false);
        Placard("UnlitOutlineSample", OnPodium(outlined, marble), At(col0, captionFront));

        var crate = Primitive(PrimitiveType.Cube, "Lit Textured", textured);
        crate.transform.position = new Vector3(col5, 0.47f, back);
        crate.transform.localScale = Vector3.one * 0.94f;
        Placard("LitTexturedSample", OnPodium(crate, marble), At(col5, captionBack));

        var ripples = new GameObject("Lit Ripple");
        ripples.transform.position = new Vector3(col5, 0f, front);
        OnPodium(ripples, marble);
        Basin(ripples, marble);

        var wave = GridObject("Surface", grid, ripple);
        wave.transform.SetParent(ripples.transform, false);
        wave.transform.localPosition = new Vector3(0f, BasinLevel, 0f);
        wave.transform.localScale = new Vector3(BasinInner * 0.5f, 0.6f, BasinInner * 0.5f);
        Placard("LitRippleSample", ripples, At(col5, captionFront));

        var glassBall = Sphere("Lit Refraction", refraction, col1, front);
        glassBall.transform.localRotation = Quaternion.Euler(-11.324f, -108.575f, 61.292f);
        unbatched.Add(glassBall);
        Placard("LitRefractionSample", OnPodium(glassBall, marble), At(col1, captionFront));

        var pool = new GameObject("Lit Water");
        pool.transform.position = new Vector3(col2, 0f, front);
        OnPodium(pool, marble);
        Basin(pool, marble);

        var rock = Primitive(PrimitiveType.Sphere, "Rock (Lit Noise)", noise);
        rock.transform.SetParent(pool.transform, false);
        rock.transform.localPosition = new Vector3(0f, 0.25f, 0f);
        rock.transform.localScale = Vector3.one * 0.5f;
        var surface = GridObject("Surface", grid, water);
        surface.transform.SetParent(pool.transform, false);
        surface.transform.localPosition = new Vector3(0f, BasinLevel, 0f);
        surface.transform.localScale = new Vector3(BasinInner * 0.5f, 1f, BasinInner * 0.5f);
        Placard("LitWaterSample", pool, At(col2, captionFront), also: "LitNoiseSample");

        var projector = new GameObject("Unlit Hologram");
        projector.transform.position = new Vector3(col3, 0f, front);
        OnPodium(projector, marble);

        var emitter = Primitive(PrimitiveType.Cylinder, "Emitter", marble);
        emitter.transform.SetParent(projector.transform, false);
        emitter.transform.localPosition = new Vector3(0f, 0.02f, 0f);
        emitter.transform.localScale = new Vector3(0.42f, 0.02f, 0.42f);

        var globe = Primitive(PrimitiveType.Sphere, "Globe", hologram);
        globe.transform.SetParent(projector.transform, false);
        globe.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        globe.transform.localScale = Vector3.one * 0.76f;
        Placard("UnlitHologramSample", projector, At(col3, captionFront));

        var colors = GridObject("Unlit Vertex Color", colorCube, vertexColor);
        colors.transform.position = new Vector3(col4, 0.37f, front);
        colors.transform.localScale = Vector3.one * 0.5f;
        Placard("UnlitVertexColorSample", OnPodium(colors, marble), At(col4, captionFront));

        var camera = Camera.main;
        if (camera != null)
        {
            camera.transform.position = new Vector3(0.78f, 3.7f, -6.14f);
            camera.transform.rotation = Quaternion.Euler(34f, 0f, 0f);
            camera.clearFlags = CameraClearFlags.Skybox;
        }

        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type != LightType.Directional) continue;
            light.transform.rotation = Quaternion.Euler(38f, -35f, 0f);
            light.intensity = 1.4f;
        }

        RenderSettings.skybox = skybox;

        var sky = new GameObject("Skybox");
        sky.transform.position = new Vector3(col4, 0f, captionApron);
        Placard("SkyboxSample", sky, At(col4, captionApron));

        PruneMaterials(wanted);
        BuildLabels(placards, pedestalMesh, pairMesh, marble, camera);
        BuildReflectionProbe();
        BuildPostProcessing(camera);
        MarkStatic(unbatched);

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();

        Bake();

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log($"[SurfaceHLSL] Rebuilt {ScenePath}");
    }

    private static GameObject BuildCornellBox(Material white, Material red, Material green)
    {
        var box = new GameObject("Lit Baked");
        box.transform.localScale = Vector3.one * CornerScale;

        const float half = 0.75f;
        const float height = 1.5f;
        const float wall = 0.05f;
        const float lift = 0.01f;

        var floor = lift + wall;
        var ceiling = floor + height;
        var span = half * 2f + wall * 2f;

        var hidden = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        Slab(box, white, "Floor", new Vector3(0f, lift + wall * 0.5f, 0f), new Vector3(span, wall, span));
        Slab(box, white, "Ceiling", new Vector3(0f, ceiling + wall * 0.5f, 0f), new Vector3(span, wall, span), hidden);
        Slab(box, white, "Back", new Vector3(0f, floor + height * 0.5f, half + wall * 0.5f), new Vector3(span, height, wall));
        Slab(box, white, "Front", new Vector3(0f, floor + height * 0.5f, -(half + wall * 0.5f)), new Vector3(span, height, wall), hidden);
        Slab(box, red, "Left Wall", new Vector3(-(half + wall * 0.5f), floor + height * 0.5f, 0f), new Vector3(wall, height, half * 2f));
        Slab(box, green, "Right Wall", new Vector3(half + wall * 0.5f, floor + height * 0.5f, 0f), new Vector3(wall, height, half * 2f));

        Block(box, white, "Tall Block", new Vector3(-0.28f, floor, 0.2f), new Vector3(0.42f, 0.82f, 0.42f), 17f);
        Block(box, white, "Short Block", new Vector3(0.3f, floor, -0.26f), new Vector3(0.46f, 0.4f, 0.46f), -19f);

        var lamp = new GameObject("Baked Area Light");
        lamp.transform.SetParent(box.transform, false);
        lamp.transform.localPosition = new Vector3(0f, ceiling - 0.03f, 0f);
        lamp.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        var light = lamp.AddComponent<Light>();
        light.type = LightType.Rectangle;
        light.lightmapBakeType = LightmapBakeType.Baked;
        light.color = new Color(1f, 0.94f, 0.86f);
        light.shadows = LightShadows.Soft;
        light.areaSize = new Vector2(0.62f, 0.5f) * CornerScale;
        light.intensity = 140f * CornerScale * CornerScale;
        light.range = 3.2f * CornerScale;

        return box;
    }

    private static void Slab(GameObject parent, Material material, string name, Vector3 center, Vector3 size,
        UnityEngine.Rendering.ShadowCastingMode shadows = UnityEngine.Rendering.ShadowCastingMode.On)
    {
        var slab = Primitive(PrimitiveType.Cube, name, material);
        slab.transform.SetParent(parent.transform, false);
        slab.transform.localPosition = center;
        slab.transform.localScale = size;
        slab.GetComponent<MeshRenderer>().shadowCastingMode = shadows;
        GameObjectUtility.SetStaticEditorFlags(slab, StaticEditorFlags.ContributeGI);
    }

    private static void Block(GameObject parent, Material material, string name, Vector3 at, Vector3 size, float yaw)
    {
        var block = Primitive(PrimitiveType.Cube, name, material);
        block.transform.SetParent(parent.transform, false);
        block.transform.localPosition = at + new Vector3(0f, size.y * 0.5f, 0f);
        block.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        block.transform.localScale = size;
        GameObjectUtility.SetStaticEditorFlags(block, StaticEditorFlags.ContributeGI);
    }

    private static Material Tinted(Material source, string name, Color color)
    {
        var material = new Material(source) { name = name };
        material.SetColor("_BaseColor", color);
        return material;
    }

    private static readonly Vector2 PlateSize = new Vector2(0.88f, 0.48f);

    private const float PairPlateWidth = 1.5f;

    private const float PlateTilt = 35f;

    private const float PedestalFront = 0.09f;
    private const float PedestalBase = 0.035f;
    private const float PanelInset = 0.012f;
    private static float PedestalSlope => PlateSize.y + 0.04f;
    private static float PedestalRun => PedestalSlope * Mathf.Sin(PlateTilt * Mathf.Deg2Rad);
    private static float PedestalRise => PedestalSlope * Mathf.Cos(PlateTilt * Mathf.Deg2Rad);

    private static void BuildLabels(List<(string Sample, string Also, GameObject Target, Vector3? At)> placards,
        Mesh pedestal, Mesh pairPedestal, Material plate, Camera camera)
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var root = new GameObject("Labels");
        var glyphs = CaptionMaterial(font);

        foreach (var (sample, also, target, at) in placards)
        {
            var bounds = WorldBounds(target);
            var position = at ?? new Vector3(bounds.center.x, 0.01f, bounds.min.z - 0.52f);

            var pair = also != null;
            var (name, summary) = Intent(sample, pair ? 20 : 24);
            var (secondName, secondSummary) = pair ? Intent(also, 20) : (null, null);

            var plinth = new GameObject($"Placard ({target.name})");
            plinth.transform.SetParent(root.transform, false);
            plinth.transform.position = position;

            plinth.transform.localScale = Vector3.one;

            var stand = GridObject("Stand", pair ? pairPedestal : pedestal, plate);
            stand.transform.SetParent(plinth.transform, false);

            var face = new GameObject("Face");
            face.transform.SetParent(plinth.transform, false);
            face.transform.localPosition = new Vector3(0f, PedestalBase + PedestalFront, -PedestalRun * 0.5f);
            face.transform.localRotation = Quaternion.Euler(PlateTilt, 0f, 0f);

            var ink = new Color(0.13f, 0.15f, 0.20f);

            var title = pair ? $"{name}  +  {secondName}" : name;
            var rule = Rule(font, pair ? 19 : 11);
            var heading = Caption(face, font, glyphs, $"{title}\n{rule}", 0.016f, ink, 0.55f);
            var body = Caption(face, font, glyphs, summary, 0.0105f, ink * 1.35f);
            var second = pair ? Caption(face, font, glyphs, secondSummary, 0.0105f, ink * 1.35f) : null;

            const float gap = -0.011f;
            var top = PlateSize.y - 0.05f;
            var lift = PanelInset - 0.004f;
            heading.transform.localPosition = new Vector3(0f, top, lift);
            var column = pair ? PairPlateWidth * 0.25f : 0f;
            var bodyTop = top - LocalHeight(heading) - gap;
            body.transform.localPosition = new Vector3(-column, bodyTop, lift);
            if (second != null) second.transform.localPosition = new Vector3(column, bodyTop, lift);
        }
    }

    private static Material CaptionMaterial(Font font)
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(CaptionShaderPath);
        if (shader == null)
        {
            throw new System.InvalidOperationException($"No shader at {CaptionShaderPath}. Did the import fail?");
        }

        return new Material(shader)
        {
            name = "Caption Text",
            mainTexture = font.material.mainTexture,
        };
    }

    private static GameObject Caption(GameObject parent, Font font, Material glyphs, string content,
        float size, Color ink, float lineSpacing = 1f)
    {
        var caption = new GameObject(content.Split('\n')[0]);
        caption.transform.SetParent(parent.transform, false);

        var text = caption.AddComponent<TextMesh>();
        text.font = font;
        text.fontSize = 64;
        text.characterSize = size;
        text.lineSpacing = lineSpacing;
        text.alignment = TextAlignment.Center;
        text.anchor = TextAnchor.UpperCenter;
        text.color = ink;
        text.text = content;
        var renderer = caption.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = glyphs;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return caption;
    }

    private static string Rule(Font font, int length) =>
        new string(font.HasCharacter('─') ? '─' : '-', length);

    private static float LocalHeight(GameObject caption) =>
        caption.GetComponent<Renderer>().bounds.size.y;

    private static Bounds WorldBounds(GameObject target)
    {
        var renderers = target.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return new Bounds(target.transform.position, Vector3.zero);

        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    private static (string Name, string Summary) Intent(string sample, int wrap)
    {
        var lines = File.ReadAllLines($"{ShaderDir}/{sample}.surfacehlsl");

        var name = lines.FirstOrDefault(l => l.StartsWith("@SHADER"))?.Split('/').Last().Trim() ?? sample;

        var at = System.Array.FindIndex(lines, l => l.StartsWith("@DESCRIPTION"));
        if (at < 0 || at + 1 >= lines.Length)
        {
            Debug.LogWarning($"[SurfaceHLSL] {sample} has no @DESCRIPTION; its placard will be blank.");
            return (name, string.Empty);
        }

        var inline = lines[at].Substring("@DESCRIPTION".Length).Trim();
        return (name, Wrap(inline.Length > 0 ? inline : lines[at + 1].Trim(), wrap));
    }

    private static string Wrap(string text, int width)
    {
        var lines = new List<string>();
        var line = new System.Text.StringBuilder();
        foreach (var word in text.Split(' '))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > width)
            {
                lines.Add(line.ToString());
                line.Clear();
            }
            if (line.Length > 0) line.Append(' ');
            line.Append(word);
        }
        if (line.Length > 0) lines.Add(line.ToString());
        return string.Join("\n", lines);
    }

    private static void BuildReflectionProbe()
    {
        var probe = new GameObject("Reflection Probe").AddComponent<ReflectionProbe>();
        probe.transform.position = new Vector3(0f, 1.8f, -0.4f);
        probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Baked;
        probe.clearFlags = UnityEngine.Rendering.ReflectionProbeClearFlags.Skybox;
        probe.size = new Vector3(11f, 5f, 8.5f);
        probe.resolution = 128;
        probe.hdr = true;
        probe.boxProjection = false;
        probe.shadowDistance = 30f;
    }

    private const string PostProfilePath = SamplesDir + "/Scene/SurfaceHlslSamplesPost.asset";

    private static void BuildPostProcessing(Camera camera)
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, PostProfilePath);
        }

        foreach (var component in profile.components.ToArray())
        {
            profile.components.Remove(component);
            AssetDatabase.RemoveObjectFromAsset(component);
            Object.DestroyImmediate(component, true);
        }

        T Override<T>() where T : VolumeComponent
        {
            var component = profile.Add<T>();
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }

        var tonemapping = Override<Tonemapping>();
        tonemapping.mode.overrideState = true;
        tonemapping.mode.value = TonemappingMode.ACES;

        var grading = Override<ColorAdjustments>();
        grading.postExposure.overrideState = true;
        grading.postExposure.value = 0.75f;
        grading.saturation.overrideState = true;
        grading.saturation.value = 20f;

        var bloom = Override<Bloom>();
        bloom.threshold.overrideState = true;
        bloom.threshold.value = 1.15f;
        bloom.intensity.overrideState = true;
        bloom.intensity.value = 0.12f;
        bloom.scatter.overrideState = true;
        bloom.scatter.value = 0.6f;

        profile.isDirty = true;
        EditorUtility.SetDirty(profile);

        var volume = new GameObject("Post Processing").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 0f;
        volume.sharedProfile = profile;

        if (camera != null)
        {
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.TemporalAntiAliasing;
            data.taaSettings.quality = TemporalAAQuality.High;
        }

        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline
            && pipeline.colorGradingMode != ColorGradingMode.HighDynamicRange)
        {
            pipeline.colorGradingMode = ColorGradingMode.HighDynamicRange;
            EditorUtility.SetDirty(pipeline);
            Debug.Log($"[SurfaceHLSL] Set {AssetDatabase.GetAssetPath(pipeline)} to HDR color grading.");
        }
    }

    private static void MarkStatic(HashSet<GameObject> unbatched)
    {
        const StaticEditorFlags shared = StaticEditorFlags.OccluderStatic
            | StaticEditorFlags.OccludeeStatic
            | StaticEditorFlags.ReflectionProbeStatic;

        var marked = 0;
        var loose = 0;
        foreach (var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            var flags = shared;
            if (unbatched.Contains(filter.gameObject)) loose++;
            else flags |= StaticEditorFlags.BatchingStatic;

            var already = GameObjectUtility.GetStaticEditorFlags(filter.gameObject);
            GameObjectUtility.SetStaticEditorFlags(filter.gameObject, already | flags);
            marked++;
        }

        Debug.Log($"[SurfaceHLSL] Marked {marked} meshes static, {loose} of them left unbatched.");
    }

    private static void Bake()
    {
        var settings = new LightingSettings
        {
            name = "SurfaceHlslSamplesBake",
            lightmapper = LightingSettings.Lightmapper.ProgressiveGPU,
            lightmapResolution = 60f,
            lightmapPadding = 2,
            lightmapMaxSize = 512,
            directSampleCount = 64,
            indirectSampleCount = 512,
            maxBounces = 3,
            ao = false,
            filteringMode = LightingSettings.FilterMode.Auto,
        };
        Lightmapping.lightingSettings = settings;

        Debug.Log("[SurfaceHLSL] Baking the sample scene's lightmap…");
        if (!Lightmapping.Bake())
        {
            Debug.LogWarning("[SurfaceHLSL] The bake did not complete. The Lit Baked corner will be dark.");
        }
    }

    private static Material SampleMaterial(string sampleName) =>
        SubAssetMaterial($"{ShaderDir}/{sampleName}.surfacehlsl");

    private static Material SubAssetMaterial(string path)
    {
        var material = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().FirstOrDefault();
        if (material == null)
        {
            throw new System.InvalidOperationException($"No sub-asset Material in {path}. Did the import fail?");
        }
        return material;
    }

    private const string MaterialDir = SamplesDir + "/Materials";
    private const string TextureDir = SamplesDir + "/Textures";

    private static (Texture2D Albedo, Texture2D Normal, Texture2D Gloss, Texture2D Emission) BuildTextures()
    {
        if (!AssetDatabase.IsValidFolder(TextureDir)) AssetDatabase.CreateFolder(SamplesDir, "Textures");

        const int size = 512;
        const int tiles = 8;
        const float dome = 0.86f;

        var hue = new float[tiles, tiles];
        var shade = new float[tiles, tiles];
        var metal = new float[tiles, tiles];
        var polish = new float[tiles, tiles];
        float TileHash(int tx, int ty, int salt) =>
            Mathf.Abs(Mathf.Sin((tx + 1) * 12.9898f + (ty + 1) * 78.233f + (salt + 1) * 37.719f) * 43758.5453f) % 1f;

        for (var ty = 0; ty < tiles; ty++)
        {
            for (var tx = 0; tx < tiles; tx++)
            {
                hue[tx, ty] = TileHash(tx, ty, 0);
                shade[tx, ty] = Mathf.Lerp(0.62f, 0.9f, TileHash(tx, ty, 3));
                metal[tx, ty] = TileHash(tx, ty, 1) < 0.5f ? 0f : 1f;
                polish[tx, ty] = Mathf.Lerp(0.18f, 0.95f, TileHash(tx, ty, 2));
            }
        }

        var albedo = new Texture2D(size, size, TextureFormat.RGBA32, true);
        var normal = new Texture2D(size, size, TextureFormat.RGBA32, true);
        var gloss = new Texture2D(size, size, TextureFormat.RGBA32, true);
        var emission = new Texture2D(size, size, TextureFormat.RGBA32, true);
        var mortar = new Color(0.22f, 0.21f, 0.20f);

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var u = (x + 0.5f) / size * tiles;
                var v = (y + 0.5f) / size * tiles;
                var tx = Mathf.Clamp((int)u, 0, tiles - 1);
                var ty = Mathf.Clamp((int)v, 0, tiles - 1);

                var du = (u - tx - 0.5f) * 2f / dome;
                var dv = (v - ty - 0.5f) * 2f / dome;
                var radius = Mathf.Sqrt(du * du + dv * dv);
                var face = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 0.965f, radius));

                var tile = Color.HSVToRGB(hue[tx, ty], 0.62f, shade[tx, ty]);
                albedo.SetPixel(x, y, Color.Lerp(mortar, tile, face));

                var slope = radius >= 1f
                    ? Vector3.forward
                    : new Vector3(du, dv, Mathf.Sqrt(Mathf.Max(0f, 1f - radius * radius))).normalized;
                normal.SetPixel(x, y, new Color(slope.x * 0.5f + 0.5f, slope.y * 0.5f + 0.5f, slope.z * 0.5f + 0.5f, 1f));

                gloss.SetPixel(x, y, new Color(
                    face > 0.5f ? metal[tx, ty] : 0f,
                    0f, 0f,
                    Mathf.Lerp(0.14f, polish[tx, ty], face)));

                var ring = Mathf.Clamp01(Mathf.InverseLerp(1.30f, 1.02f, radius)) * (1f - face);
                emission.SetPixel(x, y, new Color(ring, ring, ring, 1f));
            }
        }

        return (WriteTexture(albedo, "SampleTiles", true, false),
                WriteTexture(normal, "SampleTilesNormal", false, true),
                WriteTexture(gloss, "SampleTilesGloss", false, false, keepAlpha: true),
                WriteTexture(emission, "SampleTilesEmission", false, false));
    }
    private static Texture2D WriteTexture(Texture2D pixels, string name, bool sRGB, bool isNormalMap,
        bool keepAlpha = false)
    {
        pixels.Apply();
        var path = $"{TextureDir}/{name}.png";
        File.WriteAllBytes(path, pixels.EncodeToPNG());
        Object.DestroyImmediate(pixels);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(path) is TextureImporter importer)
        {
            importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = sRGB;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.mipmapEnabled = true;
            if (keepAlpha)
            {
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
            }
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static GameObject BuildLitChart(Shader shader, HashSet<string> wanted)
    {
        if (!AssetDatabase.IsValidFolder(MaterialDir)) AssetDatabase.CreateFolder(SamplesDir, "Materials");

        const int steps = 6;
        const float step = 0.126f;
        const float ball = 0.105f;
        const float apron = step * 1.5f;

        var chart = new GameObject("Lit");
        var neutral = new Color(0.72f, 0.70f, 0.67f);
        var colors = new (string Name, Color Value)[]
        {
            ("White", new Color(0.90f, 0.90f, 0.89f)),
            ("Grey", new Color(0.50f, 0.50f, 0.51f)),
            ("Black", new Color(0.05f, 0.05f, 0.06f)),
            ("Red", new Color(0.62f, 0.16f, 0.14f)),
            ("Green", new Color(0.18f, 0.48f, 0.24f)),
            ("Blue", new Color(0.16f, 0.28f, 0.62f)),
        };

        var back = apron + (steps - 1) * step;

        void Bead(Material material, int column, float z)
        {
            wanted.Add(material.name);
            var sphere = Primitive(PrimitiveType.Sphere, material.name, material);
            sphere.transform.SetParent(chart.transform, false);
            sphere.transform.localPosition = new Vector3(
                (column - (steps - 1) * 0.5f) * step,
                ball * 0.5f + 0.002f,
                z - back * 0.5f);
            sphere.transform.localScale = Vector3.one * ball;
        }

        for (var column = 0; column < steps; column++)
        {
            Bead(ChartMaterial(shader, $"Lit Color {colors[column].Name}", colors[column].Value, 0f, 0.6f),
                column, 0f);

            for (var row = 0; row < steps; row++)
            {
                var smoothness = column / (float)(steps - 1);
                var metallic = row / (float)(steps - 1);
                var name = $"Lit Metallic {Mathf.RoundToInt(metallic * 100f):000}"
                         + $" Smoothness {Mathf.RoundToInt(smoothness * 100f):000}";
                Bead(ChartMaterial(shader, name, neutral, metallic, smoothness), column, apron + row * step);
            }
        }

        return chart;
    }

    private static void PruneMaterials(HashSet<string> wanted)
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { MaterialDir }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (!wanted.Contains(Path.GetFileNameWithoutExtension(path))) AssetDatabase.DeleteAsset(path);
        }
    }

    private static Material TexturedMaterial(Shader shader,
        (Texture2D Albedo, Texture2D Normal, Texture2D Gloss, Texture2D Emission) maps)
    {
        const string path = MaterialDir + "/Lit Textured.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            AssetDatabase.CreateAsset(new Material(shader), path);
            material = AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        material.shader = shader;
        material.SetTexture("_BaseMap", maps.Albedo);
        material.SetTexture("_BumpMap", maps.Normal);
        material.SetTexture("_MetallicGlossMap", maps.Gloss);
        material.SetTexture("_EmissionMap", maps.Emission);
        material.SetTextureScale("_BaseMap", Vector2.one);
        material.SetFloat("_BumpScale", 1f);
        material.SetColor("_EmissionColor", new Color(0.20f, 0.62f, 0.72f) * 0.55f);
        material.SetFloat("_Metallic", 1f);
        material.SetFloat("_Smoothness", 1f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material ChartMaterial(Shader shader, string name, Color color, float metallic, float smoothness)
    {
        var path = $"{MaterialDir}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            AssetDatabase.CreateAsset(new Material(shader), path);
            material = AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        material.shader = shader;
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(material);
        return material;
    }

    private const float BasinOuter = 0.97f;
    private const float BasinWall = 0.035f;
    private const float BasinDepth = 0.26f;
    private const float BasinLevel = 0.22f;
    private static float BasinInner => BasinOuter - BasinWall * 2f;

    private static void Basin(GameObject exhibit, Material stone)
    {
        for (var i = 0; i < 4; i++)
        {
            var acrossX = i < 2;
            var side = i % 2 == 0 ? 1f : -1f;
            var offset = (BasinOuter - BasinWall) * 0.5f * side;
            var wall = Primitive(PrimitiveType.Cube, "Basin Wall " + i, stone);
            wall.transform.SetParent(exhibit.transform, false);
            wall.transform.localPosition = new Vector3(acrossX ? offset : 0f, BasinDepth * 0.5f, acrossX ? 0f : offset);
            wall.transform.localScale = acrossX
                ? new Vector3(BasinWall, BasinDepth, BasinOuter)
                : new Vector3(BasinInner, BasinDepth, BasinWall);
        }
    }

    private static GameObject OnPodium(GameObject exhibit, Material plinth)
    {
        const float cap = 0.035f;
        var at = exhibit.transform.position;
        var parent = exhibit.transform.parent;

        var body = Primitive(PrimitiveType.Cube, exhibit.name + " Podium", plinth);
        body.transform.position = new Vector3(at.x, (PodiumHeight - cap) * 0.5f, at.z);
        body.transform.localScale = new Vector3(PodiumSize.x, PodiumHeight - cap, PodiumSize.y);
        body.transform.SetParent(parent, true);

        var top = Primitive(PrimitiveType.Cube, "Cap", plinth);
        top.transform.position = new Vector3(at.x, PodiumHeight - cap * 0.5f, at.z);
        top.transform.localScale = new Vector3(PodiumSize.x + 0.07f, cap, PodiumSize.y + 0.07f);
        top.transform.SetParent(body.transform, true);

        exhibit.transform.position = at + Vector3.up * PodiumHeight;
        return exhibit;
    }

    private static GameObject Sphere(string name, Material material, float x, float z)
    {
        var go = Primitive(PrimitiveType.Sphere, name, material);
        go.transform.position = new Vector3(x, 0.5f, z);
        return go;
    }

    private static GameObject Primitive(PrimitiveType type, string name, Material material)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (go.TryGetComponent<Collider>(out var collider)) Object.DestroyImmediate(collider);
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    private static GameObject GridObject(string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    private static Mesh BuildGridMesh()
    {
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder(SamplesDir, "Meshes");

        const int n = GridDivisions + 1;
        var vertices = new Vector3[n * n];
        var normals = new Vector3[n * n];
        var tangents = new Vector4[n * n];
        var uv = new Vector2[n * n];

        for (var y = 0; y < n; y++)
        {
            for (var x = 0; x < n; x++)
            {
                var u = x / (float)GridDivisions;
                var v = y / (float)GridDivisions;
                var i = y * n + x;
                vertices[i] = new Vector3(u * 2f - 1f, 0f, v * 2f - 1f);
                normals[i] = Vector3.up;
                tangents[i] = new Vector4(1f, 0f, 0f, 1f);
                uv[i] = new Vector2(u, v);
            }
        }

        var triangles = new List<int>(GridDivisions * GridDivisions * 6);
        for (var y = 0; y < GridDivisions; y++)
        {
            for (var x = 0; x < GridDivisions; x++)
            {
                var i = y * n + x;
                triangles.Add(i);
                triangles.Add(i + n);
                triangles.Add(i + n + 1);
                triangles.Add(i);
                triangles.Add(i + n + 1);
                triangles.Add(i + 1);
            }
        }

        var mesh = new Mesh { name = "SampleGrid" };
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.tangents = tangents;
        mesh.uv = uv;
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();

        AssetDatabase.CreateAsset(mesh, GridMeshPath);
        return AssetDatabase.LoadAssetAtPath<Mesh>(GridMeshPath);
    }

    private static Mesh BuildPedestalMesh(float plateWidth, string path)
    {
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder(SamplesDir, "Meshes");

        var run = PedestalRun;
        var halfWidth = (plateWidth + 0.08f) * 0.5f;
        var foot = PedestalBase;
        var front = foot + PedestalFront;
        var back = front + PedestalRise;
        var zFront = -run * 0.5f;
        var zBack = run * 0.5f;

        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var triangles = new List<int>();

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var start = vertices.Count;
            var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            foreach (var corner in new[] { a, b, c, d })
            {
                vertices.Add(corner);
                normals.Add(normal);
            }
            triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
        }

        void Box(float x0, float x1, float y0, float y1, float z0, float z1)
        {
            Quad(new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0));
            Quad(new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1));
            Quad(new Vector3(x0, y0, z0), new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0));
            Quad(new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1));
            Quad(new Vector3(x0, y0, z1), new Vector3(x0, y1, z1), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0));
            Quad(new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1));
        }

        Vector3 L(float y, float z) => new Vector3(-halfWidth, y, z);
        Vector3 R(float y, float z) => new Vector3(halfWidth, y, z);

        Box(-halfWidth - 0.05f, halfWidth + 0.05f, 0f, foot, zFront - 0.05f, zBack + 0.05f);

        Quad(L(foot, zFront), L(front, zFront), R(front, zFront), R(foot, zFront));
        Quad(R(foot, zBack), R(back, zBack), L(back, zBack), L(foot, zBack));
        Quad(L(foot, zBack), L(back, zBack), L(front, zFront), L(foot, zFront));
        Quad(R(foot, zFront), R(front, zFront), R(back, zBack), R(foot, zBack));

        var along = new Vector3(0f, PedestalRise, run).normalized;
        var outward = new Vector3(0f, run, -PedestalRise).normalized;
        var origin = new Vector3(0f, front, zFront);
        Vector3 OnFace(float across, float up, float depth) =>
            origin + new Vector3(across, 0f, 0f) + along * up - outward * depth;

        var slope = PedestalSlope;
        const float border = 0.05f;
        var inner = halfWidth - border;

        Quad(OnFace(-halfWidth, 0f, 0f), OnFace(-inner, border, 0f), OnFace(inner, border, 0f), OnFace(halfWidth, 0f, 0f));
        Quad(OnFace(halfWidth, slope, 0f), OnFace(inner, slope - border, 0f), OnFace(-inner, slope - border, 0f), OnFace(-halfWidth, slope, 0f));
        Quad(OnFace(-halfWidth, slope, 0f), OnFace(-inner, slope - border, 0f), OnFace(-inner, border, 0f), OnFace(-halfWidth, 0f, 0f));
        Quad(OnFace(halfWidth, 0f, 0f), OnFace(inner, border, 0f), OnFace(inner, slope - border, 0f), OnFace(halfWidth, slope, 0f));

        Quad(OnFace(-inner, border, 0f), OnFace(-inner, border, PanelInset), OnFace(inner, border, PanelInset), OnFace(inner, border, 0f));
        Quad(OnFace(inner, slope - border, 0f), OnFace(inner, slope - border, PanelInset), OnFace(-inner, slope - border, PanelInset), OnFace(-inner, slope - border, 0f));
        Quad(OnFace(-inner, slope - border, 0f), OnFace(-inner, slope - border, PanelInset), OnFace(-inner, border, PanelInset), OnFace(-inner, border, 0f));
        Quad(OnFace(inner, border, 0f), OnFace(inner, border, PanelInset), OnFace(inner, slope - border, PanelInset), OnFace(inner, slope - border, 0f));
        Quad(OnFace(-inner, border, PanelInset), OnFace(-inner, slope - border, PanelInset), OnFace(inner, slope - border, PanelInset), OnFace(inner, border, PanelInset));

        var mesh = new Mesh { name = Path.GetFileNameWithoutExtension(path) };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();

        AssetDatabase.CreateAsset(mesh, path);
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
    }

    private static Mesh BuildColorCubeMesh()
    {
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder(SamplesDir, "Meshes");

        var primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var source = primitive.GetComponent<MeshFilter>().sharedMesh;
        var mesh = Object.Instantiate(source);
        Object.DestroyImmediate(primitive);

        mesh.name = "SampleColorCube";
        var vertices = mesh.vertices;
        var colors = new Color[vertices.Length];
        for (var i = 0; i < vertices.Length; i++)
        {
            colors[i] = new Color(vertices[i].x + 0.5f, vertices[i].y + 0.5f, vertices[i].z + 0.5f);
        }
        mesh.colors = colors;

        AssetDatabase.CreateAsset(mesh, ColorCubeMeshPath);
        return AssetDatabase.LoadAssetAtPath<Mesh>(ColorCubeMeshPath);
    }
}
