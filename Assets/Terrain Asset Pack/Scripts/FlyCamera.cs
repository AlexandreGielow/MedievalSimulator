using UnityEngine;
#if !ENABLE_LEGACY_INPUT_MANAGER && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace TerrainAssetPack
{
    /// <summary>
    /// Simple fly camera for looking around the demo scene.
    /// Hold the right mouse button to look around, WASD to move, Q/E to go down/up,
    /// Shift to move faster, mouse wheel to change the speed.
    /// Works with the legacy Input Manager and with the Input System package.
    /// </summary>
    [AddComponentMenu("Terrain Asset Pack/Fly Camera")]
    public class FlyCamera : MonoBehaviour
    {
        [Tooltip("Movement speed in metres per second.")]
        public float moveSpeed = 6f;
        [Tooltip("Speed multiplier while Shift is held.")]
        public float fastMultiplier = 4f;
        [Tooltip("Mouse look sensitivity in degrees per pixel.")]
        public float lookSensitivity = 0.15f;
        [Tooltip("Time in seconds to smooth movement and rotation. 0 disables smoothing.")]
        public float smoothing = 0.08f;
        [Tooltip("Keep the camera at least this high above the terrain under it.")]
        public float minHeightAboveTerrain = 0.4f;

        float m_Yaw, m_Pitch;
        Vector3 m_TargetPosition;

        void OnEnable()
        {
            var e = transform.eulerAngles;
            m_Yaw = e.y;
            m_Pitch = e.x > 180f ? e.x - 360f : e.x;
            m_TargetPosition = transform.position;
        }

        void Update()
        {
            ReadInput(out Vector3 move, out Vector2 look, out bool looking, out bool fast, out float scroll);

            if (scroll != 0f) moveSpeed = Mathf.Clamp(moveSpeed * (scroll > 0f ? 1.2f : 1f / 1.2f), 0.5f, 200f);

            if (looking)
            {
                m_Yaw += look.x * lookSensitivity;
                m_Pitch = Mathf.Clamp(m_Pitch - look.y * lookSensitivity, -89f, 89f);
            }

            var rotation = Quaternion.Euler(m_Pitch, m_Yaw, 0f);
            float speed = moveSpeed * (fast ? fastMultiplier : 1f);
            m_TargetPosition += rotation * new Vector3(move.x, 0f, move.z) * speed * Time.unscaledDeltaTime;
            m_TargetPosition += Vector3.up * move.y * speed * Time.unscaledDeltaTime;

            var terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                float ground = terrain.SampleHeight(m_TargetPosition) + terrain.GetPosition().y + minHeightAboveTerrain;
                m_TargetPosition.y = Mathf.Max(m_TargetPosition.y, ground);
            }

            float t = smoothing > 0f ? 1f - Mathf.Exp(-Time.unscaledDeltaTime / smoothing) : 1f;
            transform.position = Vector3.Lerp(transform.position, m_TargetPosition, t);
            transform.rotation = Quaternion.Slerp(transform.rotation, rotation, t);
        }

        static void ReadInput(out Vector3 move, out Vector2 look, out bool looking, out bool fast, out float scroll)
        {
            move = Vector3.zero;
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(KeyCode.W)) move.z += 1f;
            if (Input.GetKey(KeyCode.S)) move.z -= 1f;
            if (Input.GetKey(KeyCode.D)) move.x += 1f;
            if (Input.GetKey(KeyCode.A)) move.x -= 1f;
            if (Input.GetKey(KeyCode.E)) move.y += 1f;
            if (Input.GetKey(KeyCode.Q)) move.y -= 1f;
            looking = Input.GetMouseButton(1);
            look = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
            fast = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            scroll = Input.mouseScrollDelta.y;
#elif ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed) move.z += 1f;
                if (kb.sKey.isPressed) move.z -= 1f;
                if (kb.dKey.isPressed) move.x += 1f;
                if (kb.aKey.isPressed) move.x -= 1f;
                if (kb.eKey.isPressed) move.y += 1f;
                if (kb.qKey.isPressed) move.y -= 1f;
            }
            fast = kb != null && kb.shiftKey.isPressed;
            looking = mouse != null && mouse.rightButton.isPressed;
            look = mouse != null ? mouse.delta.ReadValue() : Vector2.zero;
            scroll = mouse != null ? mouse.scroll.ReadValue().y : 0f;
#else
            looking = false; look = Vector2.zero; fast = false; scroll = 0f;
#endif
        }
    }
}
