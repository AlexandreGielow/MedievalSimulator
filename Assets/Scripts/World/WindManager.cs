using UnityEngine;

/// <summary>
/// Global GPU-driven wind controller that pushes shared wind direction, strength,
/// gust waves, and wind time to all shaders (_GlobalWindParams, _GlobalWindTime, _GlobalWindGust).
/// </summary>
[ExecuteAlways]
public class WindManager : MonoBehaviour
{
    private static readonly int GlobalWindParamsId = Shader.PropertyToID("_GlobalWindParams");
    private static readonly int GlobalWindTimeId = Shader.PropertyToID("_GlobalWindTime");
    private static readonly int GlobalWindGustId = Shader.PropertyToID("_GlobalWindGust");

    [Header("Base Wind")]
    public Vector2 windDirection = new Vector2(1f, 0.35f);
    [Range(0f, 2f)] public float windStrength = 0.4f;
    [Range(0f, 5f)] public float windSpeed = 1.5f;

    [Header("Rolling Gusts")]
    [Range(0f, 2f)] public float gustStrength = 0.35f;
    [Range(0.05f, 3f)] public float gustFrequency = 0.45f;

    private float _windTime;

    private void OnEnable()
    {
        PushShaderGlobals();
    }

    private void OnValidate()
    {
        PushShaderGlobals();
    }

    private void Update()
    {
        float dt = Application.isPlaying ? Time.deltaTime : 0.016f;
        _windTime += dt * windSpeed;
        PushShaderGlobals();
    }

    private void PushShaderGlobals()
    {
        Vector2 dir = windDirection.sqrMagnitude > 0.0001f
            ? windDirection.normalized
            : Vector2.right;

        // xy = normalized XZ direction, z = base strength, w = gust strength
        Shader.SetGlobalVector(GlobalWindParamsId, new Vector4(dir.x, dir.y, windStrength, gustStrength));
        Shader.SetGlobalFloat(GlobalWindTimeId, _windTime);
        Shader.SetGlobalVector(GlobalWindGustId, new Vector4(gustFrequency, windSpeed, 0f, 0f));
    }
}
