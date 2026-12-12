using Brasov.Sim;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// A named character standing or walking in the world (story characters, the chase target, shopkeepers).
    /// Moves without physics along the ground and turns to face the player when spoken to.
    /// </summary>
    public sealed class NpcActor : MonoBehaviour
    {
        public string NpcId { get; private set; }
        public string DisplayName { get; private set; }
        public CharacterPuppet Puppet { get; private set; }
        public Vector3 HeadPosition => Puppet.Head.position + Vector3.up * 0.1f;
        public bool Moving => _hasTarget;
        public bool Arrived { get; private set; }
        public float WalkSpeed = 1.4f;
        public bool Running;
        /// <summary>Optional path for the NPC to follow (chase routes).</summary>
        public System.Collections.Generic.List<Vector3> Path;

        Vector3 _target;
        bool _hasTarget;
        Transform _faceTarget;
        int _pathIndex;
        float _groundTimer, _groundY;

        public static NpcActor Create(string id, string displayName, Appearance look, Vector3 position, float yawDegrees, Transform parent)
        {
            var go = new GameObject("Npc_" + id);
            go.layer = Layers.Npc;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
            var col = go.AddComponent<CapsuleCollider>();
            col.height = 1.75f;
            col.radius = 0.3f;
            col.center = new Vector3(0f, 0.88f, 0f);
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            var npc = go.AddComponent<NpcActor>();
            npc.NpcId = id;
            npc.DisplayName = displayName;
            npc.Puppet = CharacterPuppet.Create(look, go.transform, Layers.Npc, 0);
            npc._groundY = position.y;
            return npc;
        }

        public void WalkTo(Vector3 p, bool run = false)
        {
            _target = p;
            _hasTarget = true;
            Running = run;
            Arrived = false;
            _faceTarget = null;
        }

        public void FollowPath(System.Collections.Generic.List<Vector3> path, bool run)
        {
            Path = path;
            _pathIndex = 0;
            Running = run;
            if (path != null && path.Count > 0) WalkTo(path[0], run);
        }

        public void Stop()
        {
            _hasTarget = false;
            Path = null;
        }

        public void Face(Transform t) => _faceTarget = t;

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var session = GameRoot.I.Session;
            if (session == null) return;
            float speed = 0f;
            var pos = transform.position;
            if (_hasTarget)
            {
                var to = _target - pos;
                to.y = 0f;
                float d = to.magnitude;
                float v = Running ? 4.8f : WalkSpeed;
                if (d < 0.4f)
                {
                    if (Path != null && _pathIndex < Path.Count - 1)
                    {
                        _pathIndex++;
                        _target = Path[_pathIndex];
                    }
                    else
                    {
                        _hasTarget = false;
                        Arrived = true;
                    }
                }
                else
                {
                    var step = to / d * Mathf.Min(d, v * dt);
                    pos += step;
                    speed = v;
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 540f * dt);
                }
            }
            else if (_faceTarget != null)
            {
                var to = _faceTarget.position - pos;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 360f * dt);
            }

            // Stay on the ground (raycast a few times per second, smooth in between).
            _groundTimer -= dt;
            if (_groundTimer <= 0f)
            {
                _groundTimer = speed > 0f ? 0.1f : 0.5f;
                _groundY = session.World.SurfaceHeight(pos.x, pos.z, pos.y + 2.5f);
            }
            pos.y = Mathf.Lerp(pos.y, _groundY, dt * 12f);
            transform.position = pos;
            Puppet.Animate(speed, dt);
        }
    }
}
