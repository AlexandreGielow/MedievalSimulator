using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Tree specialization of HarvestableNode (Wood / Woodcutting).
/// Plays a tactile chop wobble on each strike, and when remainingYield hits 0,
/// swaps in a bark-matched Tree Stump while animating the felled trunk tipping,
/// accelerating into the terrain slope with an impact bounce, and settling away.
/// Fully compatible with SaveGameManager F5/F9 save & load restoration.
/// </summary>
public class HarvestableTree : HarvestableNode
{
    [Header("Felling Animation & Stump Swap")]
    public GameObject stumpPrefab;
    public float cutHeight = 0.44f;
    public float creakDuration = 0.24f;
    public float fallDuration = 0.92f;
    public float bounceDuration = 0.26f;
    public float settleDuration = 1.35f;
    public float sinkDuration = 0.85f;

    public int remainingLogs
    {
        get => remainingYield;
        set => remainingYield = value;
    }

    private Transform _treeVisual;
    private Vector3 _origVisualLocalPos;
    private Quaternion _origVisualLocalRot = Quaternion.identity;
    private Vector3 _origVisualLocalScale = Vector3.one;
    private bool _capturedVisual;

    private Material _cachedBarkMaterial;
    private GameObject _stumpInstance;
    private GameObject _activeFallPivot;
    private Coroutine _wobbleCoroutine;

    private static Material _sharedFallbackBarkMat;
    private static Material _sharedFallbackCutWoodMat;

    protected override void Awake()
    {
        resourceType = ResourceType.Wood;
        requiredSkill = SkillType.Woodcutting;
        base.Awake();
        CaptureTreeVisualState();
    }

    public bool HarvestLog()
    {
        return HarvestOne();
    }

    protected override void OnHarvestHit(Vector3 harvesterWorldPosition, bool hasHarvesterPosition)
    {
        CaptureTreeVisualState();
        Vector3 awayDir = ComputeFallDirection(harvesterWorldPosition, hasHarvesterPosition, jitterDegrees: 0f);

        if (_treeVisual != null && _treeVisual.gameObject.activeInHierarchy)
        {
            if (_wobbleCoroutine != null)
            {
                StopCoroutine(_wobbleCoroutine);
                RestoreVisualTransformImmediate();
            }
            _wobbleCoroutine = StartCoroutine(ChopWobbleRoutine(awayDir));
        }

        SpawnWoodChips(transform.position + Vector3.up * cutHeight, -awayDir, 4, 1.9f);
    }

    protected override void OnDepleted(Vector3 harvesterWorldPosition, bool hasHarvesterPosition)
    {
        CaptureTreeVisualState();

        if (_wobbleCoroutine != null)
        {
            StopCoroutine(_wobbleCoroutine);
            _wobbleCoroutine = null;
            RestoreVisualTransformImmediate();
        }

        SetObstaclesAndColliders(false);
        EnsureStumpVisible(true);

        Vector3 fallDir = ComputeFallDirection(harvesterWorldPosition, hasHarvesterPosition, jitterDegrees: 14f);
        SpawnWoodChips(transform.position + Vector3.up * cutHeight, -fallDir, 7, 2.4f);

        if (_treeVisual != null && gameObject.activeInHierarchy)
        {
            StartCoroutine(FallAndDespawnRoutine(fallDir));
        }
        else if (_treeVisual != null)
        {
            _treeVisual.gameObject.SetActive(false);
        }
    }

    public override void RestoreState(int yieldAmount, bool active)
    {
        StopAllCoroutines();
        _wobbleCoroutine = null;
        CaptureInitialScale();
        CaptureTreeVisualState();
        CleanupFallPivot();

        remainingYield = Mathf.Max(0, yieldAmount);
        bool shouldBeStanding = active && remainingYield > 0;
        _isDepleting = !shouldBeStanding;

        transform.localScale = _initialScale;
        SetObstaclesAndColliders(shouldBeStanding);

        if (shouldBeStanding)
        {
            EnsureStumpVisible(false);
            if (_treeVisual != null)
            {
                RestoreVisualTransformImmediate();
                _treeVisual.gameObject.SetActive(true);
            }
            gameObject.SetActive(true);
        }
        else
        {
            if (_treeVisual != null)
            {
                RestoreVisualTransformImmediate();
                _treeVisual.gameObject.SetActive(false);
            }

            // Keep the root active so the freshly cut Tree Stump remains visible after F9 load.
            gameObject.SetActive(true);
            EnsureStumpVisible(true);
        }
    }

