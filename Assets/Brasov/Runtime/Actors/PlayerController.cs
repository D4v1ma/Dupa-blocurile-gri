using Brasov.Gfx;
using Brasov.Sim;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// The player on foot (CharacterController, camera-relative movement, sprint with stamina, jumping, swimming
    /// in Noua lake, fall damage) and at the wheel (inputs go to the <see cref="VehicleController"/>).
    /// </summary>
    public sealed class PlayerController : MonoBehaviour
    {
        public CharacterPuppet Puppet { get; private set; }
        public CharacterController Body { get; private set; }
        public VehicleController Vehicle { get; private set; }
        public bool InVehicle => Vehicle != null;
        public bool IsLocalPlayer => true;
        public Vector3 Position => InVehicle ? Vehicle.transform.position : transform.position;
        public V2 MapPos { get { var p = Position; return new V2(p.x, p.z); } }
        /// <summary>Heading in degrees (Unity convention, clockwise from north/+z).</summary>
        public float YawDegrees => InVehicle ? Vehicle.transform.eulerAngles.y : transform.eulerAngles.y;
        /// <summary>Heading in radians, clockwise from north (core convention).</summary>
        public float YawRadians => YawDegrees * Mathf.Deg2Rad;
        public float Speed { get; private set; }
        /// <summary>For needs: 0.3 idle, 1 walking or driving, 2 running.</summary>
        public float Activity { get; private set; } = 0.3f;
        public bool Running { get; private set; }
        public bool Swimming { get; private set; }
        public bool Grounded { get; private set; } = true;
        public bool Crouching { get; private set; }
        public float Stamina { get; private set; } = 1f;
        public Vector3 HeadPosition => Puppet != null ? Puppet.Head.position + Vector3.up * 0.12f : Position + Vector3.up * 1.65f;

        GameSession _session;
        Vector3 _horizontal;
        float _verticalVel, _airTime, _fallStartY;
        bool _wasGrounded = true;

        public const float WalkSpeed = 2.1f, SprintSpeed = 5.6f, CrouchSpeed = 1.1f, SwimSpeed = 1.3f;

        public static PlayerController Create(GameSession session, Appearance look, Vector3 position, float yawDegrees, Transform parent)
        {
            var go = new GameObject("Player");
            go.layer = Layers.Player;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
            var cc = go.AddComponent<CharacterController>();
            float h = 1.78f * Mathf.Clamp(look != null ? look.height : 1f, 0.85f, 1.15f);
            cc.height = h;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, h * 0.5f, 0f);
            cc.stepOffset = 0.42f;
            cc.slopeLimit = 52f;
            cc.skinWidth = 0.04f;
            cc.minMoveDistance = 0f;
            var p = go.AddComponent<PlayerController>();
            p.Body = cc;
            p._session = session;
            p.Puppet = CharacterPuppet.Create(look, go.transform, Layers.Player, 0);
            p.Puppet.Footstep += p.OnFootstep;
            return p;
        }

        public void SetLook(Appearance look)
        {
            Puppet.SetLook(look);
            float h = 1.78f * Mathf.Clamp(look.height, 0.85f, 1.15f);
            Body.height = h;
            Body.center = new Vector3(0f, h * 0.5f, 0f);
        }

        // ------------------------------------------------------------------ update

        public void Tick(InputService input, bool controls, float dt)
        {
            if (dt <= 0f) return;
            if (InVehicle) TickDriving(input, controls, dt);
            else TickWalking(input, controls, dt);
        }

        void TickWalking(InputService input, bool controls, float dt)
        {
            var rig = GameRoot.I.Rig;
            var move = controls ? input.Move : Vector2.zero;
            if (move.sqrMagnitude > 1f) move.Normalize();
            var wish = rig.FlatForward * move.y + rig.FlatRight * move.x;
            float amount = move.magnitude;

            if (controls && input.CrouchPressed) Crouching = !Crouching;
            bool sprint = controls && input.SprintHeld && amount > 0.2f && Stamina > 0.02f && !Swimming;
            if (sprint) Crouching = false;
            Running = sprint;
            Stamina = Mathf.Clamp01(Stamina + (sprint ? -dt / 14f : dt / 7f));

            float needsFactor = _session.SpeedFactor;
            float target = Swimming ? SwimSpeed : Crouching ? CrouchSpeed : sprint ? SprintSpeed : WalkSpeed;
            var desired = wish.normalized * target * Mathf.Clamp01(amount * 1.2f) * needsFactor;
            float accel = Grounded || Swimming ? 12f : 2.5f;
            _horizontal = Vector3.MoveTowards(_horizontal, desired, accel * dt);

            // Face where we walk (or where the camera looks in first person / photo mode).
            if (rig.CurrentMode == CameraRig.Mode.FirstPerson || rig.CurrentMode == CameraRig.Mode.Photo)
                transform.rotation = Quaternion.Euler(0f, rig.Yaw, 0f);
            else if (_horizontal.sqrMagnitude > 0.04f)
            {
                var face = Quaternion.LookRotation(new Vector3(_horizontal.x, 0f, _horizontal.z));
                transform.rotation = Quaternion.RotateTowards(transform.rotation, face, 600f * dt);
            }

            // Water: Noua lake is the only place deep enough to swim.
            var city = GameRoot.I.City;
            var pos = transform.position;
            float ground = GameRoot.I.World.GroundHeight(pos.x, pos.z);
            bool water = city != null && city.lakeLevel > -1000f && ground < city.lakeLevel - 1.1f && pos.y < city.lakeLevel - 0.9f;
            Swimming = water;

            if (Swimming)
            {
                float targetY = city.lakeLevel - 1.35f;
                _verticalVel = (targetY - pos.y) * 3f;
                _airTime = 0f;
                _fallStartY = pos.y;
            }
            else if (Grounded)
            {
                if (_verticalVel < 0f) _verticalVel = -2f;
                if (controls && input.JumpPressed && !Crouching)
                {
                    _verticalVel = 4.7f;
                    Grounded = false;
                }
            }
            else _verticalVel -= 19.6f * dt;

            var flags = Body.Move((_horizontal + Vector3.up * _verticalVel) * dt);
            Grounded = (flags & CollisionFlags.Below) != 0 || Body.isGrounded;
            if ((flags & CollisionFlags.Above) != 0 && _verticalVel > 0f) _verticalVel = 0f;

            // Fall damage when landing hard.
            if (!Grounded && _wasGrounded) _fallStartY = transform.position.y;
            if (Grounded && !_wasGrounded)
            {
                float drop = _fallStartY - transform.position.y;
                if (drop > 4.5f) _session.Hurt((drop - 4.5f) * 9f, new LocText("A bad fall", "O căzătură urâtă"));
                if (drop > 1.5f) GameRoot.I.Rig.Shake(Mathf.Clamp01(drop / 10f) * 0.6f);
            }
            _wasGrounded = Grounded;
            _airTime = Grounded ? 0f : _airTime + dt;

            // Safety net: fell through the world.
            if (transform.position.y < ground - 6f)
            {
                var p = transform.position;
                Teleport(new Vector3(p.x, GameRoot.I.World.SurfaceHeight(p.x, p.z) + 0.3f, p.z), transform.eulerAngles.y);
            }

            Speed = new Vector2(_horizontal.x, _horizontal.z).magnitude;
            Activity = Speed > 4f ? 2f : Speed > 0.3f ? 1f : 0.3f;
            Puppet.CurrentPose = CharacterPuppet.Pose.Stand;
            Puppet.Animate(Swimming ? Speed * 0.6f : Speed, dt, Grounded || Swimming);
        }

        void TickDriving(InputService input, bool controls, float dt)
        {
            var v = Vehicle;
            float throttle = controls ? input.Throttle : 0f;
            float brake = controls ? input.Brake : 0f;
            float steer = controls ? input.Steer : 0f;
            bool hand = controls && input.HandbrakeHeld;
            v.SetInputs(throttle, brake, steer, hand);
            if (controls)
            {
                v.HornOn = input.HornHeld;
                if (input.LightsPressed) v.LightsOn = !v.LightsOn;
                if (input.SirenPressed && v.Model.siren) v.SirenOn = !v.SirenOn;
            }
            else v.HornOn = false;
            Speed = v.SpeedKmh / 3.6f;
            Activity = 0.6f;
            Puppet.CurrentPose = CharacterPuppet.Pose.Drive;
            Puppet.Animate(0f, dt);
            if (Mathf.Abs(throttle) > 0.1f || Mathf.Abs(steer) > 0.1f) GameRoot.I.Input.Rumble(GameRoot.I.Settings, Mathf.Clamp01(v.Rpm / 9000f) * 0.15f, 0f, 0.05f);
        }

        void OnFootstep(Vector3 pos, bool run)
        {
            GameRoot.I.Audio.Footstep(pos, _session.GroundLayerAt(pos), run ? 0.55f : 0.35f);
        }

        // ------------------------------------------------------------------ actions

        public void Teleport(Vector3 position, float yawDegrees)
        {
            if (InVehicle)
            {
                Vehicle.Place(position, Quaternion.Euler(0f, yawDegrees, 0f));
                return;
            }
            Body.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
            Body.enabled = true;
            _horizontal = Vector3.zero;
            _verticalVel = 0f;
            _fallStartY = position.y;
        }

        public bool EnterVehicle(VehicleController v)
        {
            if (v == null || v.Driver != null || InVehicle) return false;
            _session.Traffic?.Release(v);
            Vehicle = v;
            v.Driver = this;
            v.Traffic = false;
            v.SetKinematic(false);
            v.EngineRunning = v.Health > 0.05f;
            Body.enabled = false;
            transform.SetParent(v.transform, false);
            transform.localPosition = v.SeatPoint;
            transform.localRotation = Quaternion.identity;
            Puppet.CurrentPose = CharacterPuppet.Pose.Drive;
            var rig = GameRoot.I.Rig;
            rig.SetSeat(v.EyePoint);
            rig.FollowVehicle(v.transform, v.Body, v.Length, v.Spec.height);
            rig.SetYaw(v.transform.eulerAngles.y);
            GameRoot.I.Audio.Door();
            var atm = GameRoot.I.World.Atmosphere;
            if (atm != null && atm.Night > 0.4f) v.LightsOn = true;
            _horizontal = Vector3.zero;
            return true;
        }

        /// <summary>Gets out through the driver's door (or the other side). False when moving too fast.</summary>
        public bool ExitVehicle(bool force = false)
        {
            var v = Vehicle;
            if (v == null) return false;
            if (!force && v.SpeedKmh > 18f) return false;
            var p = v.ExitPoint(out _);
            v.Driver = null;
            v.SetInputs(0f, 0f, 0f, true);
            v.HornOn = false;
            v.SirenOn = false;
            Vehicle = null;
            transform.SetParent(_session.ActorRoot, true);
            float yaw = v.transform.eulerAngles.y;
            transform.SetPositionAndRotation(p + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
            Body.enabled = true;
            Puppet.CurrentPose = CharacterPuppet.Pose.Stand;
            var rig = GameRoot.I.Rig;
            rig.Follow(transform);
            rig.SetYaw(yaw);
            GameRoot.I.Audio.Door();
            _fallStartY = transform.position.y;
            _wasGrounded = true;
            return true;
        }
    }
}
