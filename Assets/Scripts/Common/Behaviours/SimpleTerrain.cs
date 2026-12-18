
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// Процедурный ландшафт: рельеф, море, 8 биомов, текстуры и трава.
/// Повесь на Terrain и жми Generate в инспекторе (работает в редакторе, без Play).
[RequireComponent(typeof(Terrain))]
public class SimpleTerrain : MonoBehaviour
{
    public int seed = 1;
    public int size = 1000;
    public int height = 250;
    public float hillScale = 3f;
    [Range(0f, 1f)] public float mountainAmount = 0.7f;
    [Range(0f, 1f)] public float seaLevel = 0.28f;
    public bool islandEdges = false;
    [Range(0.5f, 0.98f)] public float islandStart = 0.8f;
    public float moistureScale = 2.2f;

    [Header("Трава")]
    [Range(0f, 3f)] public float grassDensity = 1.4f;
    [Min(10f)] public float grassDrawDistance = 260f;

    [Header("Что генерировать")]
    public bool makeGrass = true;
    public bool makeFlowers = true;

    [Header("Материал террейна")]
    public Material terrainMaterial;
    public bool autoTerrainMaterial = false;

    [Header("Материалы земли")]
    public Material seabedMat;
    public Material sandMat;
    public Material meadowMat;
    public Material forestMat;
    public Material steppeMat;
    public Material dirtMat;
    public Material rockMat;
    public Material snowMat;

    [Header("Текстуры земли")]
    public Texture2D seabedTex;
    public Texture2D sandTex;
    public Texture2D meadowTex;
    public Texture2D forestTex;
    public Texture2D steppeTex;
    public Texture2D dirtTex;
    public Texture2D rockTex;
    public Texture2D snowTex;
    public float tileSize = 12f;

    [Header("Трава и цветы")]
    public Material grassMaterial;
    public Color grassColor = new Color(0.36f, 0.72f, 0.22f);
    public Texture2D grassTex;
    public Texture2D dryGrassTex;
    public Texture2D flowersTex;

    const int G = 1024;
    Vector2 moistOff, jitOff;

    const int SEABED = 0, SAND = 1, MEADOW = 2, FOREST = 3,
        STEPPE = 4, DIRT = 5, ROCK = 6, SNOW = 7;

    void OnValidate()
    {
        if (grassDrawDistance < 10f) grassDrawDistance = 10f;

        Terrain terrain = GetComponent<Terrain>();
        if (terrain != null)
            ApplyDrawDistances(terrain);
    }

    void ApplyDrawDistances(Terrain terrain)
    {
        terrain.detailObjectDensity = 1f;
        terrain.detailObjectDistance = grassDrawDistance;
    }

    [ContextMenu("Generate")]
    public void Generate()
    {
#if UNITY_EDITOR
        try { Build(); }
        finally { EditorUtility.ClearProgressBar(); }
#else
        Build();
#endif
    }

    static void Progress(string s, float p)
    {
#if UNITY_EDITOR
        EditorUtility.DisplayProgressBar("Генерация ландшафта", s, p);
#endif
    }

