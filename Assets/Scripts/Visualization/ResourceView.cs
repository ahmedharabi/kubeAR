using K8sAR.Models;
using TMPro;
using UnityEngine;

namespace K8sAR.Visualization
{
    /// <summary>
    /// Shared behaviour for node and pod objects: smooth movement, spawn/despawn animation,
    /// status tint and a highlight flash when something changes.
    /// </summary>
    public abstract class ResourceView : MonoBehaviour
    {
        public Renderer[] statusRenderers;
        public TextMeshPro label;

        public string Key { get; set; }
        public HealthState Health { get; protected set; } = HealthState.Unknown;
        public bool IsDespawning { get; private set; }

        public Vector3 TargetLocalPosition { get; private set; }
        public float TargetScale { get; set; } = 1f;

        protected static readonly int ColorId = Shader.PropertyToID("_Color");
        protected static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        protected MaterialPropertyBlock Block;
        protected float Phase;

        float _spawn;        // 0..1 spawn animation progress
        float _flash;        // 1 -> 0 after a change
        Vector3 _velocity;
        bool _hasTarget;

        protected virtual void Awake()
        {
            Block = new MaterialPropertyBlock();
            Phase = Random.value * 10f;
        }

        public abstract string Describe();

        public void SetTarget(Vector3 localPosition, bool snap)
        {
            TargetLocalPosition = localPosition;
            if (snap || !_hasTarget || !Application.isPlaying) transform.localPosition = localPosition;
            _hasTarget = true;
        }

        public void PlaySpawn() { _spawn = Application.isPlaying ? 0f : 1f; ApplyScale(); }

        public void Flash() => _flash = 1f;

        /// <summary>Removes the object; animated in play mode, immediate otherwise.</summary>
        public void Despawn()
        {
            if (IsDespawning) return;
            IsDespawning = true;
            if (!Application.isPlaying) DestroyImmediate(gameObject);
        }

        protected void SetHealth(HealthState health)
        {
            if (health != Health) Flash();
            Health = health;
            ApplyStatusColor(1f);
        }

        protected void ApplyStatusColor(float intensity)
        {
            if (statusRenderers == null) return;
            if (Block == null) Block = new MaterialPropertyBlock();
            var c = StatusMapper.ToColor(Health);
            foreach (var r in statusRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(Block);
                Block.SetColor(ColorId, c);
                Block.SetColor(EmissionId, c * intensity * 1.15f);
                r.SetPropertyBlock(Block);
            }
        }

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            if (IsDespawning)
            {
                _spawn -= dt * 3f;
                ApplyScale();
                if (_spawn <= 0f) Destroy(gameObject);
                return;
            }
            if (_spawn < 1f) _spawn = Mathf.Min(1f, _spawn + dt * 2.2f);
            if (_flash > 0f) _flash = Mathf.Max(0f, _flash - dt * 1.5f);
            transform.localPosition = Vector3.SmoothDamp(transform.localPosition, TargetLocalPosition + IdleOffset(), ref _velocity, 0.35f);
            ApplyScale();
        }

        protected virtual Vector3 IdleOffset() => Vector3.zero;

        void ApplyScale()
        {
            float t = Mathf.Clamp01(_spawn);
            // ease-out-back for a small "pop"
            float s = 1f + 2.2f * Mathf.Pow(t - 1f, 3f) + 1.2f * Mathf.Pow(t - 1f, 2f);
            if (IsDespawning) s = t * t;
            float flash = 1f + 0.12f * Mathf.Sin(_flash * Mathf.PI);
            transform.localScale = Vector3.one * (TargetScale * Mathf.Max(0f, s) * flash);
        }

        protected void SetLabel(string text)
        {
            if (label != null) label.text = text;
        }

        protected static string Hex(HealthState h) => ColorUtility.ToHtmlStringRGB(StatusMapper.ToColor(h));
    }
}
