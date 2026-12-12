using Brasov;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>Physics layers used by the game (user layers, no project setup needed).</summary>
    public static class Layers
    {
        public const int Default = 0;
        public const int IgnoreRaycast = 2;
        public const int Player = 8;
        public const int Vehicle = 9;
        public const int Npc = 10;
        public const int CameraBlockers = ~((1 << IgnoreRaycast) | (1 << Player) | (1 << Npc));
        public const int Ground = ~((1 << IgnoreRaycast) | (1 << Player) | (1 << Npc) | (1 << Vehicle));
    }

    /// <summary>
    /// The one game camera: menu flyover, third person on foot, chase camera in vehicles, first person,
    /// photo mode for the phone camera and framing for conversations. Owns post-processing and the listener.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public enum Mode { Menu, Follow, Vehicle, FirstPerson, Photo, Dialogue, Fixed }

        public Camera Cam { get; private set; }
        public PostFx Post { get; } = new PostFx();
        public Mode CurrentMode { get; private set; } = Mode.Menu;
        public float Yaw => _yaw;
        public float Pitch => _pitch;
        /// <summary>Flat forward of the camera (for movement relative to the view).</summary>
        public Vector3 FlatForward { get { var f = transform.forward; f.y = 0f; return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward; } }
        public Vector3 FlatRight { get { var r = transform.right; r.y = 0f; return r.sqrMagnitude > 1e-4f ? r.normalized : Vector3.right; } }
        public float PhotoZoom { get; private set; } = 1f;
        /// <summary>0 = clear, 1 = black: the menu flyover fades between shots.</summary>
        public float MenuFade { get; private set; }
        /// <summary>Ground height lookup so the flyover never dives into Tâmpa.</summary>
        public System.Func<Vector3, float> GroundAt;
        public const float MenuShotSeconds = 22f;

        Transform _target;
        Rigidbody _targetBody;
        float _yaw, _pitch = 12f, _distance = 4.2f, _vehicleDistance = 6.5f, _vehicleHeight = 2.2f;
        float _lookReturnTimer, _shake, _fov = 70f, _baseFov = 70f, _menuAngle, _fixedFov;
        Vector3 _menuFocus, _smoothPos, _dialogueA, _dialogueB, _velocity;
        bool _firstPersonInVehicle;
        GameSettings _settings;
        Vector3[] _menuShots;
        int _menuShot;
        float _menuTimer;

        public static CameraRig Create(GameSettings s)
        {
            var go = new GameObject("GameCamera");
            go.SetActive(false);
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = 0.12f;
            cam.farClipPlane = 4000f;
            cam.allowHDR = true;
#if !UNITY_6000_7_OR_NEWER
            cam.useOcclusionCulling = false; // deprecated in 6.7; the generated city has no baked occlusion data either way
#endif
            go.AddComponent<AudioListener>();
            var rig = go.AddComponent<CameraRig>();
            rig.Cam = cam;
            rig._settings = s;
            rig.Post.Attach(cam, s);
            cam.renderingPath = rig.Post.Available ? RenderingPath.DeferredShading : RenderingPath.Forward;
            rig.ApplySettings(s);
            go.SetActive(true);
            DontDestroyOnLoad(go);
            return rig;
        }

        public void ApplySettings(GameSettings s)
        {
            _settings = s;
            _baseFov = s?.fieldOfView ?? 70f;
            Cam.farClipPlane = Mathf.Max(800f, (s?.viewDistance ?? 2200f) + 400f);
            float[] distances = new float[32];
            distances[Layers.Npc] = s != null && s.preset == QualityPreset.Low ? 90f : 160f;
            Cam.layerCullDistances = distances;
            Cam.layerCullSpherical = true;
            Post.Apply(s);
        }

        public void SetMenu(Vector3 focus)
        {
            CurrentMode = Mode.Menu;
            _menuFocus = focus;
            _menuShots = null;
            _target = null;
            _targetBody = null;
            Post.Cut();
        }

        /// <summary>The main menu flyover: orbits each point in turn, fading between them.</summary>
        public void SetMenuShots(System.Collections.Generic.IList<Vector3> shots)
        {
            if (shots == null || shots.Count == 0) return;
            SetMenu(shots[0]);
            _menuShots = new Vector3[shots.Count];
            shots.CopyTo(_menuShots, 0);
            _menuShot = 0;
            _menuTimer = 0f;
        }

        public void Follow(Transform target)
        {
            if (CurrentMode == Mode.Menu || CurrentMode == Mode.Fixed) Post.Cut();
            CurrentMode = Mode.Follow;
            _target = target;
            _targetBody = null;
        }

        public void FollowVehicle(Transform vehicle, Rigidbody body, float length, float height)
        {
            CurrentMode = _firstPersonInVehicle ? Mode.FirstPerson : Mode.Vehicle;
            _target = vehicle;
            _targetBody = body;
            _smoothPos = Vector3.zero;
            _velocity = Vector3.zero;
            _vehicleDistance = Mathf.Clamp(length * 1.25f + 1.5f, 5.5f, 18f);
            _vehicleHeight = Mathf.Clamp(height * 1.1f + 0.5f, 2f, 5.5f);
        }

        public void ToggleFirstPerson()
        {
            if (CurrentMode == Mode.Vehicle) { _firstPersonInVehicle = true; CurrentMode = Mode.FirstPerson; }
            else if (CurrentMode == Mode.FirstPerson && _targetBody != null) { _firstPersonInVehicle = false; CurrentMode = Mode.Vehicle; }
            else if (CurrentMode == Mode.Follow) CurrentMode = Mode.FirstPerson;
            else if (CurrentMode == Mode.FirstPerson) CurrentMode = Mode.Follow;
        }

        public void Photo(bool on)
        {
            if (on) { CurrentMode = Mode.Photo; PhotoZoom = 1f; }
            else CurrentMode = _targetBody != null ? Mode.Vehicle : Mode.Follow;
        }

        /// <summary>Frames a conversation between two points (speaker heads).</summary>
        public void Dialogue(Vector3 playerHead, Vector3 npcHead)
        {
            CurrentMode = Mode.Dialogue;
            _dialogueA = playerHead;
            _dialogueB = npcHead;
        }

        public void EndDialogue() => CurrentMode = _targetBody != null ? Mode.Vehicle : Mode.Follow;

        /// <summary>A still shot; <paramref name="fov"/> 0 keeps the player's field of view.</summary>
        public void Fixed(Vector3 pos, Vector3 lookAt, float fov = 0f)
        {
            CurrentMode = Mode.Fixed;
            MenuFade = 0f;
            _fixedFov = fov;
            transform.position = pos;
            transform.rotation = Quaternion.LookRotation(lookAt - pos);
            if (fov > 0f) { _fov = fov; Cam.fieldOfView = fov; }
            Post.Cut();
        }

        public void Shake(float amount)
        {
            if (_settings == null || _settings.cameraShake) _shake = Mathf.Max(_shake, amount);
        }

        /// <summary>Mouse/stick input in degrees, zoom in wheel steps.</summary>
        public void Look(Vector2 delta, float zoom)
        {
            _yaw += delta.x;
            _pitch = Mathf.Clamp(_pitch - delta.y, CurrentMode == Mode.FirstPerson || CurrentMode == Mode.Photo ? -80f : -35f, 80f);
            if (delta.sqrMagnitude > 0.01f) _lookReturnTimer = 1.6f;
            if (CurrentMode == Mode.Follow) _distance = Mathf.Clamp(_distance - zoom * 0.6f, 1.6f, 9f);
            else if (CurrentMode == Mode.Vehicle) _vehicleDistance = Mathf.Clamp(_vehicleDistance - zoom * 0.8f, 4f, 22f);
            else if (CurrentMode == Mode.Photo) PhotoZoom = Mathf.Clamp(PhotoZoom + zoom * 0.25f, 1f, 6f);
        }

        public void SetYaw(float degrees) { _yaw = degrees; }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            float fovTarget = _baseFov;
            if (CurrentMode != Mode.Menu) MenuFade = 0f;
            if (CurrentMode == Mode.Fixed && _fixedFov > 0f) fovTarget = _fixedFov;
            switch (CurrentMode)
            {
                case Mode.Menu:
                {
                    if (_menuShots != null && _menuShots.Length > 1)
                    {
                        _menuTimer += dt;
                        if (_menuTimer >= MenuShotSeconds)
                        {
                            _menuTimer = 0f;
                            _menuShot = (_menuShot + 1) % _menuShots.Length;
                            _menuFocus = _menuShots[_menuShot];
                            _menuAngle = (_menuShot * 137f) % 360f;
                            Post.Cut();
                        }
                        float edge = Mathf.Min(_menuTimer, MenuShotSeconds - _menuTimer);
                        MenuFade = 1f - Mathf.SmoothStep(0f, 1f, edge / 1.4f);
                    }
                    else MenuFade = 0f;
                    _menuAngle += dt * 2.4f;
                    float a = _menuAngle * Mathf.Deg2Rad;
                    var pos = _menuFocus + new Vector3(Mathf.Sin(a) * 240f, 95f + Mathf.Sin(a * 0.7f) * 18f, Mathf.Cos(a) * 240f);
                    if (GroundAt != null) pos.y = Mathf.Max(pos.y, GroundAt(pos) + 40f);
                    transform.position = pos;
                    transform.rotation = Quaternion.LookRotation(_menuFocus + Vector3.up * 22f - pos);
                    fovTarget = 50f;
                    break;
                }
                case Mode.Follow:
                {
                    if (_target == null) break;
                    var pivot = _target.position + Vector3.up * 1.62f;
                    var rot = Quaternion.Euler(_pitch, _yaw, 0f);
                    var shoulder = rot * new Vector3(0.45f, 0.1f, 0f);
                    var desired = pivot + shoulder - rot * Vector3.forward * _distance;
                    var from = pivot + shoulder * 0.5f;
                    var dir = desired - from;
                    float len = dir.magnitude;
                    if (Physics.SphereCast(from, 0.22f, dir / Mathf.Max(len, 0.001f), out var hit, len, Layers.CameraBlockers, QueryTriggerInteraction.Ignore))
                        desired = from + dir.normalized * Mathf.Max(0.3f, hit.distance - 0.05f);
                    transform.position = desired;
                    transform.rotation = rot;
                    break;
                }
                case Mode.Vehicle:
                {
                    if (_target == null) break;
                    var vel = _targetBody != null ? _targetBody.Velocity() : Vector3.zero;
                    float speed = vel.magnitude;
                    // Swing back behind the car unless the player is looking around.
                    _lookReturnTimer -= dt;
                    float carYaw = _target.eulerAngles.y;
                    if (speed > 1.5f && Vector3.Dot(vel, _target.forward) < -0.5f) carYaw += 180f * Mathf.Clamp01((speed - 1.5f) / 3f);
                    if (_lookReturnTimer <= 0f)
                    {
                        _yaw = Mathf.LerpAngle(_yaw, carYaw, dt * 2.2f);
                        _pitch = Mathf.Lerp(_pitch, 10f, dt * 1.5f);
                    }
                    var rot = Quaternion.Euler(_pitch, _yaw, 0f);
                    var pivot = _target.position + Vector3.up * _vehicleHeight * 0.7f;
                    float dist = _vehicleDistance + Mathf.Clamp(speed * 0.04f, 0f, 2.5f);
                    var desired = pivot - rot * Vector3.forward * dist + Vector3.up * 0.6f;
                    var dir = desired - pivot;
                    if (Physics.SphereCast(pivot, 0.3f, dir.normalized, out var hit, dir.magnitude, Layers.CameraBlockers & ~(1 << Layers.Vehicle), QueryTriggerInteraction.Ignore))
                        desired = pivot + dir.normalized * Mathf.Max(0.5f, hit.distance - 0.1f);
                    _smoothPos = Vector3.SmoothDamp(_smoothPos == Vector3.zero ? desired : _smoothPos, desired, ref _velocity, 0.08f, Mathf.Infinity, dt);
                    transform.position = _smoothPos;
                    transform.rotation = Quaternion.LookRotation(pivot + Vector3.up * 0.4f - _smoothPos);
                    fovTarget = _baseFov + Mathf.Clamp((speed - 15f) * 0.35f, 0f, 14f);
                    break;
                }
                case Mode.FirstPerson:
                case Mode.Photo:
                {
                    if (_target == null) break;
                    Vector3 eye;
                    if (_targetBody != null && CurrentMode == Mode.FirstPerson)
                    {
                        // Free look from the driver's seat that drifts back to the road ahead.
                        _lookReturnTimer -= dt;
                        float carYaw = _target.eulerAngles.y;
                        float off = Mathf.Clamp(Mathf.DeltaAngle(carYaw, _yaw), -140f, 140f);
                        if (_lookReturnTimer <= 0f)
                        {
                            off = Mathf.Lerp(off, 0f, dt * 3f);
                            _pitch = Mathf.Lerp(_pitch, 4f, dt * 3f);
                        }
                        _yaw = carYaw + off;
                        eye = _target.TransformPoint(_seat);
                        transform.position = eye;
                        transform.rotation = _target.rotation * Quaternion.Euler(Mathf.Clamp(_pitch, -40f, 40f) * 0.7f, off, 0f);
                    }
                    else
                    {
                        eye = _target.position + Vector3.up * 1.66f;
                        transform.position = eye + Quaternion.Euler(0f, _yaw, 0f) * new Vector3(0f, 0f, 0.15f);
                        transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
                    }
                    if (CurrentMode == Mode.Photo) fovTarget = _baseFov / PhotoZoom;
                    break;
                }
                case Mode.Dialogue:
                {
                    var mid = (_dialogueA + _dialogueB) * 0.5f;
                    var side = Vector3.Cross(Vector3.up, (_dialogueB - _dialogueA).normalized);
                    var pos = _dialogueA - (_dialogueB - _dialogueA).normalized * 1.1f + side * 0.7f + Vector3.up * 0.15f;
                    transform.position = Vector3.Lerp(transform.position, pos, dt * 3f);
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(_dialogueB - transform.position + (mid - _dialogueB) * 0.15f), dt * 3f);
                    fovTarget = 45f;
                    break;
                }
            }
            if (_shake > 0.001f)
            {
                transform.position += Random.insideUnitSphere * _shake * 0.25f;
                _shake = Mathf.MoveTowards(_shake, 0f, dt * 2.5f);
            }
            _fov = Mathf.Lerp(_fov, fovTarget, dt * 4f);
            Cam.fieldOfView = _fov;
        }

        Vector3 _seat = new Vector3(-0.38f, 1.2f, 0.1f);

        /// <summary>Driver's eye point in vehicle space, for first person driving.</summary>
        public void SetSeat(Vector3 localEye) => _seat = localEye;

        /// <summary>Takes a screenshot at full resolution into the save folder.</summary>
        public static string Screenshot()
        {
            string dir = System.IO.Path.Combine(GameSettings.Folder, "screenshots");
            System.IO.Directory.CreateDirectory(dir);
            string path = System.IO.Path.Combine(dir, "brasov_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
            ScreenCapture.CaptureScreenshot(path);
            return path;
        }
    }
}