    void Build()
    {
        Terrain terrain = GetComponent<Terrain>();
        TerrainData td = terrain.terrainData;

#if UNITY_EDITOR
        if (!AssetDatabase.Contains(td))
        {
            EnsureFolder();
            string path = AssetDatabase.GenerateUniqueAssetPath(
                "Assets/GeneratedTerrain/" + terrain.name + "_TerrainData.asset");

            AssetDatabase.CreateAsset(td, path);
            terrain.terrainData = td;
            EditorUtility.SetDirty(terrain);
        }
#endif

        ApplyDrawDistances(terrain);

        var rnd0 = new System.Random(seed * 7 + 3);
        moistOff = new Vector2(rnd0.Next(0, 5000) / 5f, rnd0.Next(0, 5000) / 5f);
        jitOff = new Vector2(rnd0.Next(0, 5000) / 5f, rnd0.Next(0, 5000) / 5f);

        // 1. Рельеф
        Progress("Рельеф", 0.05f);
        td.heightmapResolution = 513;
        td.size = new Vector3(size, height, size);
        td.SetHeights(0, 0, GenHeights(td.heightmapResolution));

        // 2. Биомы
        Progress("Биомы", 0.2f);
        byte[,] B = new byte[G, G];

        for (int y = 0; y < G; y++)
            for (int x = 0; x < G; x++)
            {
                float nx = x / (G - 1f), ny = y / (G - 1f);
                float h = td.GetInterpolatedHeight(nx, ny) / height;
                float s = td.GetSteepness(nx, ny);
                float m = Moist(nx, ny);
                float jit = (Mathf.PerlinNoise(
                    nx * 30 + jitOff.x, ny * 30 + jitOff.y) - 0.5f) * 0.05f;

                B[y, x] = (byte)Biome(h + jit, m + jit, s);
            }

        // 3. Материалы и текстуры
        Progress("Текстуры", 0.4f);

        td.terrainLayers = new TerrainLayer[]
        {
            Layer("0_Seabed", seabedTex, seabedMat,
                MakeTex("seabed", new Color(.26f,.23f,.18f), new Color(.46f,.40f,.30f), 5, 40, 1f, false, 2.2f), 12),

            Layer("1_Sand", sandTex, sandMat,
                MakeTex("sand", new Color(.80f,.72f,.48f), new Color(.94f,.87f,.64f), 4, 30, 4f, false, 1.8f), 12),

            Layer("2_Meadow", meadowTex, meadowMat,
                MakeTex("meadow", new Color(.18f,.42f,.10f), new Color(.42f,.68f,.22f), 6, 60, .12f, false, 2.4f), 10),

            Layer("3_Forest", forestTex, forestMat,
                MakeTex("forest", new Color(.08f,.19f,.06f), new Color(.30f,.30f,.12f), 7, 50, .3f, false, 2.6f), 10),

            Layer("4_Steppe", steppeTex, steppeMat,
                MakeTex("steppe", new Color(.52f,.46f,.20f), new Color(.80f,.72f,.36f), 6, 60, .12f, false, 2.2f), 10),

            Layer("5_Dirt", dirtTex, dirtMat,
                MakeTex("dirt", new Color(.27f,.19f,.12f), new Color(.52f,.40f,.26f), 6, 35, 1f, false, 2.4f), 12),

            Layer("6_Rock", rockTex, rockMat,
                MakeTex("rock", new Color(.24f,.24f,.26f), new Color(.64f,.62f,.60f), 4, 20, 1f, true, 2.6f), 18),

            Layer("7_Snow", snowTex, snowMat,
                MakeTex("snow", new Color(.82f,.86f,.94f), new Color(1f,1f,1f), 4, 25, 1f, false, 1.4f), 16),
        };

        // 4. Раскраска
        Progress("Раскраска", 0.55f);
        td.alphamapResolution = G;

        float[,,] map = new float[G, G, 8];
        const int R = 2;
        float wgt = 1f / ((2 * R + 1) * (2 * R + 1));

        for (int y = 0; y < G; y++)
            for (int x = 0; x < G; x++)
                for (int dy = -R; dy <= R; dy++)
                {
                    int yy = Mathf.Clamp(y + dy, 0, G - 1);

                    for (int dx = -R; dx <= R; dx++)
                    {
                        int xx = Mathf.Clamp(x + dx, 0, G - 1);
                        map[y, x, B[yy, xx]] += wgt;
                    }
                }

        td.SetAlphamaps(0, 0, map);

        // 5. Трава и цветы
        Progress("Трава", 0.7f);
        ApplyGrassMaterialOverrides();

        Texture2D resolvedGrassTex = grassTex != null ? grassTex : BladeTex("GrassGreen", false);
        Texture2D resolvedDryTex = dryGrassTex != null ? dryGrassTex : BladeTex("GrassDry", false);
        Texture2D resolvedFlowerTex = flowersTex != null ? flowersTex : BladeTex("Flowers", true);

        Color healthyGreen = grassColor;
        Color dryGreen = new Color(
            Mathf.Clamp01(grassColor.r * 1.25f),
            Mathf.Clamp01(grassColor.g * 0.95f),
            Mathf.Clamp01(grassColor.b * 0.85f)
        );

        td.SetDetailResolution(G, 16);

        td.detailPrototypes = new DetailPrototype[]
        {
            new DetailPrototype
            {
                prototypeTexture = resolvedGrassTex,
                renderMode = DetailRenderMode.GrassBillboard,
                minWidth = 1.3f, maxWidth = 2.4f,
                minHeight = 0.9f, maxHeight = 1.8f,
                noiseSpread = 0.45f,
                healthyColor = healthyGreen,
                dryColor = dryGreen
            },

            new DetailPrototype
            {
                prototypeTexture = resolvedDryTex,
                renderMode = DetailRenderMode.GrassBillboard,
                minWidth = 1.2f, maxWidth = 2.2f,
                minHeight = 0.75f, maxHeight = 1.45f,
                noiseSpread = 0.4f,
                healthyColor = new Color(.84f, .74f, .36f),
                dryColor = new Color(.62f, .50f, .25f)
            },

            new DetailPrototype
            {
                prototypeTexture = resolvedFlowerTex,
                renderMode = DetailRenderMode.GrassBillboard,
                minWidth = 1.0f, maxWidth = 1.7f,
                minHeight = 0.75f, maxHeight = 1.3f,
                noiseSpread = 0.6f,
                healthyColor = Color.white,
                dryColor = new Color(.92f, .92f, .84f)
            },
        };

        int[,] gGreen = new int[G, G];
        int[,] gDry = new int[G, G];
        int[,] gFlower = new int[G, G];

        for (int y = 0; y < G; y++)
            for (int x = 0; x < G; x++)
            {
                float nx = x / (G - 1f), ny = y / (G - 1f);
                float clump = Mathf.PerlinNoise(nx * 45 + 311f, ny * 45 + 311f);
                int b = B[y, x];

                if (!makeGrass) continue;

                if (b == MEADOW)
                {
                    gGreen[y, x] = Mathf.RoundToInt(11f * grassDensity * (0.45f + clump));

                    if (makeFlowers && Mathf.PerlinNoise(
                        nx * 70 + 77f, ny * 70 + 77f) > 0.64f)
                        gFlower[y, x] = Mathf.RoundToInt(3f * grassDensity);
                }
                else if (b == FOREST)
                {
                    gGreen[y, x] = Mathf.RoundToInt(6f * grassDensity * (0.4f + clump));
                }
                else if (b == STEPPE)
                {
                    gDry[y, x] = Mathf.RoundToInt(8f * grassDensity * (0.4f + clump));
                    gGreen[y, x] = Mathf.RoundToInt(2f * grassDensity * clump);
                }
            }

        td.SetDetailLayer(0, 0, 0, gGreen);
        td.SetDetailLayer(0, 0, 1, gDry);
        td.SetDetailLayer(0, 0, 2, gFlower);

        if (terrainMaterial != null)
            terrain.materialTemplate = terrainMaterial;
        else if (autoTerrainMaterial)
            FixTerrainMaterial(terrain);

        td.baseMapResolution = 1024;
        terrain.basemapDistance = 3000f;
        ApplyDrawDistances(terrain);
        terrain.Flush();

        // 6. Вода
        Progress("Вода", 0.95f);

        Transform w = transform.Find("Water");

        if (w == null)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Plane);
            g.name = "Water";
            DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(transform, false);
            w = g.transform;

