using UnityEngine;

namespace DinoWorlds.Game
{
    /// <summary>
    /// Fixed elevated camera matching Art Dev's style frame: rotation (52, 0, 0), position = target + (0, 29.94, -23.40)
    /// (38 m), 35 mm lens on a 36 mm-wide sensor. Pitch and yaw are locked; only pan (target XZ) and zoom (distance).
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraRig : MonoBehaviour
    {
        public const float Pitch = 52f;
        public const float FocalLength = 35f;
        public Vector3 Focus = new Vector3(16, 0, 11);
        public float Distance = 38f;
        public float MinDistance = 14f, MaxDistance = 48f;
        public Rect PanBounds = new Rect(2, 0, 28, 22);
        public float KeyPanSpeed = 14f;

        Vector3 _lastMouse;
        bool _dragging;

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            Vector3 pan = Vector3.zero;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) pan.x -= 1;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) pan.x += 1;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) pan.z += 1;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) pan.z -= 1;
            float zoomFactor = Distance / 38f;
            if (pan.sqrMagnitude > 1f) pan.Normalize();
            Focus += pan * KeyPanSpeed * zoomFactor * dt;

            bool dragBtn = Input.GetMouseButton(1) || Input.GetMouseButton(2);
            if (dragBtn)
            {
                if (_dragging)
                {
                    Vector3 d = Input.mousePosition - _lastMouse;
                    float worldPerPixel = 2f * Distance * Mathf.Tan(GetComponent<Camera>().fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
                    Focus -= new Vector3(d.x, 0, d.y / Mathf.Sin(Pitch * Mathf.Deg2Rad)) * worldPerPixel;
                }
                _dragging = true;
                _lastMouse = Input.mousePosition;
            }
            else _dragging = false;

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f) Distance = Mathf.Clamp(Distance * Mathf.Pow(0.9f, Mathf.Sign(scroll) * Mathf.Min(3f, Mathf.Abs(scroll))), MinDistance, MaxDistance);
            if (Input.GetKey(KeyCode.Equals) || Input.GetKey(KeyCode.KeypadPlus)) Distance = Mathf.Clamp(Distance - 12f * dt, MinDistance, MaxDistance);
            if (Input.GetKey(KeyCode.Minus) || Input.GetKey(KeyCode.KeypadMinus)) Distance = Mathf.Clamp(Distance + 12f * dt, MinDistance, MaxDistance);

            Focus.x = Mathf.Clamp(Focus.x, PanBounds.xMin, PanBounds.xMax);
            Focus.z = Mathf.Clamp(Focus.z, PanBounds.yMin, PanBounds.yMax);
            Focus.y = 0;
            Apply();
        }

        /// <summary>35 mm lens, 36 mm sensor width, horizontal gate fit: 54.4 deg horizontal FOV (32.3 deg vertical at 16:9).</summary>
        public static void SetupLens(Camera cam)
        {
            cam.usePhysicalProperties = true;
            cam.sensorSize = new Vector2(36f, 20.25f);
            cam.gateFit = Camera.GateFitMode.Horizontal;
            cam.focalLength = FocalLength;
            cam.lensShift = Vector2.zero;
        }

        void Awake() { SetupLens(GetComponent<Camera>()); }

        public void Apply()
        {
            var rot = Quaternion.Euler(Pitch, 0, 0);
            transform.rotation = rot;
            transform.position = Focus - rot * Vector3.forward * Distance;
        }

        public void ResetView(Vector3 focus, float distance)
        {
            Focus = focus; Distance = distance; Apply();
        }
    }
}
