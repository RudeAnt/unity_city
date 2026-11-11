using UnityEngine;

// ПЗ 8–9: визуальный эффект портала — вращающееся кольцо и пульсирующий свет.
public class PortalEffect : MonoBehaviour
{
    public Transform ring;
    public Vector3 ringAxis = new Vector3(0f, 0f, 1f);
    public float ringSpeed = 60f;

    public Light glowLight;
    public float minIntensity = 1.2f;
    public float maxIntensity = 2.6f;
    public float pulseSpeed = 2f;

    public Transform surface;
    public float surfacePulse = 0.04f;

    private Vector3 surfaceBaseScale;

    private void Start()
    {
        if (surface != null) surfaceBaseScale = surface.localScale;
    }

    private void Update()
    {
        if (ring != null) ring.Rotate(ringAxis, ringSpeed * Time.deltaTime, Space.Self);

        float wave = (Mathf.Sin(Time.time * pulseSpeed) + 1f) * 0.5f;
        if (glowLight != null) glowLight.intensity = Mathf.Lerp(minIntensity, maxIntensity, wave);
        if (surface != null)
        {
            float k = 1f + (wave - 0.5f) * surfacePulse;
            surface.localScale = new Vector3(surfaceBaseScale.x * k, surfaceBaseScale.y * k, surfaceBaseScale.z);
        }
    }
}
