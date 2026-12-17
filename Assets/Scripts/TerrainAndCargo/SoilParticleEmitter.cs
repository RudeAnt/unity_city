using UnityEngine;

// Частицы грунта: мягкое облако пыли и падающие комья (3D, сталкиваются с землёй и кузовом).
// Системы частиц создаются в коде, испускание — вручную через Burst, пропорционально объёму грунта.
// Общий помощник экскаватора, бульдозера и самосвала. BuildMoundMesh — низкополигональная «горка» грунта
// для ковша и кузова (основание 1×1 в плоскости y = 0, высота до 1).
public class SoilParticleEmitter : MonoBehaviour
{
    [SerializeField] private Color soilColor = new Color(0.36f, 0.26f, 0.18f);
    [SerializeField] private Color dustColor = new Color(0.62f, 0.52f, 0.40f, 0.55f);
    [SerializeField] private float dustPerCubicMeter = 220f;
    [SerializeField] private float clumpsPerCubicMeter = 90f;
    [SerializeField] private int maxParticlesPerStep = 6;

    private float dustDebt;
    private float clumpDebt;
    private ParticleSystem dust;
    private ParticleSystem clumps;
    private Material dustMaterial;
    private Material soilMaterial;
    private Texture2D dustTexture;

    public Material SoilMaterial { get { return soilMaterial; } }

    private void Awake()
    {
        Build();
    }

    private void OnDestroy()
    {
        if (dustMaterial != null) Destroy(dustMaterial);
        if (soilMaterial != null) Destroy(soilMaterial);
        if (dustTexture != null) Destroy(dustTexture);
    }

    private void Build()
    {
        // Мягкое круглое пятно для пыли — текстура создаётся в коде.
        const int n = 32;
        dustTexture = new Texture2D(n, n, TextureFormat.RGBA32, false);
        dustTexture.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                dustTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }
        dustTexture.Apply();

        Shader spriteShader = Shader.Find("Sprites/Default");   // всегда в сборке, альфа-смешивание и цвет вершин
        Shader litShader = Shader.Find("Standard");
        if (spriteShader != null)
        {
            dustMaterial = new Material(spriteShader);
            dustMaterial.mainTexture = dustTexture;
        }
        if (litShader != null)
        {
            soilMaterial = new Material(litShader);
            soilMaterial.color = soilColor;
            soilMaterial.SetFloat("_Glossiness", 0.15f);
        }

