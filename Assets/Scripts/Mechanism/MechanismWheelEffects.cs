using UnityEngine;

// ПЗ 13–16 (физическое вождение стенда-машины): эффекты проскальзывания колёс. По данным MechanismVehiclePhysics
// (WheelHit: точка, forwardSlip, sidewaysSlip, поверхность) — пыль на Terrain площадки и дым на твёрдом
// покрытии из-под буксующих и скользящих колёс, а в колею (TrackMarker) уходит интенсивность: след шире и
// темнее. Частицы — четыре ParticleSystem, созданные в коде (мягкая круглая текстура тоже из кода, шейдер
// Sprites/Default — всегда есть в сборке), в мировых координатах, с жёстким пределом maxParticles на колесо
// и ручным Emit по накопителю: сколько ни дрифтуй, частиц не больше 4·maxParticles, утечек нет.
public class MechanismWheelEffects : MonoBehaviour
{
    [SerializeField] private MechanismVehiclePhysics physics;
    [SerializeField] private TrackMarker trackMarker;
    [SerializeField] private float slipStart = 0.25f;       // проскальзывание, с которого начинаются след и пыль
    [SerializeField] private float slipFull = 0.9f;         // полная интенсивность
    [SerializeField] private float emitRate = 45f;          // частиц в секунду с колеса при полной интенсивности
    [SerializeField] private int maxParticles = 70;         // на колесо
    [SerializeField] private Color dustColor = new Color(0.55f, 0.43f, 0.3f, 0.55f);
    [SerializeField] private Color smokeColor = new Color(0.82f, 0.82f, 0.84f, 0.45f);

    private ParticleSystem[] systems = new ParticleSystem[4];
    private float[] pending = new float[4];
    private Material material;
    private Texture2D texture;

    public void Configure(MechanismVehiclePhysics vehicle, TrackMarker marker)
    {
        physics = vehicle;
        trackMarker = marker;
    }

    private void Awake()
    {
        texture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                float dx = (x + 0.5f) / 16f - 1f, dy = (y + 0.5f) / 16f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }
        texture.Apply();
        Shader shader = Shader.Find("Sprites/Default");
        if (shader != null)
        {
            material = new Material(shader);
            material.mainTexture = texture;
        }
        for (int i = 0; i < 4; i++) systems[i] = Create("WheelDust_" + i);
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
        if (texture != null) Destroy(texture);
    }

    private ParticleSystem Create(string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(transform, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.maxParticles = maxParticles;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.2f);
        main.gravityModifier = -0.03f;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;   // только ручной Emit
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;
        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2f));
        ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
        color.enabled = true;
        Gradient fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
        color.color = fade;
        ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        ps.Play();
        return ps;
    }

    private void FixedUpdate()
    {
        if (physics == null) return;
        bool on = physics.Active;
        float dt = Time.fixedDeltaTime;
        for (int i = 0; i < 4; i++)
        {
            float k = 0f;
            if (on && physics.Grounded[i])
            {
                float slip = Mathf.Max(Mathf.Abs(physics.ForwardSlip[i]), Mathf.Abs(physics.SidewaysSlip[i]));
                k = Mathf.Clamp01((slip - slipStart) / Mathf.Max(0.01f, slipFull - slipStart));
            }
            if (trackMarker != null) trackMarker.SetIntensity(i, k);
            if (k <= 0f || systems[i] == null)
            {
                pending[i] = 0f;
                continue;
            }
            pending[i] += emitRate * k * dt;
            int count = Mathf.FloorToInt(pending[i]);
            if (count <= 0) continue;
            pending[i] -= count;
            ParticleSystem.EmitParams p = new ParticleSystem.EmitParams();
            p.position = physics.ContactPoint[i] + Vector3.up * 0.12f;
            p.applyShapeToPosition = false;
            p.startColor = physics.OnTerrain[i] ? dustColor : smokeColor;
            p.velocity = Vector3.up * 0.6f - transform.forward * Mathf.Sign(physics.Speed) * 0.8f + Random.insideUnitSphere * 0.5f;
            systems[i].Emit(p, count);
        }
    }
}
