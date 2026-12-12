using System.Collections.Generic;
using Brasov.Gfx;
using UnityEngine;
#if UNITY_6000_0_OR_NEWER
using PhysMat = UnityEngine.PhysicsMaterial;
using PhysMatCombine = UnityEngine.PhysicsMaterialCombine;
#else
using PhysMat = UnityEngine.PhysicMaterial;
using PhysMatCombine = UnityEngine.PhysicMaterialCombine;
#endif

namespace Brasov.Game
{
    /// <summary>
    /// A drivable vehicle: raycast suspension with spring/damper, tyre grip that drops on wet roads and snow,
    /// front or rear drive, automatic gearbox (for the engine note), lights, horn and siren. Traffic drives it
    /// kinematically along lanes; when something hits it hard it becomes a normal physics body.
    /// </summary>
    public sealed class VehicleController : MonoBehaviour
    {
        public VehicleModel Model { get; private set; }
        public VehicleSpec Spec { get; private set; }
        public Rigidbody Body { get; private set; }
        public Color Paint { get; private set; }
        /// <summary>Signed speed along the vehicle's forward axis, m/s.</summary>
        public float ForwardSpeed { get; private set; }
        public float SpeedKmh => Mathf.Abs(ForwardSpeed) * 3.6f;
        public float Rpm { get; private set; } = 850f;
        /// <summary>-1 reverse, 1.. forward gears.</summary>
        public int Gear { get; private set; } = 1;
        public bool LightsOn { get; set; }
        public bool SirenOn { get; set; }
        public bool HornOn { get; set; }
        public bool Braking { get; private set; }
        public bool EngineRunning { get; set; } = true;
        public float Health { get; private set; } = 1f;
        public PlayerController Driver { get; set; }
        /// <summary>Driven by the traffic system (kinematic, on lanes).</summary>
        public bool Traffic { get; set; }
        /// <summary>Left on the street (traffic car that was hit, a car the player stepped out of).</summary>
        public bool Abandoned { get; set; }
        /// <summary>Id of the player's own vehicle record, or null.</summary>
        public string OwnedBy { get; set; }
        public bool JobVehicle { get; set; }
        public bool Stolen { get; set; }
        /// <summary>The surface grip used last physics step (1 = dry asphalt).</summary>
        public float Grip { get; private set; } = 1f;
        public bool Grounded { get; private set; }
        public float Length => Spec.length;
        public float Width => Spec.width;
        public Vector3 Velocity => Body.isKinematic ? _kinematicVelocity : Body.Velocity();

        public event System.Action<VehicleController, float> Crashed;

        const float SuspensionTravel = 0.3f;
        const float RestCompression = 0.4f;
        static readonly float[] Ratios = { 3.6f, 2.1f, 1.45f, 1.08f, 0.86f, 0.72f };
        const float FinalDrive = 4.1f;

        float _throttle, _brake, _steer, _steerSmooth;
        bool _handbrake;
        Vector3[] _wheelLocal;
        Transform[] _wheelPivot, _wheelMesh;
        Quaternion[] _wheelFlip;
        float[] _compression, _lastCompression, _spin;
        bool[] _wheelGrounded;
        float _springK, _damperC, _drag, _maxForce, _brakeForce;
        bool _rearDrive;
        MeshRenderer _renderer;
        Material[] _matsLit, _matsUnlit, _matsBraking, _matsBrakeDay;
        int _lightState = -1;
        Light[] _headlights;
        Light _beaconA, _beaconB;
        AudioSource _engine, _horn, _siren;
        Vector3 _kinematicVelocity, _lastKinematicPos;
        float _beaconTimer, _crashCooldown;
        bool _bigVehicle;

        static readonly Dictionary<int, Material> BrightTail = new Dictionary<int, Material>();

        // ------------------------------------------------------------------ creation