            g.GetComponent<MeshRenderer>().sharedMaterial =
                MakeMat("Water", new Color(.08f, .33f, .52f, .7f), true, 0.9f);
        }
        else
        {
            var mr = w.GetComponent<MeshRenderer>();

            if (mr != null && mr.sharedMaterial == null)
                mr.sharedMaterial = MakeMat("Water", new Color(.08f, .33f, .52f, .7f), true, 0.9f);
        }

        w.localPosition = new Vector3(size / 2f, seaLevel * height, size / 2f);
        w.localScale = new Vector3(size / 10f * 3f, 1, size / 10f * 3f);

        GetComponent<TerrainCollider>().terrainData = td;

#if UNITY_EDITOR
        EditorUtility.SetDirty(td);
        EditorUtility.SetDirty(this);
        SceneView.RepaintAll();
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
        AssetDatabase.SaveAssets();
#endif
    }

    void ApplyGrassMaterialOverrides()
    {
        if (grassMaterial == null) return;

        Vector2 dummy;
        Texture2D matTex = MatTex(
            grassMaterial,
            new[] { "_BaseMap", "_MainTex", "_BaseColorMap", "_Albedo", "_Diffuse" },
            true,
            out dummy
        );

        if (matTex != null && grassTex == null)
            grassTex = matTex;

        foreach (string prop in new[] { "_BaseColor", "_Color" })
        {
            if (grassMaterial.HasProperty(prop))
            {
                Color c = grassMaterial.GetColor(prop);
                if (c.maxColorComponent > 0.01f)
                    grassColor = c;

                break;
            }
        }
    }

    static float SS(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    float[,] GenHeights(int res)
    {
        const int oct = 6;
        var r = new System.Random(seed);
        Vector2[] off = new Vector2[oct];

        for (int i = 0; i < oct; i++)
            off[i] = new Vector2(r.Next(0, 5000) / 5f, r.Next(0, 5000) / 5f);

        float[,] fb = new float[res, res];
        float[,] rd = new float[res, res];

        float fmin = 9, fmax = -9, rmin = 9, rmax = -9;

        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float nx = x / (res - 1f), ny = y / (res - 1f);
                float amp = 1, f = 1, sum = 0, fbm = 0, ridge = 0;

                for (int o = 0; o < oct; o++)
                {
                    float p = Mathf.PerlinNoise(
                        nx * hillScale * f + off[o].x,
                        ny * hillScale * f + off[o].y
                    );

                    float rr = 1f - Mathf.Abs(2f * p - 1f);

                    fbm += p * amp;
                    ridge += rr * rr * amp;
                    sum += amp;
                    amp *= 0.5f;
                    f *= 2f;
                }

                fbm /= sum;
                ridge /= sum;

                fb[y, x] = fbm;
                rd[y, x] = ridge;

                fmin = Mathf.Min(fmin, fbm);
                fmax = Mathf.Max(fmax, fbm);
                rmin = Mathf.Min(rmin, ridge);
                rmax = Mathf.Max(rmax, ridge);
            }

        float[,] h = new float[res, res];

        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float b = Mathf.InverseLerp(fmin, fmax, fb[y, x]);
                float m = Mathf.InverseLerp(rmin, rmax, rd[y, x]);
                float mask = SS(0.55f, 0.85f, b) * mountainAmount;
                float v = Mathf.Clamp01(Mathf.Lerp(b, m, mask));

                if (islandEdges)
                {
                    float dx = x / (res - 1f) * 2f - 1f;
                    float dy = y / (res - 1f) * 2f - 1f;
                    float d = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));

                    v *= 1f - SS(islandStart, 1f, d);
                }

                h[y, x] = v;
            }

        return h;
    }

    float Moist(float nx, float ny)
    {
        float v = 0, a = 1, f = 1, s = 0;

        for (int o = 0; o < 3; o++)
        {
            v += Mathf.PerlinNoise(
                nx * moistureScale * f + moistOff.x,
                ny * moistureScale * f + moistOff.y
            ) * a;

            s += a;
            a *= 0.5f;
            f *= 2f;
        }

        return Mathf.Clamp01(v / s);
    }

    int Biome(float h, float m, float s)
    {
        if (h < seaLevel) return SEABED;
        if (h < seaLevel + 0.015f) return SAND;
        if (h > 0.82f && s < 48f) return SNOW;
        if (s > 38f) return ROCK;
        if (h > 0.68f) return s > 26f ? ROCK : DIRT;

        if (m < 0.22f) return STEPPE;
        if (m < 0.58f) return MEADOW;

        return FOREST;
    }

    static void FixTerrainMaterial(Terrain t)
    {
        var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        if (rp == null) return;

        string shaderName = rp.GetType().Name.Contains("HD")
            ? "HDRP/TerrainLit"
            : "Universal Render Pipeline/Terrain/Lit";

        Shader s = Shader.Find(shaderName);

        if (s == null)
        {
            Debug.LogWarning("Не нашёл шейдер террейна: " + shaderName);
            return;
        }

        if (t.materialTemplate == null || t.materialTemplate.shader != s)
            t.materialTemplate = Save(new Material(s), "TerrainMaterial");
    }

    static Shader LitShader()
    {
        var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;

        if (rp != null)
        {
            Shader s = Shader.Find(
                rp.GetType().Name.Contains("HD")
                    ? "HDRP/Lit"
                    : "Universal Render Pipeline/Lit"
            );

            if (s != null) return s;
        }

        return Shader.Find("Standard");
    }

    static Material MakeMat(string name, Color c, bool transparent = false, float smooth = 0.1f)
    {
        Shader sh = LitShader();
        if (sh == null) sh = Shader.Find("Sprites/Default");

        Material m = new Material(sh);

        m.SetColor("_Color", c);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Glossiness", smooth);
        m.SetFloat("_Smoothness", smooth);

        if (transparent)
        {
            m.SetFloat("_Mode", 3);
            m.SetFloat("_Surface", 1);
            m.SetFloat("_Blend", 0);
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_ALPHABLEND_ON");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = 3000;
        }

        m.enableInstancing = true;
        return Save(m, name);
    }

    TerrainLayer Layer(string name, Texture2D direct, Material custom, Texture2D generated, float tile)
    {
        Texture2D tex = generated, normal = null;
        float ts = tile;

        if (direct != null)
        {
            custom = null;
            tex = direct;
            ts = tileSize;
        }

        if (custom != null)
        {
            Vector2 scale;

            Texture2D t = MatTex(
                custom,
                new[] { "_BaseMap", "_MainTex", "_BaseColorMap", "_Albedo", "_Diffuse" },
                true,
                out scale
            );

            if (t != null)
            {
                tex = t;
                ts = tileSize / Mathf.Max(0.01f, scale.x);

                Vector2 ns;
                normal = MatTex(
                    custom,
                    new[] { "_BumpMap", "_NormalMap", "_NormalMapOS" },
                    false,
                    out ns
                );
            }
            else
            {
                Debug.LogWarning(
                    "В материале " + custom.name +
                    " (шейдер " + (custom.shader != null ? custom.shader.name : "?") +
                    ") нет ни одной подходящей текстуры, беру сгенерированную. " +
                    "Текстурные слоты материала: " +
                    string.Join(", ", custom.GetTexturePropertyNames()) +
                    ". Перетащи картинку в Base Map / Albedo материала."
                );
            }
        }

        var layer = new TerrainLayer
        {
            diffuseTexture = tex,
            normalMapTexture = normal,
            tileSize = new Vector2(ts, ts),
            smoothness = 0f,
            metallic = 0f
        };

        return Save(layer, name);
    }

    static readonly string[] NotDiffuse =
    {
        "bump", "normal", "mask", "metal", "occlusion", "emission", "height", "parallax",
        "detail", "spec", "rough", "smooth", "ao", "cube", "lightmap"
    };

    static Texture2D MatTex(Material m, string[] props, bool anyFallback, out Vector2 scale)
    {
        scale = Vector2.one;

        foreach (string p in props)
        {
            if (!m.HasProperty(p)) continue;

            Texture2D t = m.GetTexture(p) as Texture2D;
            if (t == null) continue;

            scale = m.GetTextureScale(p);
            return t;
        }

        if (!anyFallback) return null;

        if (m.mainTexture is Texture2D mt)
        {
            scale = m.mainTextureScale;
            return mt;
        }

        foreach (string p in m.GetTexturePropertyNames())
        {
            string l = p.ToLowerInvariant();
            bool skip = false;

            foreach (string bad in NotDiffuse)
                if (l.Contains(bad))
                {
                    skip = true;
                    break;
                }

            if (skip) continue;

            Texture2D t = m.GetTexture(p) as Texture2D;
            if (t == null) continue;

            scale = m.GetTextureScale(p);
            return t;
        }

        return null;
    }

    static float TN(float u, float v, float fu, float fv)
    {
        float a = Mathf.PerlinNoise(u * fu + 100, v * fv + 100);
        float b = Mathf.PerlinNoise((u - 1) * fu + 100, v * fv + 100);
        float c = Mathf.PerlinNoise(u * fu + 100, (v - 1) * fv + 100);
        float d = Mathf.PerlinNoise((u - 1) * fu + 100, (v - 1) * fv + 100);

        return a * (1 - u) * (1 - v) +
               b * u * (1 - v) +
               c * (1 - u) * v +
               d * u * v;
    }

    Texture2D MakeTex(
        string name, Color a, Color b,
        float low, float high, float stretch,
        bool cracks, float contrast)
    {
        const int T = 256;

        Texture2D t = new Texture2D(T, T, TextureFormat.RGBA32, true);
        Color[] px = new Color[T * T];

        for (int y = 0; y < T; y++)
            for (int x = 0; x < T; x++)
            {
                float u = x / (float)T;
                float v = y / (float)T;

                float n =
                    0.45f * TN(u, v, low, low) +
                    0.25f * TN(u, v, low * 3, low * 3) +
                    0.30f * TN(u, v, high, high * stretch);

                if (cracks)
                {
                    float r = 1f - Mathf.Abs(2f * TN(u, v, low * 2, low * 2) - 1f);
                    n -= SS(0.88f, 1f, r) * 0.35f;
                }

                n = Mathf.Clamp01((n - 0.5f) * contrast + 0.5f);
                px[y * T + x] = Color.Lerp(a, b, n);
            }

        t.SetPixels(px);
        t.wrapMode = TextureWrapMode.Repeat;
        t.Apply(true);

        return Save(t, name + "_tex");
    }

    Texture2D BladeTex(string name, bool flowers)
    {
        const int W = 128;

        Texture2D t = new Texture2D(W, W, TextureFormat.RGBA32, true);
        Color[] px = new Color[W * W];

        for (int i = 0; i < px.Length; i++)
            px[i] = new Color(0f, 0f, 0f, 0f);

        var r = new System.Random(seed + (flowers ? 5 : 3));

        Color[] petals =
        {
            new Color(1f, 1f, 1f, 1f),
            new Color(1f, .9f, .2f, 1f),
            new Color(1f, .45f, .65f, 1f),
            new Color(.7f, .45f, 1f, 1f)
        };

        int count = flowers ? 9 : 36;

        for (int i = 0; i < count; i++)
        {
            float x0 = r.Next(12, W - 12);
            int len = flowers ? r.Next(65, 102) : r.Next(55, 122);
            float lean = (float)(r.NextDouble() - 0.5) * (flowers ? 22f : 52f);
            float bw = flowers ? 1.8f : r.Next(3, 6);
            float cx = x0;

            for (int y = 0; y < len; y++)
            {
                float k = y / (float)len;
                cx = x0 + lean * k * k;

                float w = bw * (1f - k) + 0.7f;

                for (int xx = Mathf.FloorToInt(cx - w); xx <= Mathf.CeilToInt(cx + w); xx++)
                {
                    if (xx < 0 || xx >= W) continue;

                    float g = 0.55f + 0.45f * k;

                    px[y * W + xx] = flowers
                        ? new Color(.25f, .65f, .2f, 1f)
                        : new Color(g, g, g, 1f);
                }
            }

            if (flowers)
            {
                Color pc = petals[r.Next(petals.Length)];
                int cy = len;

                for (int dy = -7; dy <= 7; dy++)
                    for (int dx = -7; dx <= 7; dx++)
                    {
                        int yy = cy + dy;
                        int xx = Mathf.RoundToInt(cx) + dx;

                        if (yy < 0 || yy >= W || xx < 0 || xx >= W) continue;

                        float d = Mathf.Sqrt(dx * dx + dy * dy);

                        if (d <= 3f)
                            px[yy * W + xx] = new Color(1f, .82f, .1f, 1f);
                        else if (d <= 7f)
                            px[yy * W + xx] = pc;
                    }
            }
        }

        t.SetPixels(px);
        t.wrapMode = TextureWrapMode.Clamp;
        t.Apply(true);

        return Save(t, name);
    }

#if UNITY_EDITOR
    static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/GeneratedTerrain"))
            AssetDatabase.CreateFolder("Assets", "GeneratedTerrain");
    }
#endif

    static T Save<T>(T obj, string name) where T : Object
    {
#if UNITY_EDITOR
        if (obj == null) return null;

        EnsureFolder();
        obj.name = name;

        string path = "Assets/GeneratedTerrain/" + name + ".asset";
        T existing = AssetDatabase.LoadAssetAtPath<T>(path);

        if (existing != null)
        {
            existing.name = name;
            EditorUtility.CopySerialized(obj, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);

            if (obj != existing)
                DestroyImmediate(obj);

            return existing;
        }

        AssetDatabase.CreateAsset(obj, path);
        return AssetDatabase.LoadAssetAtPath<T>(path);
#else
        return obj;
#endif
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(SimpleTerrain))]
public class SimpleTerrainEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var t = (SimpleTerrain)target;

        EditorGUILayout.Space();

        if (GUILayout.Button("Generate", GUILayout.Height(32)))
            t.Generate();

        if (GUILayout.Button("Random Seed + Generate"))
        {
            t.seed = Random.Range(0, 100000);
            t.Generate();
        }
    }
}
#endif