using System;
using UnityEngine;

namespace K8sAR.AR
{
    /// <summary>Owns the PC webcam (WebCamTexture) and hands out grayscale frames for detection.</summary>
    public class WebcamManager : MonoBehaviour
    {
        [Tooltip("Exact device name; empty = first camera. Override with -webcam \"Name\" on the command line.")]
        public string deviceName = "";
        public int requestedWidth = 1280;
        public int requestedHeight = 720;
        public int requestedFps = 30;

        public WebCamTexture Texture { get; private set; }
        public bool IsRunning => Texture != null && Texture.isPlaying;
        /// <summary>True once real frames arrive (WebCamTexture reports 16x16 before that).</summary>
        public bool HasFrames => IsRunning && Texture.width > 16;
        public string ActiveDevice { get; private set; }
        public string LastError { get; private set; }

        Color32[] _pixels;

        public static string[] DeviceNames()
        {
            var devices = WebCamTexture.devices;
            var names = new string[devices.Length];
            for (int i = 0; i < devices.Length; i++) names[i] = devices[i].name;
            return names;
        }

        void Awake()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-webcam") deviceName = args[i + 1];
        }

        public bool StartCamera()
        {
            if (IsRunning) return true;
            var names = DeviceNames();
            if (names.Length == 0) { LastError = "No webcam found"; return false; }
            ActiveDevice = Array.IndexOf(names, deviceName) >= 0 ? deviceName : names[0];
            Texture = new WebCamTexture(ActiveDevice, requestedWidth, requestedHeight, requestedFps);
            Texture.Play();
            if (!Texture.isPlaying) { LastError = $"Could not start '{ActiveDevice}' (in use, or blocked in Windows camera privacy settings)"; return false; }
            LastError = null;
            Debug.Log($"[K8sAR] Webcam started: {ActiveDevice}");
            return true;
        }

        public void StopCamera()
        {
            if (Texture != null) { Texture.Stop(); Destroy(Texture); }
            Texture = null;
        }

        /// <summary>Switches to the next available camera.</summary>
        public void NextCamera()
        {
            var names = DeviceNames();
            if (names.Length < 2) return;
            deviceName = names[(Array.IndexOf(names, ActiveDevice) + 1) % names.Length];
            StopCamera();
            StartCamera();
        }

        /// <summary>
        /// Downsamples the current frame to <paramref name="width"/> pixels wide, grayscale, row 0 = top.
        /// Returns false if no frame is available.
        /// </summary>
        public bool GetGrayFrame(int width, ref byte[] gray, out int outW, out int outH)
        {
            outW = outH = 0;
            if (!HasFrames) return false;
            int sw = Texture.width, sh = Texture.height;
            if (_pixels == null || _pixels.Length != sw * sh) _pixels = new Color32[sw * sh];
            Texture.GetPixels32(_pixels);

            outW = Mathf.Min(width, sw);
            outH = Mathf.Max(1, Mathf.RoundToInt(outW * (sh / (float)sw)));
            if (gray == null || gray.Length != outW * outH) gray = new byte[outW * outH];
            bool flip = !Texture.videoVerticallyMirrored; // texture rows are bottom-up

            float sx = sw / (float)outW, sy = sh / (float)outH;
            for (int y = 0; y < outH; y++)
            {
                int srcY0 = (int)(y * sy);
                int srcY1 = Mathf.Min(sh - 1, srcY0 + 1);
                int ry0 = flip ? sh - 1 - srcY0 : srcY0, ry1 = flip ? sh - 1 - srcY1 : srcY1;
                for (int x = 0; x < outW; x++)
                {
                    int srcX0 = (int)(x * sx), srcX1 = Mathf.Min(sw - 1, srcX0 + 1);
                    // 2x2 box filter against aliasing
                    int sum = Luma(_pixels[ry0 * sw + srcX0]) + Luma(_pixels[ry0 * sw + srcX1]) +
                              Luma(_pixels[ry1 * sw + srcX0]) + Luma(_pixels[ry1 * sw + srcX1]);
                    gray[y * outW + x] = (byte)(sum >> 2);
                }
            }
            return true;
        }

        static int Luma(Color32 c) => (c.r * 77 + c.g * 150 + c.b * 29) >> 8;

        void OnDestroy() => StopCamera();
    }
}