    private IEnumerator ChopWobbleRoutine(Vector3 swayDir)
    {
        Vector3 worldAxis = Vector3.Cross(Vector3.up, swayDir);
        if (worldAxis.sqrMagnitude < 0.001f) worldAxis = Vector3.right;
        worldAxis.Normalize();

        Vector3 localAxis = transform.InverseTransformDirection(worldAxis);
        Quaternion baseRot = _origVisualLocalRot;
        float duration = 0.22f;
        float elapsed = 0f;

        while (elapsed < duration && _treeVisual != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            // Quick knock away from axe followed by damped spring back.
            float angle = Mathf.Sin(t * Mathf.PI * 2.5f) * (1f - t) * 2.4f;
            _treeVisual.localRotation = Quaternion.AngleAxis(angle, localAxis) * baseRot;
            yield return null;
        }

        if (_treeVisual != null)
        {
            _treeVisual.localRotation = baseRot;
        }
        _wobbleCoroutine = null;
    }

    private IEnumerator FallAndDespawnRoutine(Vector3 fallDir)
    {
        // Determine local terrain slope along the fall path so the trunk lands naturally on hillsides.
        Vector3 rootPos = transform.position;
        float sampleDist = 5.0f;
        float aheadY = TerrainUtility.SampleHeight(rootPos + fallDir * sampleDist);
        float slopeDeg = Mathf.Atan2(aheadY - rootPos.y, sampleDist) * Mathf.Rad2Deg;
        float targetFallAngle = Mathf.Clamp(90f - slopeDeg, 72f, 106f);

        // Create a temporary hinge pivot at the cut height so the trunk topples cleanly off the stump.
        _activeFallPivot = new GameObject("FallPivot");
        _activeFallPivot.transform.SetParent(transform, false);
        _activeFallPivot.transform.localPosition = new Vector3(0f, cutHeight, 0f);
        _activeFallPivot.transform.localRotation = Quaternion.identity;
        _activeFallPivot.transform.localScale = Vector3.one;

        _treeVisual.SetParent(_activeFallPivot.transform, worldPositionStays: true);

        Vector3 worldTiltAxis = Vector3.Cross(Vector3.up, fallDir);
        if (worldTiltAxis.sqrMagnitude < 0.001f) worldTiltAxis = Vector3.right;
        worldTiltAxis.Normalize();
        Vector3 localTiltAxis = transform.InverseTransformDirection(worldTiltAxis);

        float creakAngle = 7.5f;

        // Phase 1: Creak & initial lean.
        float elapsed = 0f;
        while (elapsed < creakDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / creakDuration);
            float ease = t * t;
            float shudder = Mathf.Sin(t * 28f) * 0.45f * (1f - t);
            float angle = creakAngle * ease + shudder;
            _activeFallPivot.transform.localRotation = Quaternion.AngleAxis(angle, localTiltAxis);
            yield return null;
        }