        /// <summary>Builds a vehicle GameObject from the procedural meshes.</summary>
        public static VehicleController Create(VehicleModel model, Color paint, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            var lib = GameRoot.I.Materials;
            var spec = model.Spec;
            var go = new GameObject("Vehicle_" + model.id);
            go.SetActive(false);
            go.layer = Layers.Vehicle;
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);

            var v = go.AddComponent<VehicleController>();
            v.Model = model;
            v.Spec = spec;
            v.Paint = paint;
            v._bigVehicle = model.body == VehicleBody.Bus || model.body == VehicleBody.Truck || model.body == VehicleBody.GarbageTruck || model.body == VehicleBody.FireTruck;
            v._rearDrive = v._bigVehicle || model.body == VehicleBody.Pickup;

            // Body mesh (without wheels).
            var md = new MeshData(4096) { name = "veh_" + model.id };
            VehicleMesher.Body(md, model.body, 0, -1, false, model.extras);
            var arrays = MeshArrays.From(md);
            var mesh = arrays.ToMesh();
            var mats = arrays.Materials(lib);
            int paintSlot = -1;
            for (int i = 0; i < arrays.materials.Length; i++)
                if (MatId.Slot(arrays.materials[i]) == MatSlot.CarPaint) { mats[i] = lib.Tinted(arrays.materials[i], paint); paintSlot = i; }
            var bodyGo = SceneUtil.MeshObject("Body", go.transform, mesh, mats, UnityEngine.Rendering.ShadowCastingMode.On, Layers.Vehicle);
            v._renderer = bodyGo.GetComponent<MeshRenderer>();
            v.BuildLightMaterials(arrays.materials, mats);

            // Wheels.
            var wm = new MeshData(256) { name = "wheel" };
            VehicleMesher.Wheel(wm, spec.wheelRadius, spec.wheelWidth, 0);
            var wa = MeshArrays.From(wm);
            var wheelMesh = wa.ToMesh();
            var wheelMats = wa.Materials(lib);
            var wp = VehicleMesher.WheelPositions(spec);
            v._wheelLocal = new Vector3[4];
            v._wheelPivot = new Transform[4];
            v._wheelMesh = new Transform[4];
            v._wheelFlip = new Quaternion[4];
            for (int i = 0; i < 4; i++)
            {
                v._wheelLocal[i] = wp[i].ToUnity();
                var pivot = new GameObject("WheelPivot" + i).transform;
                pivot.SetParent(go.transform, false);
                pivot.localPosition = v._wheelLocal[i];
                var w = SceneUtil.MeshObject("Wheel" + i, pivot, wheelMesh, wheelMats, UnityEngine.Rendering.ShadowCastingMode.On, Layers.Vehicle);
                v._wheelFlip[i] = wp[i].x < 0 ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
                w.transform.localRotation = v._wheelFlip[i];
                v._wheelPivot[i] = pivot;
                v._wheelMesh[i] = w.transform;
            }
            v._compression = new float[4];
            v._lastCompression = new float[4];
            v._spin = new float[4];
            v._wheelGrounded = new bool[4];

            // Collision box above the wheels, slippery so the car slides along walls instead of sticking.
            var box = go.AddComponent<BoxCollider>();
            float bottom = spec.clearance + 0.06f;
            box.size = new Vector3(spec.width * 0.96f, spec.height - bottom - 0.05f, spec.length * 0.97f);
            box.center = new Vector3(0f, bottom + box.size.y * 0.5f, 0f);
            box.sharedMaterial = SlipperyMaterial;

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = spec.mass;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.centerOfMass = new Vector3(0f, spec.height * (v._bigVehicle ? 0.32f : 0.27f), v._bigVehicle ? -0.2f : 0.15f);
            rb.SetDamping(0.02f, 0.6f);
            v.Body = rb;

