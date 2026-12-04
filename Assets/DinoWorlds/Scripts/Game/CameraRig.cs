using UnityEngine;

namespace DinoWorlds.Game
{
    /// <summary>
    /// Fixed elevated camera matching Art Dev's style frame: pitch 52, 35 mm lens on a 36 mm-wide sensor. Pitch and yaw are
    /// locked; only pan (target XZ) and zoom (distance). The focus is clamped to the current isle's land box (QA M1).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraRig : MonoBehaviour
    {
        public const float Pitch = 52f;
        public const float FocalLength = 35f;
        public Vector3 Focus = new Vector3(16, 0, 11);
        public float Distance = 38f;
        public Framing.Bounds Bounds = Framing.Box(2, 30, 0, 22);
        public float KeyPanSpeed = 14f;
        public bool KeyboardEnabled = true;

        Vector3 _lastMouse;
        bool _dragging;
        Camera _cam;

        void Awake() { _cam = GetComponent<Camera>(); SetupLens(_cam); }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            if (KeyboardEnabled)
            {
                Vector3 pan = Vector3.zero;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) pan.x -= 1;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) pan.x += 1;
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) pan.z += 1;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) pan.z -= 1;
                if (pan.sqrMagnitude > 1f) pan.Normalize();
                Focus += pan * KeyPanSpeed * (Distance / 38f) * dt;
                if (Input.GetKey(KeyCode.Equals) || Input.GetKey(KeyCode.KeypadPlus)) Distance -= 12f * dt;
                if (Input.GetKey(KeyCode.Minus) || Input.GetKey(KeyCode.KeypadMinus)) Distance += 12f * dt;
            }

            bool dragBtn = Input.GetMouseButton(1) || Input.GetMouseButton(2);
            if (dragBtn)
            {
                if (_dragging) PanPixels(Input.mousePosition - _lastMouse);
                _dragging = true;
                _lastMouse = Input.mousePosition;
            }
            else _dragging = false;

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f) Distance *= Mathf.Pow(0.9f, Mathf.Sign(scroll) * Mathf.Min(3f, Mathf.Abs(scroll)));
            Apply();
            if (_shake > 0f)
            {
                _shake = Mathf.Max(0f, _shake - dt * 2.2f);
                float t = Time.unscaledTime * 31f, a = _shake * _shake * 0.6f;
                transform.position += new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, 0, Mathf.PerlinNoise(0.7f, t) - 0.5f) * a;
            }
        }

        float _shake;
        /// <summary>Cosmetic camera kick (0..1); view only, never touches the sim.</summary>
        public void Shake(float amount) { _shake = Mathf.Min(1.2f, Mathf.Max(_shake, amount)); }

        /// <summary>Drag the world with the pointer: screen delta in pixels (y up, Unity screen space).</summary>
        public void PanPixels(Vector3 d)
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            float worldPerPixel = 2f * Distance * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
            Focus -= new Vector3(d.x, 0, d.y / Mathf.Sin(Pitch * Mathf.Deg2Rad)) * worldPerPixel;
        }

        /// <summary>Pinch: ratio &gt; 1 (fingers apart) zooms in.</summary>
        public void ZoomBy(float ratio) { if (ratio > 0.01f) Distance /= ratio; }

        /// <summary>35 mm lens, 36 mm sensor width, horizontal gate fit: 54.4 deg horizontal FOV (32.3 deg vertical at 16:9).</summary>
        public static void SetupLens(Camera cam)
        {
            cam.usePhysicalProperties = true;
            cam.sensorSize = new Vector2(36f, 20.25f);
            cam.gateFit = Camera.GateFitMode.Horizontal;
            cam.focalLength = FocalLength;
            cam.lensShift = Vector2.zero;
        }

        public void Apply()
        {
            Distance = Framing.ClampDistance(Distance);
            float x = Focus.x, z = Focus.z;
            Framing.Clamp(Bounds, ref x, ref z);
            Focus = new Vector3(x, 0, z);
            var rot = Quaternion.Euler(Pitch, 0, 0);
            transform.rotation = rot;
            transform.position = Focus - rot * Vector3.forward * Distance;
        }

        public void ResetView(Vector3 focus, float distance)
        {
            Focus = focus; Distance = distance;
            Bounds = Framing.Include(Bounds, focus.x, focus.z);
            Apply();
        }
    }
}
