using System;
using System.Collections.Generic;
using Brasov.Gfx;
using Brasov.Net;
using Brasov.Sim;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// A person: the procedural body parts merged into one skinned mesh (one bone per part, so it is a single
    /// renderer with GPU skinning) and animated procedurally: walk and run cycles with knee and arm swing,
    /// breathing, sitting, driving, talking on the phone, working and emotes.
    /// </summary>
    public sealed class CharacterPuppet : MonoBehaviour
    {
        public enum Pose { Stand, Sit, Drive, Lie }

        public Appearance Look { get; private set; }
        public Pose CurrentPose = Pose.Stand;
        public bool OnPhone;
        public bool Working;
        public float Speed { get; private set; }
        public Transform Head => _bones[(int)BodyPart.Head];
        public Transform Pelvis => _bones[(int)BodyPart.Pelvis];
        public bool Emoting => _emoteLeft > 0f;
        public bool Visible
        {
            get => _smr != null && _smr.enabled;
            set { if (_smr != null) _smr.enabled = value; }
        }
        /// <summary>Raised when a foot touches the ground (position, running).</summary>
        public event Action<Vector3, bool> Footstep;

        Transform[] _bones;
        Skeleton _skel;
        SkinnedMeshRenderer _smr;
        readonly Quaternion[] _target = new Quaternion[11];
        Vector3 _pelvisRest, _pelvisTarget;
        float _phase, _time, _walk, _run, _emoteLeft, _lookYaw, _lookTimer, _lookTarget;
        Emote _emote;
        int _lastStep;
        float _seed;

        static readonly Dictionary<long, Mesh> MeshCache = new Dictionary<long, Mesh>();
        static readonly Dictionary<long, int[]> MatCache = new Dictionary<long, int[]>();

        public static CharacterPuppet Create(Appearance look, Transform parent, int layer, int lod = 0)
        {
            var go = new GameObject("Puppet");
            go.layer = layer;
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<CharacterPuppet>();
            p._seed = UnityEngine.Random.value * 100f;
            p.Build(look ?? new Appearance(), layer, lod);
            return p;
        }

        /// <summary>Changes clothes, hair, skin (rebuilds the body).</summary>
        public void SetLook(Appearance look, int lod = 0)
        {
            if (_bones != null) foreach (var b in _bones) if (b != null && b.parent == transform) Destroy(b.gameObject);
            if (_smr != null) Destroy(_smr.gameObject);
            Build(look, gameObject.layer, lod);
        }

        void Build(Appearance look, int layer, int lod)
        {
            Look = look.Clone();
            _skel = Skeleton.For(look);
            int n = Skeleton.Count;
            _bones = new Transform[n];
            var bind = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var t = new GameObject(((BodyPart)i).ToString()).transform;
                int parent = Skeleton.Parent[i];
                t.SetParent(parent < 0 ? transform : _bones[parent], false);
                t.localPosition = _skel.offset[i].ToUnity();
                t.gameObject.layer = layer;
                _bones[i] = t;
                bind[i] = (parent < 0 ? Vector3.zero : bind[parent]) + _skel.offset[i].ToUnity();
                _target[i] = Quaternion.identity;
            }
            _pelvisRest = _bones[0].localPosition;
            _pelvisTarget = _pelvisRest;

            var mesh = GetMesh(look, lod, bind, out var matIds);
            var go = new GameObject("Body");
            go.layer = layer;
            go.transform.SetParent(transform, false);
            _smr = go.AddComponent<SkinnedMeshRenderer>();
            _smr.sharedMesh = mesh;
            _smr.bones = _bones;
            _smr.rootBone = _bones[0];
            _smr.quality = SkinQuality.Bone1;
            _smr.updateWhenOffscreen = false;
            _smr.localBounds = new Bounds(new Vector3(0f, -0.05f, 0f), new Vector3(1.8f, 2.4f, 1.8f) * _skel.scale);
            _smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            _smr.sharedMaterials = Materials(look, matIds);
        }

        static Material[] Materials(Appearance look, int[] ids)
        {
            var lib = GameRoot.I.Materials;
            var mats = new Material[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                int id = ids[i];
                Color? tint = null;
                if (id == CharacterMesher.SkinMat) tint = Appearance.SkinTones[Mathf.Clamp(look.skinTone, 0, Appearance.SkinTones.Length - 1)].ToUnity();
                else if (id == CharacterMesher.HairMat) tint = Appearance.HairColors[Mathf.Clamp(look.hairColor, 0, Appearance.HairColors.Length - 1)].ToUnity();
                else if (id == CharacterMesher.TopMat) tint = Appearance.ClothColors[Mathf.Clamp(look.topColor, 0, Appearance.ClothColors.Length - 1)].ToUnity();
                else if (id == CharacterMesher.BottomMat) tint = Appearance.ClothColors[Mathf.Clamp(look.bottomColor, 0, Appearance.ClothColors.Length - 1)].ToUnity();
                else if (id == CharacterMesher.ShoeMat) tint = Appearance.ClothColors[Mathf.Clamp(look.shoeColor, 0, Appearance.ClothColors.Length - 1)].ToUnity() * 0.7f;
                mats[i] = tint.HasValue ? lib.Tinted(id, tint.Value) : lib.Get(id);
            }
            return mats;
        }

        static Mesh GetMesh(Appearance look, int lod, Vector3[] bind, out int[] matIds)
        {
            long key = ((long)look.Pack() << 16) | ((long)Mathf.RoundToInt(look.height * 100f) << 4) | (long)lod;
            if (MeshCache.TryGetValue(key, out var cached) && cached != null && MatCache.TryGetValue(key, out matIds)) return cached;
            var md = new MeshData(2048) { name = "person" };
            var boneOf = new List<int>(2048);
            for (int i = 0; i < Skeleton.Count; i++)
            {
                var part = CharacterMesher.Part((BodyPart)i, look, lod);
                int baseV = md.v.Count;
                var off = new V3(bind[i].x, bind[i].y, bind[i].z);
                for (int k = 0; k < part.v.Count; k++)
                {
                    md.v.Add(part.v[k] + off);
                    md.n.Add(part.n[k]);
                    md.uv.Add(part.uv[k]);
                    boneOf.Add(i);
                }
                foreach (var sub in part.sub)
                {
                    var dst = md.Tris(sub.Key);
                    foreach (int idx in sub.Value) dst.Add(idx + baseV);
                }
            }
            var arrays = MeshArrays.From(md);
            var mesh = arrays.ToMesh();
            var weights = new BoneWeight[boneOf.Count];
            for (int i = 0; i < weights.Length; i++) weights[i] = new BoneWeight { boneIndex0 = boneOf[i], weight0 = 1f };
            mesh.boneWeights = weights;
            var poses = new Matrix4x4[bind.Length];
            for (int i = 0; i < bind.Length; i++) poses[i] = Matrix4x4.Translate(-bind[i]);
            mesh.bindposes = poses;
            matIds = arrays.materials;
            mesh.name = "person";
            MeshCache[key] = mesh;
            MatCache[key] = matIds;
            return mesh;
        }

        // ------------------------------------------------------------------ animation

        public void PlayEmote(Emote e, float seconds = 3f)
        {
            _emote = e;
            _emoteLeft = seconds;
        }

        public void StopEmote() => _emoteLeft = 0f;

        /// <summary>Animates for this frame. <paramref name="speed"/> is ground speed in m/s.</summary>
        public void Animate(float speed, float dt, bool grounded = true)
        {
            if (_bones == null) return;
            Speed = speed;
            _time += dt;
            float walkTarget = CurrentPose == Pose.Stand && grounded ? Mathf.Clamp01(speed / 1.3f) : 0f;
            float runTarget = CurrentPose == Pose.Stand ? Mathf.Clamp01((speed - 2.3f) / 2.4f) : 0f;
            _walk = Mathf.MoveTowards(_walk, walkTarget, dt * 4f);
            _run = Mathf.MoveTowards(_run, runTarget, dt * 3f);
            if (_emoteLeft > 0f) _emoteLeft -= dt;

            float cycle = Mathf.Lerp(1.4f, 2.5f, _run) * _skel.scale;
            if (speed > 0.05f && CurrentPose == Pose.Stand) _phase += speed * dt / cycle;
            float a = _phase * Mathf.PI * 2f;
            float s = Mathf.Sin(a), c = Mathf.Cos(a);

            for (int i = 0; i < _target.Length; i++) _target[i] = Quaternion.identity;
            _pelvisTarget = _pelvisRest;

            switch (CurrentPose)
            {
                case Pose.Sit: SitPose(false); break;
                case Pose.Drive: SitPose(true); break;
                case Pose.Lie: LiePose(); break;
                default: StandPose(s, c, dt); break;
            }

            if (_emoteLeft > 0f && CurrentPose == Pose.Stand) EmotePose();
            else if (OnPhone) PhonePose();
            else if (Working && CurrentPose == Pose.Stand && _walk < 0.3f) WorkPose();

            float k = 1f - Mathf.Exp(-dt * 14f);
            for (int i = 0; i < _bones.Length; i++) _bones[i].localRotation = Quaternion.Slerp(_bones[i].localRotation, _target[i], k);
            _bones[0].localPosition = Vector3.Lerp(_bones[0].localPosition, _pelvisTarget, k);

            // Footsteps on the zero crossings of the cycle.
            int step = s >= 0f ? 1 : -1;
            if (step != _lastStep && _walk > 0.35f && grounded)
            {
                _lastStep = step;
                var foot = _bones[step > 0 ? (int)BodyPart.ShinR : (int)BodyPart.ShinL];
                Footstep?.Invoke(foot.position - Vector3.up * 0.45f * _skel.scale, _run > 0.5f);
            }
            else if (_walk <= 0.35f) _lastStep = step;
        }

        void Set(BodyPart p, float x, float y = 0f, float z = 0f) => _target[(int)p] = Quaternion.Euler(x, y, z);

        void StandPose(float s, float c, float dt)
        {
            float legAmp = Mathf.Lerp(24f, 46f, _run) * _walk;
            float kneeAmp = Mathf.Lerp(38f, 92f, _run) * _walk;
            float armAmp = Mathf.Lerp(16f, 46f, _run) * _walk;
            float elbow = Mathf.Lerp(10f, 78f, _run);
            float breathe = Mathf.Sin(_time * 1.7f + _seed) * (1f - _walk);

            // Legs: forward swing is a negative rotation around x; knees bend back (positive).
            Set(BodyPart.ThighL, -s * legAmp);
            Set(BodyPart.ThighR, s * legAmp);
            Set(BodyPart.ShinL, Mathf.Max(0f, c) * kneeAmp + 4f * _walk + 2f);
            Set(BodyPart.ShinR, Mathf.Max(0f, -c) * kneeAmp + 4f * _walk + 2f);

            // Arms swing against the legs, slightly away from the body.
            Set(BodyPart.UpperArmL, s * armAmp, 0f, -5f - 2f * breathe);
            Set(BodyPart.UpperArmR, -s * armAmp, 0f, 5f + 2f * breathe);
            Set(BodyPart.ForearmL, -(elbow * Mathf.Max(0.15f, _walk) + Mathf.Max(0f, -s) * armAmp * 0.4f + 6f));
            Set(BodyPart.ForearmR, -(elbow * Mathf.Max(0.15f, _walk) + Mathf.Max(0f, s) * armAmp * 0.4f + 6f));

            // Body: bob, twist and lean into the run; a breath when standing.
            float bob = -Mathf.Abs(s) * Mathf.Lerp(0.025f, 0.06f, _run) * _walk;
            _pelvisTarget = _pelvisRest + new Vector3(0f, bob, 0f);
            Set(BodyPart.Pelvis, 0f, s * 6f * _walk, 0f);
            Set(BodyPart.Torso, Mathf.Lerp(2f, 13f, _run) * _walk + breathe * 1.2f, -s * 9f * _walk, 0f);

            // Idle: look around now and then.
            _lookTimer -= dt;
            if (_lookTimer <= 0f)
            {
                _lookTimer = UnityEngine.Random.Range(2.5f, 7f);
                _lookTarget = _walk > 0.5f ? UnityEngine.Random.Range(-12f, 12f) : UnityEngine.Random.Range(-45f, 45f);
            }
            _lookYaw = Mathf.Lerp(_lookYaw, _lookTarget, dt * 2f);
            Set(BodyPart.Head, -2f - breathe * 0.6f, _lookYaw + s * 3f * _walk, 0f);
        }

        void SitPose(bool driving)
        {
            _pelvisTarget = new Vector3(_pelvisRest.x, 0.5f * _skel.scale, _pelvisRest.z);
            Set(BodyPart.ThighL, -88f, -4f, 0f);
            Set(BodyPart.ThighR, -88f, 4f, 0f);
            Set(BodyPart.ShinL, driving ? 70f : 88f);
            Set(BodyPart.ShinR, driving ? 70f : 88f);
            if (driving)
            {
                Set(BodyPart.UpperArmL, -42f, 0f, -12f);
                Set(BodyPart.UpperArmR, -42f, 0f, 12f);
                Set(BodyPart.ForearmL, -38f, 0f, 8f);
                Set(BodyPart.ForearmR, -38f, 0f, -8f);
                Set(BodyPart.Torso, -8f);
            }
            else
            {
                Set(BodyPart.UpperArmL, -18f, 0f, -6f);
                Set(BodyPart.UpperArmR, -18f, 0f, 6f);
                Set(BodyPart.ForearmL, -62f);
                Set(BodyPart.ForearmR, -62f);
                Set(BodyPart.Torso, -4f + Mathf.Sin(_time * 1.5f + _seed) * 1f);
            }
            Set(BodyPart.Head, 0f, Mathf.Sin(_time * 0.3f + _seed) * 18f, 0f);
        }

        void LiePose()
        {
            _pelvisTarget = new Vector3(_pelvisRest.x, 0.16f, _pelvisRest.z);
            Set(BodyPart.Pelvis, -90f);
            Set(BodyPart.UpperArmL, 0f, 0f, -14f);
            Set(BodyPart.UpperArmR, 0f, 0f, 14f);
            Set(BodyPart.ShinL, 6f);
            Set(BodyPart.ShinR, 10f);
        }

        void PhonePose()
        {
            Set(BodyPart.UpperArmR, -28f, -10f, 28f);
            Set(BodyPart.ForearmR, -138f, 0f, 0f);
            _target[(int)BodyPart.Head] = _target[(int)BodyPart.Head] * Quaternion.Euler(0f, 0f, -6f);
        }

        void WorkPose()
        {
            float w = Mathf.Sin(_time * 7f + _seed);
            Set(BodyPart.UpperArmL, -38f + w * 4f, 0f, -10f);
            Set(BodyPart.UpperArmR, -38f - w * 4f, 0f, 10f);
            Set(BodyPart.ForearmL, -52f - w * 10f);
            Set(BodyPart.ForearmR, -52f + w * 10f);
            Set(BodyPart.Torso, 10f);
            Set(BodyPart.Head, 16f);
        }

        void EmotePose()
        {
            float t = _time;
            switch (_emote)
            {
                case Emote.Wave:
                    Set(BodyPart.UpperArmR, 0f, 0f, 150f);
                    Set(BodyPart.ForearmR, 0f, 0f, Mathf.Sin(t * 11f) * 28f);
                    break;
                case Emote.Cheer:
                    Set(BodyPart.UpperArmL, 0f, 0f, -160f);
                    Set(BodyPart.UpperArmR, 0f, 0f, 160f);
                    _pelvisTarget += new Vector3(0f, Mathf.Abs(Mathf.Sin(t * 7f)) * 0.08f, 0f);
                    break;
                case Emote.Dance:
                {
                    float d = Mathf.Sin(t * 6.5f);
                    _pelvisTarget += new Vector3(d * 0.05f, Mathf.Abs(d) * 0.05f, 0f);
                    Set(BodyPart.Pelvis, 0f, d * 14f, d * 5f);
                    Set(BodyPart.Torso, 0f, -d * 10f, -d * 8f);
                    Set(BodyPart.UpperArmL, -60f + d * 30f, 0f, -40f);
                    Set(BodyPart.UpperArmR, -60f - d * 30f, 0f, 40f);
                    Set(BodyPart.ForearmL, -80f);
                    Set(BodyPart.ForearmR, -80f);
                    Set(BodyPart.ThighL, -Mathf.Max(0f, d) * 25f);
                    Set(BodyPart.ThighR, -Mathf.Max(0f, -d) * 25f);
                    Set(BodyPart.ShinL, Mathf.Max(0f, d) * 40f);
                    Set(BodyPart.ShinR, Mathf.Max(0f, -d) * 40f);
                    Set(BodyPart.Head, 0f, d * 10f, 0f);
                    break;
                }
                case Emote.Laugh:
                    Set(BodyPart.Torso, -6f + Mathf.Sin(t * 14f) * 4f);
                    Set(BodyPart.Head, -14f + Mathf.Sin(t * 14f) * 3f);
                    Set(BodyPart.UpperArmL, -10f, 0f, -8f);
                    Set(BodyPart.UpperArmR, -10f, 0f, 8f);
                    Set(BodyPart.ForearmL, -70f, 0f, 20f);
                    Set(BodyPart.ForearmR, -70f, 0f, -20f);
                    break;
                case Emote.Shrug:
                    Set(BodyPart.UpperArmL, -10f, 0f, -24f);
                    Set(BodyPart.UpperArmR, -10f, 0f, 24f);
                    Set(BodyPart.ForearmL, -85f, -30f, 0f);
                    Set(BodyPart.ForearmR, -85f, 30f, 0f);
                    Set(BodyPart.Head, 0f, 0f, 10f);
                    break;
                case Emote.Point:
                    Set(BodyPart.UpperArmR, -88f, 0f, 6f);
                    Set(BodyPart.ForearmR, -4f);
                    Set(BodyPart.Head, 4f, 8f, 0f);
                    break;
                case Emote.Clap:
                {
                    float cl = Mathf.Abs(Mathf.Sin(t * 9f));
                    Set(BodyPart.UpperArmL, -55f, 0f, -12f + cl * 10f);
                    Set(BodyPart.UpperArmR, -55f, 0f, 12f - cl * 10f);
                    Set(BodyPart.ForearmL, -60f, 0f, 30f * cl + 10f);
                    Set(BodyPart.ForearmR, -60f, 0f, -30f * cl - 10f);
                    break;
                }
                case Emote.Facepalm:
                    Set(BodyPart.UpperArmR, -62f, -20f, 8f);
                    Set(BodyPart.ForearmR, -128f);
                    Set(BodyPart.Head, 18f);
                    Set(BodyPart.Torso, 6f);
                    break;
            }
        }
    }
}