            float quarterWeight = spec.mass * 9.81f * 0.25f;
            v._springK = quarterWeight / RestCompression;
            float kEff = v._springK / SuspensionTravel;
            v._damperC = 2f * Mathf.Sqrt(kEff * spec.mass * 0.25f) * 0.38f * SuspensionTravel;
            float area = spec.width * spec.height * 0.85f;
            float cd = model.body == VehicleBody.Bus ? 0.65f : v._bigVehicle ? 0.6f : model.body == VehicleBody.Van ? 0.4f : 0.32f;
            v._drag = 0.5f * 1.2f * cd * area;
            v._maxForce = spec.mass * (v._bigVehicle ? 1.6f : 3.4f) * model.powerFactor;
            v._brakeForce = spec.mass * 8.5f * 0.25f;

            if (model.siren)
            {
                v._beaconA = MakeBeacon(go.transform, new Vector3(-0.35f, spec.height + 0.15f, 0f), new Color(0.2f, 0.4f, 1f));
                v._beaconB = MakeBeacon(go.transform, new Vector3(0.35f, spec.height + 0.15f, 0f), model.role == Brasov.Jobs.VehicleNeed.Police ? new Color(1f, 0.15f, 0.15f) : new Color(0.2f, 0.4f, 1f));
            }

            go.SetActive(true);
            v._lastKinematicPos = position;
            return v;
        }

        static PhysMat _slippery;
        static PhysMat SlipperyMaterial
        {
            get
            {
                if (_slippery == null)
                    _slippery = new PhysMat("VehicleBody") { dynamicFriction = 0.15f, staticFriction = 0.2f, bounciness = 0.05f, frictionCombine = PhysMatCombine.Minimum };
                return _slippery;
            }
        }

        static Light MakeBeacon(Transform parent, Vector3 local, Color c)
        {
            var go = new GameObject("Beacon");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = 14f;
            l.intensity = 0f;
            l.color = c;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForcePixel;
            l.enabled = false;
            return l;
        }

        void BuildLightMaterials(int[] ids, Material[] lit)
        {
            var lib = GameRoot.I.Materials;
            _matsLit = (Material[])lit.Clone();
            _matsUnlit = (Material[])lit.Clone();
            _matsBraking = (Material[])lit.Clone();
            _matsBrakeDay = (Material[])lit.Clone();
            for (int i = 0; i < ids.Length; i++)
            {
                var slot = MatId.Slot(ids[i]);
                if (slot == MatSlot.HeadLight)
                {
                    _matsUnlit[i] = lib.LightsOff(ids[i]);
                    _matsBrakeDay[i] = lib.LightsOff(ids[i]);
                }
                else if (slot == MatSlot.TailLight)
                {
                    _matsUnlit[i] = lib.LightsOff(ids[i]);
                    if (!BrightTail.TryGetValue(ids[i], out var bright) || bright == null)
                    {
                        bright = new Material(lit[i]) { name = lit[i].name + "_brake" };
                        foreach (var prop in new[] { "_EmissionColor", "_EmissiveColor" })
                            if (bright.HasProperty(prop)) bright.SetColor(prop, bright.GetColor(prop) * 2.8f);
                        BrightTail[ids[i]] = bright;
                    }
                    _matsBraking[i] = bright;
                    _matsBrakeDay[i] = bright;
                }
            }
        }

