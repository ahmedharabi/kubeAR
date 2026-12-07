using System;
using UnityEngine;

namespace K8sAR.AR
{
    /// <summary>A card currently seen by the webcam, with its pose relative to the camera (Unity camera space).</summary>
    public struct TrackedCard
    {
        public CardType Type;
        public float Score;
        public Vector3 Position;
        public Quaternion Rotation;
        public bool HasPose;
        /// <summary>Frame corners normalised to 0..1 (x right, y down) for debug overlays.</summary>
        public Vector2[] NormalizedCorners;
        public float LastSeen;
    }

    /// <summary>
    /// Runs <see cref="CardDetector"/> on webcam frames, smooths results over time
    /// and reports which card is visible. Independent from the visualisation.
    /// </summary>
    public class ImageTracker : MonoBehaviour
    {
        public WebcamManager webcam;
        [Tooltip("Card images (Cluster, Node, Pod). Must be readable; empty = built-in artwork.")]
        public Texture2D[] cardImages = new Texture2D[3];
        [Tooltip("Frames are downscaled to this width before detection.")]
        public int processingWidth = 480;
        [Tooltip("Horizontal field of view of the webcam (typical laptop webcams: 55-70).")]
        public float webcamHorizontalFov = 60f;
        [Tooltip("Printed side length of the black frame, in metres.")]
        public float cardSizeMeters = 0.08f;
        [Tooltip("Card is considered lost after this many seconds without detection.")]
        public float lostTimeout = 0.5f;
        [Tooltip("Consecutive detections needed before a card counts as found.")]
        public int framesToConfirm = 2;

        public bool IsTracking { get; private set; }
        public TrackedCard? Current { get; private set; }
        public float LastProcessMs { get; private set; }
        public event Action<CardType?> CardChanged;

        CardDetector _detector;
        byte[] _gray;
        CardType _candidate;
        int _candidateHits;
        int _lastFrameCount = -1;

        void Awake() => BuildDetector();

        public void BuildDetector()
        {
            _detector = new CardDetector();
            foreach (CardType t in Enum.GetValues(typeof(CardType)))
            {
                var type = t;
                var tex = cardImages != null && (int)t < cardImages.Length ? cardImages[(int)t] : null;
                if (tex != null && tex.isReadable)
                {
                    // Sample the card PNG at marker coordinates (same geometry as CardArt).
                    float s = 1f - 2f * CardArt.ImageMargin;
                    _detector.AddTemplate(type, (u, v) =>
                        CardArt.Gray(tex.GetPixelBilinear(CardArt.ImageMargin + u * s, 1f - (CardArt.ImageMargin + v * s))));
                }
                else
                {
                    if (tex != null) Debug.LogWarning($"[K8sAR] Card image {tex.name} is not readable; using built-in artwork for {t}.");
                    _detector.AddTemplate(type, (u, v) => CardArt.Gray(CardArt.SampleMarker(type, u, v)));
                }
            }
        }

        public void StartTracking() => IsTracking = webcam != null && webcam.StartCamera();

        public void StopTracking()
        {
            IsTracking = false;
            if (webcam != null) webcam.StopCamera();
            SetCurrent(null);
        }

        void Update()
        {
            if (!IsTracking || webcam == null || !webcam.HasFrames) return;

            // Only process new frames.
            if (!webcam.Texture.didUpdateThisFrame || Time.frameCount == _lastFrameCount) { CheckTimeout(); return; }
            _lastFrameCount = Time.frameCount;

            var t0 = Time.realtimeSinceStartup;
            if (!webcam.GetGrayFrame(processingWidth, ref _gray, out int w, out int h)) return;
            var detections = _detector.Detect(_gray, w, h);
            LastProcessMs = (Time.realtimeSinceStartup - t0) * 1000f;

            if (detections.Count == 0) { _candidateHits = 0; CheckTimeout(); return; }

            var d = detections[0];
            if (d.Type == _candidate) _candidateHits++;
            else { _candidate = d.Type; _candidateHits = 1; }
            bool confirmed = _candidateHits >= framesToConfirm || (Current.HasValue && Current.Value.Type == d.Type);
            if (!confirmed) { CheckTimeout(); return; }

            float fx = (w * 0.5f) / Mathf.Tan(webcamHorizontalFov * 0.5f * Mathf.Deg2Rad);
            bool hasPose = d.H.TryGetPose(cardSizeMeters, fx, fx, w * 0.5f, h * 0.5f, h, out var pos, out var rot);

            var norm = new Vector2[4];
            for (int i = 0; i < 4; i++) norm[i] = new Vector2(d.Corners[i].x / w, d.Corners[i].y / h);

            SetCurrent(new TrackedCard
            {
                Type = d.Type, Score = d.Score, Position = pos, Rotation = rot, HasPose = hasPose,
                NormalizedCorners = norm, LastSeen = Time.time,
            });
        }

        void CheckTimeout()
        {
            if (Current.HasValue && Time.time - Current.Value.LastSeen > lostTimeout) SetCurrent(null);
        }

        void SetCurrent(TrackedCard? card)
        {
            CardType? before = Current?.Type;
            Current = card;
            CardType? after = card?.Type;
            if (before != after) CardChanged?.Invoke(after);
        }
    }
}