        // Phase 2: Accelerating gravity fall.
        elapsed = 0f;
        while (elapsed < fallDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / fallDuration);
            float gravityEase = Mathf.Pow(t, 2.35f);
            float angle = Mathf.Lerp(creakAngle, targetFallAngle, gravityEase);
            _activeFallPivot.transform.localRotation = Quaternion.AngleAxis(angle, localTiltAxis);
            yield return null;
        }

        // Impact burst where the upper trunk/canopy hits the ground.
        Vector3 impactPos = rootPos + fallDir * 4.2f;
        impactPos.y = TerrainUtility.SampleHeight(impactPos) + 0.2f;
        SpawnWoodChips(impactPos, Vector3.up, 8, 2.8f);

        // Phase 3: Damped ground bounce.
        elapsed = 0f;
        while (elapsed < bounceDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / bounceDuration);
            float bounce = Mathf.Sin(t * Mathf.PI) * (1f - t * 0.35f) * 5.2f;
            _activeFallPivot.transform.localRotation = Quaternion.AngleAxis(targetFallAngle - bounce, localTiltAxis);
            yield return null;
        }
        _activeFallPivot.transform.localRotation = Quaternion.AngleAxis(targetFallAngle, localTiltAxis);

        // Phase 4: Brief rest on the forest floor.
        if (settleDuration > 0f)
        {
            yield return new WaitForSeconds(settleDuration);
        }

        // Phase 5: Gently sink into the ground and hide the fallen trunk, leaving the stump behind.
        Vector3 pivotStartPos = _activeFallPivot.transform.localPosition;
        Vector3 pivotEndPos = pivotStartPos + Vector3.down * 1.35f;
        Vector3 pivotStartScale = _activeFallPivot.transform.localScale;
        elapsed = 0f;
        while (elapsed < sinkDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / sinkDuration);
            float smooth = t * t * (3f - 2f * t);
            _activeFallPivot.transform.localPosition = Vector3.Lerp(pivotStartPos, pivotEndPos, smooth);
            _activeFallPivot.transform.localScale = Vector3.Lerp(pivotStartScale, pivotStartScale * 0.72f, smooth);
            yield return null;
        }

        CleanupFallPivot();
        if (_treeVisual != null)
        {
            RestoreVisualTransformImmediate();
            _treeVisual.gameObject.SetActive(false);
        }
    }

    private void EnsureStumpVisible(bool visible)
    {
        if (!visible)
        {
            if (_stumpInstance != null)
            {
                _stumpInstance.SetActive(false);
            }
            return;
        }

        if (_stumpInstance == null)
        {
            Transform existing = transform.Find("TreeStump");
            if (existing != null)
            {
                _stumpInstance = existing.gameObject;
            }
            else if (stumpPrefab != null)
            {
                _stumpInstance = Instantiate(stumpPrefab, transform);
                _stumpInstance.name = "TreeStump";
            }
            else
            {
                _stumpInstance = BuildFallbackStump();
            }

            ConfigureStumpTransformAndMaterials(_stumpInstance);
        }

        _stumpInstance.SetActive(true);
    }

    private void ConfigureStumpTransformAndMaterials(GameObject stump)
    {
        if (stump == null) return;

        // Scale stump diameter to match this tree's trunk width (NavMeshObstacle radius).
        float trunkRadius = 0.42f;
        NavMeshObstacle obs = GetComponent<NavMeshObstacle>();
        if (obs != null && obs.radius > 0.1f)
        {
            trunkRadius = Mathf.Clamp(obs.radius - 0.04f, 0.28f, 0.72f);
        }

        float scaleXZ = trunkRadius / 0.36f;
        float scaleY = Mathf.Clamp(0.85f + (scaleXZ - 1f) * 0.35f, 0.75f, 1.25f);

        stump.transform.localPosition = new Vector3(0f, -0.08f, 0f);
        float yaw = Mathf.Abs(name.GetHashCode() % 360);
        stump.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        stump.transform.localScale = new Vector3(scaleXZ, scaleY, scaleXZ);

        // Apply this tree's own bark material (Birch, Spruce, Ash, Chestnut, Willow) to the stump bark parts.
        if (_cachedBarkMaterial != null)
        {
            Renderer[] renderers = stump.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                string partName = renderers[i].gameObject.name;
                if (partName.Contains("Bark") || partName.Contains("Root"))
                {
                    renderers[i].sharedMaterial = _cachedBarkMaterial;
                }
            }
        }
    }

    private GameObject BuildFallbackStump()
    {
        EnsureSharedFallbackMaterials();

        GameObject stump = new GameObject("TreeStump");
        stump.transform.SetParent(transform, false);

        Material barkMat = _cachedBarkMaterial != null ? _cachedBarkMaterial : _sharedFallbackBarkMat;

        CreateStumpPart(stump.transform, "BarkBody", PrimitiveType.Cylinder,
            new Vector3(0f, 0.28f, 0f), Vector3.zero, new Vector3(0.72f, 0.28f, 0.72f), barkMat);

        CreateStumpPart(stump.transform, "CutTop", PrimitiveType.Cylinder,
            new Vector3(0f, 0.555f, 0f), Vector3.zero, new Vector3(0.67f, 0.015f, 0.67f), _sharedFallbackCutWoodMat);

        for (int i = 0; i < 4; i++)
        {
            float rad = (i * 90f + 25f) * Mathf.Deg2Rad;
            Vector3 pos = new Vector3(Mathf.Cos(rad) * 0.32f, 0.14f, Mathf.Sin(rad) * 0.32f);
            Vector3 rot = new Vector3(Mathf.Sin(rad) * 26f, -i * 90f, -Mathf.Cos(rad) * 26f);
            CreateStumpPart(stump.transform, $"RootFlare_{i + 1}", PrimitiveType.Cube,
                pos, rot, new Vector3(0.24f, 0.28f, 0.34f), barkMat);
        }

        return stump;
    }

    private static void CreateStumpPart(Transform parent, string partName, PrimitiveType type, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = partName;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = pos;
        part.transform.localEulerAngles = euler;
        part.transform.localScale = scale;

        Collider c = part.GetComponent<Collider>();
        if (c != null) Destroy(c);

        Renderer r = part.GetComponent<Renderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
    }

    private void SpawnWoodChips(Vector3 origin, Vector3 sprayBias, int count, float speed)
    {
        EnsureSharedFallbackMaterials();

        for (int i = 0; i < count; i++)
        {
            GameObject chip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chip.name = "WoodChipFX";
            chip.transform.position = origin + Random.insideUnitSphere * 0.22f;
            chip.transform.rotation = Random.rotation;
            chip.transform.localScale = new Vector3(
                Random.Range(0.06f, 0.13f),
                Random.Range(0.03f, 0.06f),
                Random.Range(0.08f, 0.16f));

            Collider c = chip.GetComponent<Collider>();
            if (c != null) Destroy(c);

            Renderer r = chip.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = (i % 3 == 0 && _cachedBarkMaterial != null)
                    ? _cachedBarkMaterial
                    : _sharedFallbackCutWoodMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            Vector3 dir = (sprayBias + new Vector3(Random.Range(-0.9f, 0.9f), Random.Range(0.65f, 1.35f), Random.Range(-0.9f, 0.9f))).normalized;
            StartCoroutine(AnimateChipRoutine(chip.transform, dir * Random.Range(speed * 0.65f, speed * 1.15f)));
        }
    }

    private IEnumerator AnimateChipRoutine(Transform chip, Vector3 velocity)
    {
        float life = Random.Range(0.45f, 0.72f);
        float elapsed = 0f;
        Vector3 spin = Random.onUnitSphere * 380f;
        Vector3 startScale = chip.localScale;

        while (elapsed < life && chip != null)
        {
            float dt = Time.deltaTime;
            elapsed += dt;
            velocity.y -= 9.8f * dt;
            chip.position += velocity * dt;
            chip.Rotate(spin * dt, Space.World);

            if (elapsed > life * 0.6f)
            {
                float fadeT = Mathf.InverseLerp(life * 0.6f, life, elapsed);
                chip.localScale = Vector3.Lerp(startScale, Vector3.zero, fadeT);
            }

            yield return null;
        }

        if (chip != null)
        {
            Destroy(chip.gameObject);
        }
    }

    private Vector3 ComputeFallDirection(Vector3 harvesterPos, bool hasHarvesterPos, float jitterDegrees)
    {
        Vector3 dir;
        if (hasHarvesterPos)
        {
            dir = transform.position - harvesterPos;
            dir.y = 0f;
        }
        else
        {
            float fallbackYaw = Mathf.Abs(name.GetHashCode() % 360) * Mathf.Deg2Rad;
            dir = new Vector3(Mathf.Cos(fallbackYaw), 0f, Mathf.Sin(fallbackYaw));
        }

        if (dir.sqrMagnitude < 0.001f)
        {
            dir = Vector3.forward;
        }
        else
        {
            dir.Normalize();
        }

        if (jitterDegrees > 0.01f)
        {
            float jitter = Random.Range(-jitterDegrees, jitterDegrees);
            dir = Quaternion.Euler(0f, jitter, 0f) * dir;
        }

        return dir.normalized;
    }

    private void CaptureTreeVisualState()
    {
        if (_capturedVisual) return;
        _capturedVisual = true;

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.name == "TreeStump" || child.name == "FallPivot") continue;
            _treeVisual = child;
            break;
        }

        if (_treeVisual != null)
        {
            _origVisualLocalPos = _treeVisual.localPosition;
            _origVisualLocalRot = _treeVisual.localRotation;
            _origVisualLocalScale = _treeVisual.localScale;
            _cachedBarkMaterial = DetectBarkMaterial(_treeVisual);
        }
    }

    private static Material DetectBarkMaterial(Transform visualRoot)
    {
        Renderer[] renderers = visualRoot.GetComponentsInChildren<Renderer>(true);
        Material fallback = null;

        for (int i = 0; i < renderers.Length; i++)
        {
            Material[] mats = renderers[i].sharedMaterials;
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat == null) continue;

                string lower = mat.name.ToLowerInvariant();
                if (lower.Contains("bark") || lower.Contains("trunk") || lower.Contains("wood"))
                {
                    return mat;
                }

                if (fallback == null && !lower.Contains("leaf") && !lower.Contains("leaves") && !lower.Contains("foliage"))
                {
                    fallback = mat;
                }
            }
        }

        return fallback;
    }

    private void CleanupFallPivot()
    {
        if (_activeFallPivot != null)
        {
            if (_treeVisual != null && _treeVisual.parent == _activeFallPivot.transform)
            {
                _treeVisual.SetParent(transform, false);
            }
            Destroy(_activeFallPivot);
            _activeFallPivot = null;
        }
    }

    private void RestoreVisualTransformImmediate()
    {
        if (_treeVisual == null) return;
        if (_treeVisual.parent != transform)
        {
            _treeVisual.SetParent(transform, false);
        }

        _treeVisual.localRotation = _origVisualLocalRot;
        if (GetComponent<PlantableTreeGrowth>() == null)
        {
            _treeVisual.localPosition = _origVisualLocalPos;
            _treeVisual.localScale = _origVisualLocalScale;
        }
    }

    private void SetObstaclesAndColliders(bool enabledState)
    {
        NavMeshObstacle obstacle = GetComponent<NavMeshObstacle>();
        if (obstacle != null)
        {
            obstacle.enabled = enabledState;
        }

        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = enabledState;
        }
    }

    private static void EnsureSharedFallbackMaterials()
    {
        if (_sharedFallbackBarkMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            _sharedFallbackBarkMat = new Material(s);
            _sharedFallbackBarkMat.SetColor("_BaseColor", new Color(0.32f, 0.22f, 0.14f));
            _sharedFallbackBarkMat.SetFloat("_Smoothness", 0.08f);
            _sharedFallbackBarkMat.enableInstancing = true;
        }

        if (_sharedFallbackCutWoodMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            _sharedFallbackCutWoodMat = new Material(s);
            _sharedFallbackCutWoodMat.SetColor("_BaseColor", new Color(0.76f, 0.60f, 0.38f));
            _sharedFallbackCutWoodMat.SetFloat("_Smoothness", 0.12f);
            _sharedFallbackCutWoodMat.enableInstancing = true;
        }
    }
}