        void OnDestroy()
        {
            // The body and wheel meshes are unique to this vehicle.
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && (mf.name == "Body" || mf.name == "Wheel0")) Destroy(mf.sharedMesh);
        }

        // ------------------------------------------------------------------ control

        /// <summary>Driver input, called every frame by the player or the AI.</summary>
        public void SetInputs(float throttle, float brake, float steer, bool handbrake)
        {
            _throttle = Mathf.Clamp(throttle, -1f, 1f);
            _brake = Mathf.Clamp01(brake);
            _steer = Mathf.Clamp(steer, -1f, 1f);
            _handbrake = handbrake;
        }

        public void SetKinematic(bool kinematic)
        {
            if (Body.isKinematic == kinematic) return;
            if (!kinematic)
            {
                Body.isKinematic = false;
                Body.SetVelocity(_kinematicVelocity);
            }
            else
            {
                Body.isKinematic = true;
            }
            _lastKinematicPos = transform.position;
        }

        /// <summary>Moves a kinematic (traffic) vehicle. Call from FixedUpdate-time code.</summary>
        public void MoveKinematic(Vector3 position, Quaternion rotation, float dt)
        {
            if (dt > 0f) _kinematicVelocity = (position - _lastKinematicPos) / dt;
            _lastKinematicPos = position;
            Body.MovePosition(position);
            Body.MoveRotation(rotation);
            ForwardSpeed = Vector3.Dot(_kinematicVelocity, rotation * Vector3.forward);
            Braking = _brake > 0.1f;
        }

        /// <summary>Teleports (and stops) the vehicle.</summary>
        public void Place(Vector3 position, Quaternion rotation)
        {
            if (!Body.isKinematic)
            {
                Body.SetVelocity(Vector3.zero);
                Body.angularVelocity = Vector3.zero;
            }
            Body.position = position;
            Body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            _lastKinematicPos = position;
            _kinematicVelocity = Vector3.zero;
        }

        /// <summary>Where the driver gets out: the left door, or the right one when blocked.</summary>
        public Vector3 ExitPoint(out bool clear)
        {
            var spec = Spec;
            foreach (float side in new[] { -1f, 1f })
            {
                var p = transform.TransformPoint(new Vector3(side * (spec.width * 0.5f + 0.55f), 0.1f, spec.driverSeat.z));
                if (!Physics.CheckCapsule(p + Vector3.up * 0.35f, p + Vector3.up * 1.5f, 0.3f, ~((1 << Layers.Player) | (1 << Layers.IgnoreRaycast) | (1 << Layers.Npc)), QueryTriggerInteraction.Ignore))
                {
                    clear = true;
                    return p;
                }
            }
            clear = false;
            return transform.TransformPoint(new Vector3(0f, spec.height + 0.2f, 0f));
        }

        /// <summary>Driver eye point in vehicle space (first person).</summary>
        public Vector3 EyePoint => Spec.driverSeat.ToUnity() + new Vector3(0f, _bigVehicle ? 0.85f : 0.62f, 0f);

        /// <summary>Seat point for the driver's body (pelvis on the seat).</summary>
        public Vector3 SeatPoint => Spec.driverSeat.ToUnity() + new Vector3(0f, -0.5f, 0f);

        // ------------------------------------------------------------------ physics

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (dt <= 0f) return;
            _crashCooldown -= dt;
            if (Body.isKinematic) return;

            var up = transform.up;
            var fwd = transform.forward;
            var vel = Body.Velocity();
            ForwardSpeed = Vector3.Dot(vel, fwd);
            float speed = vel.magnitude;

            // Weather grip: wet roads, snow and ice.
            var atm = GameRoot.I.World != null ? GameRoot.I.World.Atmosphere : null;
            float wet = atm != null ? atm.Wetness : 0f, snow = atm != null ? atm.SnowCover : 0f;
            float weatherGrip = Mathf.Lerp(1f, 0.82f, wet) * Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(snow * 1.3f));

            _steerSmooth = Mathf.MoveTowards(_steerSmooth, _steer, dt * (Mathf.Abs(_steer) > Mathf.Abs(_steerSmooth) ? 2.6f : 4f));
            float maxSteer = Mathf.Lerp(_bigVehicle ? 40f : 36f, 6f, Mathf.Clamp01(speed / 34f));
            float steerAngle = _steerSmooth * maxSteer;

            // Throttle / brake / reverse logic: braking to a stop then holding brake reverses.
            float throttle = EngineRunning && Health > 0.05f ? _throttle : 0f;
            float brake = _brake;
            if (brake > 0.1f && ForwardSpeed < 1.2f && throttle <= 0.05f) { throttle = -brake * 0.6f; brake = 0f; }
            if (throttle > 0.05f && ForwardSpeed < -1f) { brake = Mathf.Max(brake, throttle); throttle = 0f; }
            if (throttle < -0.05f && ForwardSpeed > 1.5f) { brake = Mathf.Max(brake, -throttle); throttle = 0f; }
            Braking = brake > 0.1f;

            float power = Spec.enginePower * 1000f * 0.75f * Model.powerFactor;
            float topSpeed = Spec.maxSpeedKmh / 3.6f;
            float driveForce = 0f;
            if (Mathf.Abs(throttle) > 0.01f)
            {
                driveForce = Mathf.Min(power / Mathf.Max(4f, Mathf.Abs(ForwardSpeed)), _maxForce) * throttle;
                if (throttle > 0f && ForwardSpeed > topSpeed) driveForce = 0f;
                if (throttle < 0f) driveForce = Mathf.Max(driveForce, -_maxForce * 0.45f);
                if (throttle < 0f && ForwardSpeed < -8f) driveForce = 0f;
            }

            int grounded = 0;
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                var mount = transform.TransformPoint(_wheelLocal[i] + Vector3.up * SuspensionTravel * (1f - RestCompression));
                float maxDist = SuspensionTravel + Spec.wheelRadius;
                _lastCompression[i] = _compression[i];
                if (Physics.Raycast(mount, -up, out var hit, maxDist, Layers.Ground, QueryTriggerInteraction.Ignore))
                {
                    grounded++;
                    _wheelGrounded[i] = true;
                    float comp = Mathf.Clamp01(1f - (hit.distance - Spec.wheelRadius) / SuspensionTravel);
                    _compression[i] = comp;
                    float compVel = (comp - _lastCompression[i]) / dt;
                    float normal = Mathf.Max(0f, comp * _springK + compVel * _damperC);
                    Body.AddForceAtPosition(up * normal, mount);

                    float surface = hit.collider is TerrainCollider ? 0.72f : 1f;
                    float mu = 1.05f * weatherGrip * surface;
                    Grip = mu;
                    var wheelFwd = front ? Quaternion.AngleAxis(steerAngle, up) * fwd : fwd;
                    var wheelRight = Vector3.Cross(up, wheelFwd);
                    var pv = Body.GetPointVelocity(hit.point);
                    float vLong = Vector3.Dot(pv, wheelFwd);
                    float vLat = Vector3.Dot(pv, wheelRight);
                    float gripLimit = mu * normal;

                    float latStiff = (!front && _handbrake) ? 0.25f : 0.85f;
                    float lat = -vLat * Body.mass * 0.25f / dt * latStiff;
                    float lng = 0f;
                    bool driven = _rearDrive ? !front : front;
                    if (driven) lng += driveForce * 0.5f;
                    float brakeHere = brake * _brakeForce * (front ? 1.2f : 0.8f);
                    if (!front && _handbrake) brakeHere = Mathf.Max(brakeHere, _brakeForce * 1.3f);
                    if (brakeHere > 0f)
                    {
                        float stop = Mathf.Abs(vLong) * Body.mass * 0.25f / dt;
                        lng -= Mathf.Sign(vLong) * Mathf.Min(brakeHere, stop);
                    }
                    // Rolling resistance.
                    lng -= vLong * Spec.mass * 0.25f * 0.015f;

                    var f = new Vector2(lat, lng);
                    float limit = gripLimit * ((!front && _handbrake) ? 0.6f : 1f);
                    if (f.magnitude > limit) f *= limit / f.magnitude;
                    Body.AddForceAtPosition(wheelRight * f.x + wheelFwd * f.y, hit.point);
                }
                else
                {
                    _wheelGrounded[i] = false;
                    _compression[i] = 0f;
                }
            }
            Grounded = grounded >= 2;

            // Anti-roll bars.
            for (int axle = 0; axle < 2; axle++)
            {
                int l = axle * 2, r = l + 1;
                float diff = (_compression[l] - _compression[r]) * _springK * 0.6f;
                if (_wheelGrounded[l]) Body.AddForceAtPosition(-up * diff, transform.TransformPoint(_wheelLocal[l]));
                if (_wheelGrounded[r]) Body.AddForceAtPosition(up * diff, transform.TransformPoint(_wheelLocal[r]));
            }

            // Air drag.
            if (speed > 0.5f) Body.AddForce(-vel.normalized * _drag * speed * speed);

            // Gentle self-righting when the car rolled onto its side (no one wants to walk home).
            if (Vector3.Dot(up, Vector3.up) < 0.3f && speed < 2f)
                Body.AddTorque(Vector3.Cross(up, Vector3.up) * Body.mass * 6f, ForceMode.Force);

            UpdateGearbox(throttle);
        }

        void UpdateGearbox(float throttle)
        {
            float wheelRpm = Mathf.Abs(ForwardSpeed) / (2f * Mathf.PI * Spec.wheelRadius) * 60f;
            if (throttle < -0.05f && ForwardSpeed < 0.5f) Gear = -1;
            else if (Gear < 1) Gear = 1;
            float ratio = Gear < 0 ? 3.5f : Ratios[Mathf.Clamp(Gear - 1, 0, Ratios.Length - 1)];
            float rpm = wheelRpm * ratio * FinalDrive;
            if (Gear > 0)
            {
                if (rpm > 5600f && Gear < Ratios.Length) Gear++;
                else if (rpm < 2000f && Gear > 1) Gear--;
                ratio = Ratios[Gear - 1];
                rpm = wheelRpm * ratio * FinalDrive;
            }
            float idle = _bigVehicle ? 650f : 850f;
            rpm = Mathf.Max(idle + Mathf.Abs(throttle) * 900f * (Grounded ? 0.3f : 1f), rpm);
            Rpm = Mathf.Lerp(Rpm, Mathf.Min(rpm, _bigVehicle ? 2600f : 6400f), 0.25f);
        }

        void OnCollisionEnter(Collision c)
        {
            float impulse = c.impulse.magnitude;
            float severity = impulse / Mathf.Max(1f, Spec.mass);
            if (severity < 2.5f || _crashCooldown > 0f) return;
            _crashCooldown = 0.4f;
            Health = Mathf.Max(0f, Health - severity * 0.012f);
            if (Health <= 0.05f) EngineRunning = false;
            Crashed?.Invoke(this, severity);
            if (Traffic && severity > 3f) GameRoot.I.Session?.Traffic?.OnTrafficCarHit(this);
            GameRoot.I.Audio?.Impact(c.contactCount > 0 ? c.GetContact(0).point : transform.position, Mathf.Clamp01(severity / 12f));
        }

        public void Repair()
        {
            Health = 1f;
            EngineRunning = true;
        }

        // ------------------------------------------------------------------ visuals and sound

        void Update()
        {
            float dt = Time.deltaTime;
            if (Body.isKinematic && dt > 0f)
            {
                // Traffic: no suspension simulation, keep wheels at rest height.
                for (int i = 0; i < 4; i++) _compression[i] = RestCompression;
            }
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                var pivot = _wheelPivot[i];
                float offset = (_compression[i] - RestCompression) * SuspensionTravel;
                if (!Body.isKinematic && !_wheelGrounded[i]) offset = -RestCompression * SuspensionTravel;
                pivot.localPosition = _wheelLocal[i] + Vector3.up * offset;
                float steer = front ? _steerSmooth * Mathf.Lerp(36f, 6f, Mathf.Clamp01(SpeedKmh / 120f)) : 0f;
                if (Body.isKinematic) steer = front ? _steer * 25f : 0f;
                pivot.localRotation = Quaternion.Euler(0f, steer, 0f);
                bool locked = !front && _handbrake && !Body.isKinematic;
                if (!locked) _spin[i] = (_spin[i] + ForwardSpeed / Spec.wheelRadius * Mathf.Rad2Deg * dt) % 360f;
                _wheelMesh[i].localRotation = Quaternion.Euler(_spin[i], 0f, 0f) * _wheelFlip[i];
            }
            UpdateLights(dt);
            UpdateAudio(dt);
        }

        void UpdateLights(float dt)
        {
            int state = LightsOn ? (Braking ? 2 : 1) : (Braking ? 3 : 0);
            if (state != _lightState)
            {
                _lightState = state;
                if (state == 0) _renderer.sharedMaterials = _matsUnlit;
                else if (state == 1) _renderer.sharedMaterials = _matsLit;
                else if (state == 2) _renderer.sharedMaterials = _matsBraking;
                else _renderer.sharedMaterials = _matsBrakeDay; // daylight braking: tail lamps only
            }

            // Real headlights only for the car the player drives (lights are expensive).
            bool wantLights = LightsOn && Driver != null && Driver.IsLocalPlayer;
            if (wantLights && _headlights == null) CreateHeadlights();
            if (_headlights != null) foreach (var l in _headlights) if (l.enabled != wantLights) l.enabled = wantLights;

            if (_beaconA != null)
            {
                bool on = SirenOn;
                _beaconTimer += dt;
                float phase = Mathf.Repeat(_beaconTimer * 2.2f, 1f);
                _beaconA.enabled = on && phase < 0.5f;
                _beaconB.enabled = on && phase >= 0.5f;
                _beaconA.intensity = _beaconB.intensity = 6f;
            }
        }

        void CreateHeadlights()
        {
            _headlights = new Light[2];
            var h = Spec.headlight.ToUnity();
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Headlight" + i);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(i == 0 ? -h.x : h.x, h.y, h.z + 0.05f);
                go.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.range = 55f;
                l.spotAngle = 62f;
                l.intensity = 2.6f;
                l.color = new Color(1f, 0.95f, 0.85f);
                l.shadows = i == 0 ? LightShadows.Soft : LightShadows.None;
                l.renderMode = LightRenderMode.ForcePixel;
                _headlights[i] = l;
            }
        }

        void UpdateAudio(float dt)
        {
            var audio = GameRoot.I.Audio;
            if (audio == null) return;
            var listener = GameRoot.I.Rig != null ? GameRoot.I.Rig.transform.position : transform.position;
            float dist = Vector3.Distance(listener, transform.position);
            bool near = dist < 70f && EngineRunning;
            if (near && _engine == null)
            {
                _engine = audio.CreateLoop(transform, _bigVehicle ? audio.DieselClip : audio.EngineClip, 60f);
                _engine.transform.localPosition = new Vector3(0f, 0.6f, Spec.length * (_rearDrive && _bigVehicle ? -0.35f : 0.35f));
            }
            if (_engine != null)
            {
                if (_engine.enabled != near) _engine.enabled = near;
                if (near)
                {
                    float basePitch = _bigVehicle ? Rpm / 900f : Rpm / 1700f + 0.35f;
                    _engine.pitch = Mathf.Clamp(basePitch, 0.6f, 2.6f);
                    float load = Mathf.Abs(_throttle);
                    _engine.volume = audio.EffectsVolume * (Driver != null && Driver.IsLocalPlayer ? 0.35f + load * 0.35f : 0.18f + load * 0.15f);
                    if (!_engine.isPlaying) _engine.Play();
                }
            }
            if (HornOn && _horn == null) _horn = audio.CreateLoop(transform, audio.HornClip, 120f);
            if (_horn != null)
            {
                _horn.volume = audio.EffectsVolume * 0.8f;
                if (HornOn && !_horn.isPlaying) _horn.Play();
                else if (!HornOn && _horn.isPlaying) _horn.Stop();
            }
            if (SirenOn && _siren == null) _siren = audio.CreateLoop(transform, audio.SirenClip, 250f);
            if (_siren != null)
            {
                _siren.volume = audio.EffectsVolume * 0.75f;
                if (SirenOn && !_siren.isPlaying) _siren.Play();
                else if (!SirenOn && _siren.isPlaying) _siren.Stop();
            }
        }
    }
}
