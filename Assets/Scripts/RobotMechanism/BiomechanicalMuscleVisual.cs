using UnityEngine;

// Биомеханическая мышца (пневмомышца Маккиббена) между originAnchor и insertionAnchor.
// При сокращении (L < restLength) брюшко укорачивается и раздаётся в толщину при постоянном объёме
// (r = r0 * sqrt(L0 / L)), а цвет плавно переливается от спокойного бордового к яркому напряжённому.
public class BiomechanicalMuscleVisual : MonoBehaviour
{
    public Transform originAnchor;
    public Transform insertionAnchor;
    public Transform bellyTransform;
    public Renderer bellyRenderer;
    public Transform tendonStart;
    public Transform tendonEnd;
    public float restLength = 0.40f;
    public float baseRadius = 0.036f;
    public float tendonLength = 0.055f;

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly Color RestColor = new Color(0.42f, 0.12f, 0.15f, 1f);
    private static readonly Color ActiveColor = new Color(0.92f, 0.28f, 0.12f, 1f);

    private MaterialPropertyBlock propBlock;
    private Mesh generatedMesh;

    public float ContractionRatio { get; private set; }

    public void AssignGeneratedMesh(Mesh mesh)
    {
        generatedMesh = mesh;
    }

    private void OnDestroy()
    {
        if (generatedMesh != null) Destroy(generatedMesh);
    }

    public void UpdateMuscle(float effortBoost = 0f)
    {
        if (originAnchor == null || insertionAnchor == null) return;
        Vector3 a = originAnchor.position;
        Vector3 b = insertionAnchor.position;
        Vector3 diff = b - a;
        float totalDist = diff.magnitude;
        if (totalDist < 0.05f) return;

        Vector3 dir = diff / totalDist;
        Quaternion rot = Quaternion.FromToRotation(Vector3.up, dir);

        if (tendonStart != null)
        {
            tendonStart.position = a;
            tendonStart.rotation = rot;
        }
        if (tendonEnd != null)
        {
            tendonEnd.position = b;
            tendonEnd.rotation = Quaternion.FromToRotation(Vector3.up, -dir);
        }

        float bellyLen = Mathf.Max(0.05f, totalDist - 2f * tendonLength);
        float restBelly = Mathf.Max(0.08f, restLength - 2f * tendonLength);

        // Закон сохранения объёма: чем короче мышца, тем сильнее она вздувается в диаметре
        float bulge = Mathf.Clamp(Mathf.Sqrt(restBelly / bellyLen), 0.78f, 1.52f);
        ContractionRatio = Mathf.Clamp01((restLength - totalDist) / Mathf.Max(0.04f, restLength * 0.30f));

        if (bellyTransform != null)
        {
            bellyTransform.position = a + dir * tendonLength;
            bellyTransform.rotation = rot;
            bellyTransform.localScale = new Vector3(baseRadius * bulge, bellyLen, baseRadius * bulge);
        }

        if (bellyRenderer != null)
        {
            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            float glow = Mathf.Clamp01(ContractionRatio * 0.85f + effortBoost * 0.25f);
            propBlock.SetColor(ColorId, Color.Lerp(RestColor, ActiveColor, glow));
            bellyRenderer.SetPropertyBlock(propBlock);
        }
    }
}
