using System;
using System.Collections.Generic;
using K8sAR.AR;
using K8sAR.Managers;
using K8sAR.Visualization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace K8sAR.Audio
{
    /// <summary>
    /// Plays the app's sound effects. Creates itself after the scene loads (no scene changes needed),
    /// finds the managers, and reacts to:
    ///   clicks on nodes/pods, view switches, AR on/off, cards found/lost,
    ///   pods added/removed, nodes or pods going down/recovering, backend offline/online.
    /// M toggles mute; the -k8sMute command-line argument starts muted.
    /// </summary>
    public class SoundManager : MonoBehaviour
    {
        [Range(0f, 1f)] public float volume = 0.8f;
        [Tooltip("Minimum seconds between two plays of the same effect.")]
        public float cooldown = 0.12f;

        public static SoundManager Instance { get; private set; }
        public bool Muted { get; set; }
        /// <summary>Raised whenever an effect is actually played.</summary>
        public event Action<Sfx> Played;

        readonly Dictionary<Sfx, AudioClip> _clips = new Dictionary<Sfx, AudioClip>();
        readonly Dictionary<Sfx, float> _lastPlayed = new Dictionary<Sfx, float>();
        readonly SoundRules _rules = new SoundRules();
        AudioSource _source;

        VisualizationManager _viz;
        ClusterManager _cluster;
        ImageTracker _tracker;
        ARModeController _ar;
        ClusterRenderer _renderer;
        bool _lastAR;
        ViewMode _lastView;
        float _quietViewUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindAnyObjectByType<SoundManager>() == null)
                new GameObject("Sound").AddComponent<SoundManager>();
        }

        void Awake()
        {
            Instance = this;
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f; // 2D: same loudness wherever the camera is
            foreach (Sfx s in Enum.GetValues(typeof(Sfx)))
            {
                var data = SfxSynth.Render(s);
                var clip = AudioClip.Create("SFX " + s, data.Length, 1, SfxSynth.DefaultSampleRate, false);
                clip.SetData(data, 0);
                _clips[s] = clip;
            }
            if (FindAnyObjectByType<AudioListener>() == null)
            {
                var cam = Camera.main;
                (cam != null ? cam.gameObject : gameObject).AddComponent<AudioListener>();
            }
            Muted = Array.IndexOf(Environment.GetCommandLineArgs(), "-k8sMute") >= 0;
        }

        void Start()
        {
            _viz = FindAnyObjectByType<VisualizationManager>();
            _cluster = _viz != null && _viz.clusterManager != null ? _viz.clusterManager : FindAnyObjectByType<ClusterManager>();
            _tracker = _viz != null && _viz.tracker != null ? _viz.tracker : FindAnyObjectByType<ImageTracker>();
            _ar = _viz != null && _viz.arMode != null ? _viz.arMode : FindAnyObjectByType<ARModeController>();
            _renderer = _viz != null && _viz.clusterRenderer != null ? _viz.clusterRenderer : FindAnyObjectByType<ClusterRenderer>();

            if (_cluster != null) { _cluster.ClusterChanged += OnClusterChanged; _cluster.SyncStatusChanged += OnSync; }
            if (_tracker != null) _tracker.CardChanged += OnCardChanged;
            _lastAR = _ar != null && _ar.Active;
            if (_renderer != null) _lastView = _renderer.View;
            _quietViewUntil = Time.unscaledTime + 1f; // ignore view set from the command line at startup
        }

        void OnDestroy()
        {
            if (_cluster != null) { _cluster.ClusterChanged -= OnClusterChanged; _cluster.SyncStatusChanged -= OnSync; }
            if (_tracker != null) _tracker.CardChanged -= OnCardChanged;
            if (Instance == this) Instance = null;
        }

        void OnClusterChanged(ClusterDiff diff, ClusterState state)
        {
            var s = _rules.OnClusterChanged(diff, state);
            if (s.HasValue) Play(s.Value);
        }

        void OnSync(ClusterSync sync)
        {
            var s = _rules.OnConnection(sync.IsOnline);
            if (s.HasValue) Play(s.Value);
        }

        void OnCardChanged(CardType? card)
        {
            Play(card.HasValue ? Sfx.CardFound : Sfx.CardLost);
            _quietViewUntil = Time.unscaledTime + 0.3f; // the card already announced the view change
        }

        void Update()
        {
            if (_ar != null && _ar.Active != _lastAR)
            {
                _lastAR = _ar.Active;
                Play(_lastAR ? Sfx.AROn : Sfx.AROff);
                _quietViewUntil = Time.unscaledTime + 0.3f;
            }
            if (_renderer != null && _renderer.View != _lastView)
            {
                _lastView = _renderer.View;
                if (Time.unscaledTime > _quietViewUntil) Play(Sfx.ViewSwitch);
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && _viz != null && _viz.Hovered != null)
                Play(Sfx.Click);

            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame)
            {
                Muted = !Muted;
                if (_viz != null) _viz.ShowNotice(Muted ? "Sound off (M)" : "Sound on (M)");
                if (!Muted) Play(Sfx.Click);
            }
        }

        /// <summary>Plays an effect unless muted or the same effect played a moment ago.</summary>
        public void Play(Sfx s)
        {
            if (Muted) return;
            float now = Time.unscaledTime;
            if (_lastPlayed.TryGetValue(s, out var last) && now - last < cooldown) return;
            _lastPlayed[s] = now;
            _source.PlayOneShot(_clips[s], volume);
            Debug.Log("[K8sAR] SFX " + s);
            Played?.Invoke(s);
        }
    }
}