        dust = CreateParticles("SoilDust", dustMaterial, null, 200);
        if (dust != null)
        {
            ParticleSystem.MainModule main = dust.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startColor = dustColor;
            main.gravityModifier = -0.02f;   // пыль слегка всплывает
            ParticleSystem.SizeOverLifetimeModule sizeOverLife = dust.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.8f));
            ParticleSystem.ColorOverLifetimeModule colorOverLife = dust.colorOverLifetime;
            colorOverLife.enabled = true;
            Gradient fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = fade;
            ParticleSystem.LimitVelocityOverLifetimeModule drag = dust.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 2f;
        }

        Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        clumps = CreateParticles("SoilClumps", soilMaterial, cube, 120);
        if (clumps != null)
        {
            ParticleSystem.MainModule main = clumps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.18f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 1f;
            ParticleSystem.CollisionModule collision = clumps.collision;   // комья падают на землю, а не сквозь неё
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.quality = ParticleSystemCollisionQuality.Low;
            collision.bounce = 0.15f;
            collision.dampen = 0.6f;
            collision.lifetimeLoss = 0.2f;
        }

    }

    private ParticleSystem CreateParticles(string name, Material material, Mesh mesh, int maxParticles)
    {
        if (material == null) return null;
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;   // частицы не едут вместе с машиной
        main.maxParticles = maxParticles;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;                                     // испускаем вручную через Emit
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;
        ParticleSystemRenderer psRenderer = go.GetComponent<ParticleSystemRenderer>();
        psRenderer.sharedMaterial = material;
        if (mesh != null)
        {
            psRenderer.renderMode = ParticleSystemRenderMode.Mesh;
            psRenderer.mesh = mesh;
        }
        ps.Play();
        return ps;
    }

    // Испускает пыль и комья пропорционально объёму грунта; spread — разброс скорости, м/с на единицу.
    public void Burst(Vector3 position, Vector3 direction, float volume, float spread)
    {
        dustDebt = Mathf.Min(dustDebt + volume * dustPerCubicMeter, maxParticlesPerStep);
        clumpDebt = Mathf.Min(clumpDebt + volume * clumpsPerCubicMeter, maxParticlesPerStep);
        Emit(dust, ref dustDebt, position, direction * 0.8f, spread * 1.5f, 0.35f);
        Emit(clumps, ref clumpDebt, position, direction * 2.2f, spread * 2f, 0.25f);
    }

    private static void Emit(ParticleSystem ps, ref float debt, Vector3 position, Vector3 velocity, float spread, float jitter)
    {
        if (ps == null) { debt = 0f; return; }
        int count = Mathf.FloorToInt(debt);
        if (count <= 0) return;
        debt -= count;
        ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            p.position = position + Random.insideUnitSphere * jitter;
            p.velocity = velocity + Random.insideUnitSphere * spread;
            ps.Emit(p, 1);
        }
    }

    public static Mesh BuildMoundMesh()
    {
        const int n = 7;   // клеток по стороне
        float[,] h = new float[n + 1, n + 1];
        System.Random random = new System.Random(17);
        for (int z = 0; z <= n; z++)
        {
            for (int x = 0; x <= n; x++)
            {
                float u = x / (float)n * 2f - 1f, v = z / (float)n * 2f - 1f;
                float dome = (1f - u * u) * (1f - v * v);
                float noise = ((float)random.NextDouble() - 0.5f) * 2f;
                h[z, x] = Mathf.Clamp(0.3f + 0.6f * dome + 0.1f * noise, 0.05f, 1f);   // у стенок грунт тоже лежит
            }
        }

        System.Collections.Generic.List<Vector3> verts = new System.Collections.Generic.List<Vector3>();
        System.Collections.Generic.List<int> tris = new System.Collections.Generic.List<int>();
        System.Func<int, int, Vector3> top = (x, z) => new Vector3(x / (float)n - 0.5f, h[z, x], z / (float)n - 0.5f);
        System.Action<Vector3, Vector3, Vector3> tri = (a, b, c) =>
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
        };
        System.Action<Vector3, Vector3, Vector3, Vector3> quad = (a, b, c, d) => { tri(a, b, c); tri(a, c, d); };   // обход по часовой, если смотреть снаружи

        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                Vector3 a = top(x, z), b = top(x, z + 1), c = top(x + 1, z + 1), d = top(x + 1, z);
                if (((x + z) & 1) == 0) quad(a, b, c, d);
                else { tri(a, b, d); tri(b, c, d); }   // чередуем диагонали — неровнее на вид
            }
        }
        for (int i = 0; i < n; i++)
        {
            Vector3 a, b;
            a = top(i, 0); b = top(i + 1, 0);           // бортик z = −0.5
            quad(new Vector3(a.x, 0f, a.z), a, b, new Vector3(b.x, 0f, b.z));
            a = top(i + 1, n); b = top(i, n);           // бортик z = +0.5
            quad(new Vector3(a.x, 0f, a.z), a, b, new Vector3(b.x, 0f, b.z));
            a = top(0, i + 1); b = top(0, i);           // бортик x = −0.5
            quad(new Vector3(a.x, 0f, a.z), a, b, new Vector3(b.x, 0f, b.z));
            a = top(n, i); b = top(n, i + 1);           // бортик x = +0.5
            quad(new Vector3(a.x, 0f, a.z), a, b, new Vector3(b.x, 0f, b.z));
        }
        quad(new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f));   // дно

        Mesh mesh = new Mesh();
        mesh.name = "SoilInBucket (runtime)";
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
