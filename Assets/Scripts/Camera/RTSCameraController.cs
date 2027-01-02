using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Smooth RTS-style camera rig controller using Unity's new Input System.
/// Attach this to a CameraRig GameObject with the Main Camera as a child.
/// </summary>
public class RTSCameraController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform cameraTransform;

    [Header("Panning (WASD / Arrow Keys)")]
    [SerializeField] private float panSpeed = 25f;
    [SerializeField] private float panSmoothing = 10f;
    [SerializeField] private float panBoundsHalfExtent = 112f;
    [SerializeField] private float heightFollowSmoothing = 6f;
    [SerializeField] private bool autoFocusPlayerVillageOnStart = true;

    [Header("Zoom (Mouse Scroll Wheel)")]
    [SerializeField] private float zoomSpeed = 8f;
    [SerializeField] private float zoomSmoothing = 10f;
    [SerializeField] private float minZoom = 7.5f;
    [SerializeField] private float maxZoom = 145f;
    [SerializeField] private float hardMaxZoomCeiling = 160f;

    [Header("Dynamic Pitch (Manor Lords Close-Up Tilt)")]
    [SerializeField] private float closePitchDegrees = 20f;
    [SerializeField] private float midPitchDegrees = 48f;
    [SerializeField] private float farPitchDegrees = 62f;
    [SerializeField] private float closeZoomThreshold = 32f;
    [SerializeField] private float closeLookHeightOffset = 2.0f;
    [SerializeField] private float minPitchDegrees = 12f;
    [SerializeField] private float maxPitchDegrees = 75f;
    [SerializeField] private float mousePitchSpeed = 0.16f;
    [SerializeField] private float minCameraGroundClearance = 1.4f;

    [Header("Rotation (Middle Mouse Drag / Q & E)")]
    [SerializeField] private float keyRotationSpeed = 90f;
    [SerializeField] private float mouseRotationSpeed = 0.25f;
    [SerializeField] private float rotationSmoothing = 12f;

    private Vector3 _targetPosition;
    private float _targetYaw;
    private float _currentYaw;
    private float _targetZoom;
    private float _currentZoom;
    private float _targetPitchOffset;
    private float _currentPitchOffset;
    private float _currentPitch;
    private Vector3 _zoomDirection;

    private void Awake()
    {
        if (cameraTransform == null)
        {
            Camera childCamera = GetComponentInChildren<Camera>();
            if (childCamera != null)
            {
                cameraTransform = childCamera.transform;
            }
        }

        _targetPosition = transform.position;
        _currentYaw = transform.eulerAngles.y;
        _targetYaw = _currentYaw;

        if (cameraTransform != null && cameraTransform.localPosition.sqrMagnitude > 0.001f)
        {
            _zoomDirection = cameraTransform.localPosition.normalized;
            _currentZoom = Mathf.Clamp(cameraTransform.localPosition.magnitude, minZoom, maxZoom);
        }
        else
        {
            _zoomDirection = new Vector3(0f, 1f, -1f).normalized;
            _currentZoom = Mathf.Clamp(28.28f, minZoom, maxZoom);
        }

        _targetZoom = _currentZoom;
        _currentPitch = EvaluateBasePitchForZoom(_currentZoom);
    }

    private void Start()
    {
        maxZoom = Mathf.Clamp(maxZoom, minZoom + 10f, hardMaxZoomCeiling);
        _currentZoom = Mathf.Clamp(_currentZoom, minZoom, maxZoom);
        _targetZoom = Mathf.Clamp(_targetZoom, minZoom, maxZoom);

        if (cameraTransform != null)
        {
            Camera cam = cameraTransform.GetComponent<Camera>();
            if (cam != null)
            {
                if (cam.farClipPlane < 900f) cam.farClipPlane = 900f;
                if (RenderSettings.skybox != null) cam.clearFlags = CameraClearFlags.Skybox;
            }
        }

        Terrain t = Terrain.activeTerrain ?? FindAnyObjectByType<Terrain>();
        if (t != null && t.terrainData != null)
        {
            // Keep pan bounds ~22m inside the terrain edge (218m on 480m map) so all 4 corner bases
            // and veins remain reachable without panning off the corner into empty sky.
            panBoundsHalfExtent = Mathf.Min(t.terrainData.size.x, t.terrainData.size.z) * 0.455f;
        }

        if (autoFocusPlayerVillageOnStart)
        {
            Transform focus = null;
            if (KeepBuilding.Instance != null)
            {
                focus = KeepBuilding.Instance.transform;
            }
            else
            {
                GameObject campfire = GameObject.Find("Campfire");
                if (campfire != null) focus = campfire.transform;
            }

            if (focus == null)
            {
                GameObject woodpile = GameObject.Find("Woodpile");
                if (woodpile != null) focus = woodpile.transform;
            }

            if (focus == null)
            {
                GameObject well = GameObject.Find("Well");
                if (well != null) focus = well.transform;
            }

            if (focus == null)
            {
                RTSVillager villager = FindAnyObjectByType<RTSVillager>();
                if (villager != null) focus = villager.transform;
            }

            if (focus != null)
            {
                Vector3 pos = focus.position;
                pos.x = Mathf.Clamp(pos.x, -panBoundsHalfExtent, panBoundsHalfExtent);
                pos.z = Mathf.Clamp(pos.z, -panBoundsHalfExtent, panBoundsHalfExtent);
                pos.y = TerrainUtility.SampleHeight(pos);
                _targetPosition = pos;
                transform.position = pos;
            }
        }
    }

    public void FocusOnPosition(Vector3 worldPos)
    {
        _targetPosition.x = Mathf.Clamp(worldPos.x, -panBoundsHalfExtent, panBoundsHalfExtent);
        _targetPosition.z = Mathf.Clamp(worldPos.z, -panBoundsHalfExtent, panBoundsHalfExtent);
    }

    private void Update()
    {
        if (TitleScreenHUD.IsTitleActive)
        {
            _targetYaw += 6.5f * Time.unscaledDeltaTime;
            ApplySmoothing();
            return;
        }

        HandlePanInput();
        HandleRotationInput();
        HandleZoomInput();
        ApplySmoothing();
    }

    private void HandlePanInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        float horizontal = 0f;
        float vertical = 0f;

        if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) vertical += 1f;
        if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) vertical -= 1f;
        if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) horizontal += 1f;
        if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) horizontal -= 1f;

        if (Mathf.Approximately(horizontal, 0f) && Mathf.Approximately(vertical, 0f))
        {
            return;
        }

        Transform reference = cameraTransform != null ? cameraTransform : transform;

        Vector3 forward = reference.forward;
        forward.y = 0f;
        forward.Normalize();

        Vector3 right = reference.right;
        right.y = 0f;
        right.Normalize();

        Vector3 moveDirection = forward * vertical + right * horizontal;
        if (moveDirection.sqrMagnitude > 1f)
        {
            moveDirection.Normalize();
        }

        float zoomT = Mathf.InverseLerp(minZoom, maxZoom, _currentZoom);
        float effectivePanSpeed = panSpeed * Mathf.Lerp(0.85f, 2.0f, zoomT);
        _targetPosition += moveDirection * (effectivePanSpeed * Time.unscaledDeltaTime);
        _targetPosition.x = Mathf.Clamp(_targetPosition.x, -panBoundsHalfExtent, panBoundsHalfExtent);
        _targetPosition.z = Mathf.Clamp(_targetPosition.z, -panBoundsHalfExtent, panBoundsHalfExtent);
    }

    private void HandleRotationInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && !BuildingPlacer.IsAnyPlacing)
        {
            float keyYaw = 0f;
            if (keyboard.qKey.isPressed) keyYaw -= 1f;
            if (keyboard.eKey.isPressed) keyYaw += 1f;

            if (!Mathf.Approximately(keyYaw, 0f))
            {
                _targetYaw += keyYaw * keyRotationSpeed * Time.unscaledDeltaTime;
            }
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.middleButton.isPressed)
        {
            Vector2 mouseDelta = mouse.delta.ReadValue();
            _targetYaw += mouseDelta.x * mouseRotationSpeed;
            _targetPitchOffset = Mathf.Clamp(_targetPitchOffset - mouseDelta.y * mousePitchSpeed, -18f, 22f);
        }
    }

    private void HandleZoomInput()
    {
        if (BuildingPlacer.IsAnyPlacing)
        {
            return;
        }

        Mouse mouse = Mouse.current;
        if (mouse == null || cameraTransform == null)
        {
            return;
        }

        float scrollY = mouse.scroll.ReadValue().y;
        if (Mathf.Approximately(scrollY, 0f))
        {
            return;
        }

        // Normalize scroll values across platforms/InputSystem versions (120 per notch vs 1 per notch).
        float normalizedScroll = Mathf.Abs(scrollY) > 10f ? scrollY / 120f : scrollY;
        float zoomT = Mathf.InverseLerp(minZoom, maxZoom, _currentZoom);
        float dynamicZoomStep = zoomSpeed * Mathf.Lerp(1.0f, 2.4f, zoomT);
        _targetZoom = Mathf.Clamp(_targetZoom - normalizedScroll * dynamicZoomStep, minZoom, maxZoom);
    }

    private void ApplySmoothing()
    {
        float dt = Time.unscaledDeltaTime;

        float groundY = TerrainUtility.SampleHeight(_targetPosition);
        _targetPosition.y = Mathf.Lerp(_targetPosition.y, groundY, Mathf.Clamp01(heightFollowSmoothing * dt));

        transform.position = Vector3.Lerp(transform.position, _targetPosition, Mathf.Clamp01(panSmoothing * dt));

        _currentYaw = Mathf.Lerp(_currentYaw, _targetYaw, Mathf.Clamp01(rotationSmoothing * dt));
        transform.rotation = Quaternion.Euler(0f, _currentYaw, 0f);

        if (cameraTransform != null)
        {
            _currentZoom = Mathf.Lerp(_currentZoom, _targetZoom, Mathf.Clamp01(zoomSmoothing * dt));
            _currentPitchOffset = Mathf.Lerp(_currentPitchOffset, _targetPitchOffset, Mathf.Clamp01(rotationSmoothing * dt));

            float basePitch = EvaluateBasePitchForZoom(_currentZoom);
            float targetPitch = Mathf.Clamp(basePitch + _currentPitchOffset, minPitchDegrees, maxPitchDegrees);
            _currentPitch = Mathf.Lerp(_currentPitch, targetPitch, Mathf.Clamp01(zoomSmoothing * dt));

            float pitchRad = _currentPitch * Mathf.Deg2Rad;
            float closeT = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(minZoom, closeZoomThreshold, _currentZoom));
            float lookY = closeLookHeightOffset * closeT;

            Vector3 localOffset = new Vector3(
                0f,
                Mathf.Sin(pitchRad) * _currentZoom + lookY,
                -Mathf.Cos(pitchRad) * _currentZoom);

            // Prevent close-up low-angle camera from clipping below sloped terrain.
            Vector3 worldCamPos = transform.TransformPoint(localOffset);
            float minCamY = TerrainUtility.SampleHeight(worldCamPos) + minCameraGroundClearance;
            if (worldCamPos.y < minCamY)
            {
                localOffset.y += (minCamY - worldCamPos.y);
            }

            cameraTransform.localPosition = localOffset;
            cameraTransform.localRotation = Quaternion.Euler(_currentPitch, 0f, 0f);
        }
    }

    private float EvaluateBasePitchForZoom(float zoomDist)
    {
        if (zoomDist <= closeZoomThreshold)
        {
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(minZoom, closeZoomThreshold, zoomDist));
            return Mathf.Lerp(closePitchDegrees, midPitchDegrees, t);
        }
        else
        {
            float t = Mathf.InverseLerp(closeZoomThreshold, maxZoom, zoomDist);
            return Mathf.Lerp(midPitchDegrees, farPitchDegrees, t);
        }
    }
}
